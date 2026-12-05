using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Platform.Controllers;

[Area("Platform")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public class DashboardController : Controller
{
    private readonly PlatformService _platform;
    private readonly IWebHostEnvironment _environment;

    public DashboardController(PlatformService platform, IWebHostEnvironment environment)
    {
        _platform = platform;
        _environment = environment;
    }

    [HttpGet("/Platform")]
    [HttpGet("/Platform/Dashboard")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var overview = await _platform.GetOverviewAsync(ct);
        ViewData["Environment"] = _environment.EnvironmentName;
        return View(new PlatformDashboardViewModel { Overview = overview });
    }
}
