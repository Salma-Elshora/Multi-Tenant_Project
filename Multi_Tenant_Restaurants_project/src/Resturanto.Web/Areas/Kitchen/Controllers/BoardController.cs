using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Kitchen.Controllers;

[Area("Kitchen")]
[Authorize(Policy = AuthorizationPolicies.KitchenTeam)]
public class BoardController : Controller
{
    private static readonly OrderStatus[] KitchenMoves =
    [
        OrderStatus.Preparing,
        OrderStatus.Ready,
        OrderStatus.Served
    ];

    private readonly CurrentUser _currentUser;
    private readonly OrderService _orders;

    public BoardController(CurrentUser currentUser, OrderService orders)
    {
        _currentUser = currentUser;
        _orders = orders;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? branchId, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var branches = await _orders.GetBranchesAsync(_currentUser.TenantId!.Value, AllowedBranches(), ct);

        if (branchId.HasValue && branches.All(b => b.BranchId != branchId.Value))
        {
            branchId = null;
        }

        return View(new KitchenBoardViewModel
        {
            Branches = branches,
            BranchId = branchId
        });
    }

    [HttpGet]
    public async Task<IActionResult> Tickets(int? branchId, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return Unauthorized();
        }

        var tickets = await _orders.GetKitchenBoardAsync(
            _currentUser.TenantId!.Value, AllowedBranches(), ct);

        if (branchId.HasValue)
        {
            tickets = tickets.Where(t => t.BranchId == branchId.Value).ToList();
        }

        return Json(new
        {
            tickets = tickets.Select(t => new
            {
                t.OrderId,
                t.OrderNumber,
                t.BranchId,
                t.BranchName,
                t.TableNumber,
                OrderType = t.OrderType.ToString(),
                Status = t.Status.ToString(),
                CreatedAtMs = new DateTimeOffset(DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc))
                    .ToUnixTimeMilliseconds(),
                t.Notes,
                Items = t.Items.Select(i => new { i.Name, i.Quantity, i.Notes })
            })
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance([FromBody] KitchenAdvanceRequest request, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return Unauthorized();
        }

        if (!Enum.TryParse<OrderStatus>(request.Status, ignoreCase: true, out var status)
            || !KitchenMoves.Contains(status))
        {
            return Json(new { ok = false, error = "That is not a kitchen step." });
        }

        var result = await _orders.ChangeStatusAsync(
            _currentUser.TenantId!.Value,
            request.OrderId,
            _currentUser.UserId,
            status,
            AllowedBranches(),
            ct);

        return result.Succeeded
            ? Json(new { ok = true })
            : Json(new { ok = false, error = result.Error });
    }

    private IReadOnlyCollection<int>? AllowedBranches()
        => _currentUser.SeesAllBranches ? null : _currentUser.BranchIds;
}

public class KitchenAdvanceRequest
{
    public int OrderId { get; set; }
    public string Status { get; set; } = string.Empty;
}
