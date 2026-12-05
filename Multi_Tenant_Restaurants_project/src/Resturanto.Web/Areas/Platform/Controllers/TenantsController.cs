using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Platform.Controllers;

[Area("Platform")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public class TenantsController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly PlatformService _platform;

    public TenantsController(CurrentUser currentUser, PlatformService platform)
    {
        _currentUser = currentUser;
        _platform = platform;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, string status = "all", CancellationToken ct = default)
    {
        bool? activeOnly = status switch
        {
            "active" => true,
            "suspended" => false,
            _ => null
        };

        var model = new PlatformTenantsViewModel
        {
            Tenants = await _platform.GetTenantsAsync(search, activeOnly, ct),
            Search = search,
            Status = status
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var result = await _platform.SetTenantActiveAsync(id, _currentUser.UserId, active, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (active ? "Tenant reactivated." : "Tenant suspended. Staff can no longer sign in or use the app.")
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}
