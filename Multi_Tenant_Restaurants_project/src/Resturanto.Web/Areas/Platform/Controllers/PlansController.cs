using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.Platform.Controllers;

[Area("Platform")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public class PlansController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly PlatformService _platform;

    public PlansController(CurrentUser currentUser, PlatformService platform)
    {
        _currentUser = currentUser;
        _platform = platform;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View(new PlatformPlansViewModel
        {
            Plans = await _platform.GetPlansAsync(ct)
        });
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View("Form", new PlanFormViewModel { DisplayOrder = 1 });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PlanFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _platform.CreatePlanAsync(
            _currentUser.UserId,
            model.Name,
            model.Description,
            model.Price,
            model.BillingPeriod,
            model.MaxBranches,
            model.MaxUsers,
            model.DisplayOrder,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Plan \"{model.Name.Trim()}\" created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var plan = await _platform.GetPlanAsync(id, ct);
        if (plan is null)
        {
            return NotFound();
        }

        return View("Form", new PlanFormViewModel
        {
            PlanId = plan.PlanId,
            Name = plan.Name,
            Description = plan.Description,
            Price = plan.Price,
            BillingPeriod = plan.BillingPeriod,
            MaxBranches = plan.MaxBranches,
            MaxUsers = plan.MaxUsers,
            DisplayOrder = plan.DisplayOrder
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PlanFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.PlanId = id;
            return View("Form", model);
        }

        var result = await _platform.UpdatePlanAsync(
            id,
            _currentUser.UserId,
            model.Name,
            model.Description,
            model.Price,
            model.BillingPeriod,
            model.MaxBranches,
            model.MaxUsers,
            model.DisplayOrder,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            model.PlanId = id;
            return View("Form", model);
        }

        TempData["Success"] = "Plan updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var result = await _platform.SetPlanActiveAsync(id, _currentUser.UserId, active, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (active ? "Plan activated." : "Plan deactivated.")
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}
