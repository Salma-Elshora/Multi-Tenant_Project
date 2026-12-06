using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

/// <summary>Read-only financial reports for owners, managers, and accountants.</summary>
[Area("App")]
[Authorize(Policy = AuthorizationPolicies.FinanceTeam)]
public class ReportsController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly ReportService _reports;

    public ReportsController(CurrentUser currentUser, ReportService reports)
    {
        _currentUser = currentUser;
        _reports = reports;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? from,
        DateTime? to,
        int? branchId,
        PaymentMethod? paymentMethod,
        CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;
        var today = DateTime.Now.Date;
        var fromDate = (from ?? today.AddDays(-30)).Date;
        var toDate = (to ?? today).Date;

        if (toDate < fromDate)
        {
            toDate = fromDate;
        }

        var allowed = AllowedBranches();
        var report = await _reports.GetFinanceReportAsync(
            tenantId,
            allowed,
            fromDate.ToUniversalTime(),
            toDate.AddDays(1).ToUniversalTime(),
            branchId,
            paymentMethod,
            ct);

        return View(new FinanceReportViewModel
        {
            Report = report,
            Branches = await _reports.GetBranchOptionsAsync(tenantId, allowed, ct),
            From = fromDate,
            To = toDate,
            BranchId = branchId,
            PaymentMethod = paymentMethod
        });
    }

    private IReadOnlyCollection<int>? AllowedBranches()
        => _currentUser.SeesAllBranches ? null : _currentUser.BranchIds;
}