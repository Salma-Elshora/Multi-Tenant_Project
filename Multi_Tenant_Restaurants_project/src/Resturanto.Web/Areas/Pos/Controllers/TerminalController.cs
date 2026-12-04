using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Pos.Controllers;

[Area("Pos")]
[Authorize(Policy = AuthorizationPolicies.PosOperator)]
public class TerminalController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly OrderService _orders;

    public TerminalController(CurrentUser currentUser, OrderService orders)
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

        var tenantId = _currentUser.TenantId!.Value;
        var allowed = AllowedBranches();
        var branches = await _orders.GetBranchesAsync(tenantId, allowed, ct);

        var selected = branchId.HasValue
            ? branches.FirstOrDefault(b => b.BranchId == branchId.Value)
            : branches.FirstOrDefault();

        selected ??= branches.FirstOrDefault();

        return View(new PosViewModel
        {
            Branches = branches,
            BranchId = selected?.BranchId ?? 0,
            BranchName = selected?.Name ?? string.Empty
        });
    }

    [HttpGet]
    public async Task<IActionResult> Menu(int branchId, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return Unauthorized();
        }

        var result = await _orders.GetPosMenuAsync(
            _currentUser.TenantId!.Value, AllowedBranches(), branchId, ct);

        if (!result.Succeeded)
        {
            return Json(new { error = result.Error });
        }

        var (id, name, categories) = result.Value!;

        return Json(new
        {
            branchId = id,
            branchName = name,
            categories = categories.Select(c => new
            {
                c.CategoryId,
                c.Name,
                Items = c.Items.Select(i => new
                {
                    i.MenuItemId,
                    i.CategoryId,
                    i.Name,
                    i.Description,
                    i.Price,
                    i.IsAvailable
                })
            })
        });
    }

    [HttpGet]
    public async Task<IActionResult> Tables(int branchId, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return Unauthorized();
        }

        var tables = await _orders.GetTablesAsync(
            _currentUser.TenantId!.Value, AllowedBranches(), branchId, ct);

        return Json(tables.Select(t => new
        {
            t.TableId,
            t.TableNumber,
            t.Capacity,
            t.IsOccupied,
            t.OpenOrderNumber
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return Unauthorized();
        }

        var result = await _orders.CheckoutAsync(
            _currentUser.TenantId!.Value,
            _currentUser.UserId,
            AllowedBranches(),
            request,
            ct);

        if (!result.Succeeded)
        {
            return Json(new { ok = false, error = result.Error });
        }

        var outcome = result.Value!;

        return Json(new
        {
            ok = true,
            outcome.OrderId,
            outcome.OrderNumber,
            outcome.Total,
            outcome.Paid,
            outcome.Message
        });
    }

    /// <summary>Null means "all branches"; a cashier or waiter only gets their assigned ones.</summary>
    private IReadOnlyCollection<int>? AllowedBranches()
        => _currentUser.SeesAllBranches ? null : _currentUser.BranchIds;
}