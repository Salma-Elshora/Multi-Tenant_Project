using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.Staff)]
public class OrdersController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly OrderService _orders;

    public OrdersController(CurrentUser currentUser, OrderService orders)
    {
        _currentUser = currentUser;
        _orders = orders;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? from,
        DateTime? to,
        OrderStatus? status,
        int? branchId,
        string? search,
        CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;
        var today = DateTime.Now.Date;

        var fromDate = (from ?? today).Date;
        var toDate = (to ?? today).Date;

        if (toDate < fromDate)
        {
            toDate = fromDate;
        }

        var orders = await _orders.GetOrdersAsync(
            tenantId,
            AllowedBranches(),
            fromDate.ToUniversalTime(),
            toDate.AddDays(1).ToUniversalTime(),
            status,
            branchId,
            search,
            ct);

        return View(new OrderListViewModel
        {
            Orders = orders,
            Branches = await _orders.GetBranchesAsync(tenantId, AllowedBranches(), ct),
            From = fromDate,
            To = toDate,
            Status = status,
            BranchId = branchId,
            Search = search
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var order = await _orders.GetOrderAsync(
            _currentUser.TenantId!.Value, id, AllowedBranches(), ct);

        if (order is null)
        {
            return NotFound();
        }

        return View(new OrderDetailsViewModel
        {
            Order = order,
            CanTakePayment = order.Status is not (OrderStatus.Completed or OrderStatus.Cancelled)
                             && order.Payments.All(p => p.Status != PaymentStatus.Completed)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.PosOperator)]
    public async Task<IActionResult> Advance(int id, OrderStatus status, CancellationToken ct)
    {
        var result = await _orders.ChangeStatusAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, status, AllowedBranches(), ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? $"Order moved to {status}."
            : result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.PosOperator)]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var result = await _orders.CancelAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, AllowedBranches(), ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Order cancelled."
            : result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = AuthorizationPolicies.PosOperator)]
    public async Task<IActionResult> Pay(int id, PaymentMethod method, CancellationToken ct)
    {
        var result = await _orders.TakePaymentAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, method, AllowedBranches(), ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? $"Payment of {result.Value:N2} EGP recorded. Order closed."
            : result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    private IReadOnlyCollection<int>? AllowedBranches()
        => _currentUser.SeesAllBranches ? null : _currentUser.BranchIds;
}
