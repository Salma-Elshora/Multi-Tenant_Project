using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.TenantAdmin)]
public class BranchesController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly BranchService _branches;

    public BranchesController(CurrentUser currentUser, BranchService branches)
    {
        _currentUser = currentUser;
        _branches = branches;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;

        var model = new BranchListViewModel
        {
            Branches = await _branches.ListAsync(tenantId, null, ct),
            Limits = await _branches.GetPlanLimitsAsync(tenantId, ct)
        };

        return View(model);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View("Form", new BranchFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BranchFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _branches.CreateAsync(
            _currentUser.TenantId!.Value,
            _currentUser.UserId,
            model.Name,
            model.Address,
            model.Phone,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Branch \"{model.Name.Trim()}\" created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var branch = await _branches.GetAsync(_currentUser.TenantId!.Value, id, ct);
        if (branch is null)
        {
            return NotFound();
        }

        return View("Form", new BranchFormViewModel
        {
            BranchId = branch.BranchId,
            Name = branch.Name,
            Address = branch.Address,
            Phone = branch.Phone
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, BranchFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.BranchId = id;
            return View("Form", model);
        }

        var result = await _branches.UpdateAsync(
            _currentUser.TenantId!.Value,
            id,
            _currentUser.UserId,
            model.Name,
            model.Address,
            model.Phone,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            model.BranchId = id;
            return View("Form", model);
        }

        TempData["Success"] = "Branch updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var result = await _branches.SetActiveAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, active, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (active ? "Branch reopened." : "Branch closed.")
            : result.Error;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var result = await _branches.DeleteAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Branch deleted."
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}
