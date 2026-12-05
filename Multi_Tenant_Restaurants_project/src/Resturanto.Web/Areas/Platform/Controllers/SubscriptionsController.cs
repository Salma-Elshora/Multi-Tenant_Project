using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Platform.Controllers;

[Area("Platform")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public class SubscriptionsController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly PlatformService _platform;

    public SubscriptionsController(CurrentUser currentUser, PlatformService platform)
    {
        _currentUser = currentUser;
        _platform = platform;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? tenantId, SubscriptionStatus? status, CancellationToken ct)
    {
        var tenants = await _platform.GetTenantOptionsAsync(ct);
        var plans = await _platform.GetPlanOptionsAsync(ct);

        var model = new PlatformSubscriptionsViewModel
        {
            Subscriptions = await _platform.GetSubscriptionsAsync(tenantId, status, ct),
            Tenants = tenants,
            Plans = plans,
            TenantId = tenantId,
            Status = status,
            AssignTenantId = tenantId ?? tenants.FirstOrDefault()?.TenantId ?? 0,
            AssignPlanId = plans.FirstOrDefault()?.PlanId ?? 0
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(int tenantId, int planId, int? durationDays, CancellationToken ct)
    {
        var result = await _platform.AssignSubscriptionAsync(
            _currentUser.UserId, tenantId, planId, durationDays, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Subscription updated for the tenant."
            : result.Error;

        return RedirectToAction(nameof(Index), new { tenantId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var result = await _platform.CancelSubscriptionAsync(_currentUser.UserId, id, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Subscription cancelled."
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}