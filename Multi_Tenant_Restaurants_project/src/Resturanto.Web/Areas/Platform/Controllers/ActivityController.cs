using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Platform.Controllers;

[Area("Platform")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public class ActivityController : Controller
{
    private readonly PlatformService _platform;

    public ActivityController(PlatformService platform)
    {
        _platform = platform;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? tenantId, string? search, CancellationToken ct)
    {
        var model = new PlatformActivityViewModel
        {
            Items = await _platform.GetActivityLogsAsync(tenantId, search, ct),
            Tenants = await _platform.GetTenantOptionsAsync(ct),
            TenantId = tenantId,
            Search = search
        };

        return View(model);
    }
}
