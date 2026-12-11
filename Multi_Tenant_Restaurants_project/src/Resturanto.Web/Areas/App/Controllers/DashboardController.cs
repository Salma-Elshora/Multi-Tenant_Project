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
public class DashboardController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly DashboardService _dashboard;
    private readonly AccountService _accounts;
    private readonly WebsiteService _websites;
    private readonly ReportService _reports;

    public DashboardController(
        CurrentUser currentUser,
        DashboardService dashboard,
        AccountService accounts,
        WebsiteService websites,
        ReportService reports)
    {
        _currentUser = currentUser;
        _dashboard = dashboard;
        _accounts = accounts;
        _websites = websites;
        _reports = reports;
    }

    [HttpGet("/App")]
    [HttpGet("/App/Dashboard")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account");
        }

        var tenantId = _currentUser.TenantId!.Value;

        // null = every branch. An empty list = a user with no branch assignment yet.
        IReadOnlyCollection<int>? allowedBranches = _currentUser.SeesAllBranches
            ? null
            : _currentUser.BranchIds;

        var summary = await _dashboard.GetTenantDashboardAsync(tenantId, allowedBranches, ct);
        var subscription = await _accounts.GetActiveSubscriptionAsync(tenantId, ct);
        var website = await _websites.GetSettingsAsync(tenantId, ct);
        var finance = _currentUser.Role is MembershipRole.Owner or MembershipRole.Manager or MembershipRole.Accountant
            ? await _reports.GetFinanceReportAsync(
                tenantId,
                allowedBranches,
                DateTime.UtcNow.Date.AddDays(-29),
                DateTime.UtcNow.Date.AddDays(1),
                ct: ct)
            : null;

        var model = new AppDashboardViewModel
        {
            FullName = _currentUser.FullName,
            RestaurantName = _currentUser.TenantName ?? "Restaurant",
            RoleLabel = _currentUser.RoleLabel,
            PlanName = subscription?.Plan?.Name,
            DaysLeft = subscription is null
                ? null
                : Math.Max(0, (subscription.EndDate.Date - DateTime.UtcNow.Date).Days),
            WebsiteSlug = website?.Slug,
            IsWebsitePublished = website?.IsPublished ?? false,
            Summary = summary,
            Finance = finance
        };

        return View(model);
    }
}