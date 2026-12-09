using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.TenantAdmin)]
public class TablesController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly TableService _tables;

    public TablesController(CurrentUser currentUser, TableService tables)
    {
        _currentUser = currentUser;
        _tables = tables;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? branchId, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;

        var model = new TableListViewModel
        {
            Tables = await _tables.ListAsync(tenantId, null, branchId, ct),
            Branches = await _tables.GetBranchOptionsAsync(tenantId, null, ct),
            BranchId = branchId
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? branchId, CancellationToken ct)
    {
        var branches = await _tables.GetBranchOptionsAsync(_currentUser.TenantId!.Value, null, ct);

        if (branches.Count == 0)
        {
            TempData["Error"] = "Add an active branch before adding tables.";
            return RedirectToAction(nameof(Index));
        }

        return View("Form", new TableFormViewModel
        {
            BranchId = branchId ?? branches[0].BranchId,
            Branches = branches
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TableFormViewModel model, CancellationToken ct)
    {
        model.Branches = await _tables.GetBranchOptionsAsync(_currentUser.TenantId!.Value, null, ct);

        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _tables.CreateAsync(
            _currentUser.TenantId!.Value,
            _currentUser.UserId,
            model.BranchId,
            model.TableNumber,
            model.Capacity,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Table {model.TableNumber.Trim()} added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var table = await _tables.GetAsync(_currentUser.TenantId!.Value, id, null, ct);
        if (table is null)
        {
            return NotFound();
        }

        return View("Form", new TableFormViewModel
        {
            TableId = table.TableId,
            BranchId = table.BranchId,
            TableNumber = table.TableNumber,
            Capacity = table.Capacity,
            Branches = await _tables.GetBranchOptionsAsync(_currentUser.TenantId!.Value, null, ct)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, TableFormViewModel model, CancellationToken ct)
    {
        model.Branches = await _tables.GetBranchOptionsAsync(_currentUser.TenantId!.Value, null, ct);

        if (!ModelState.IsValid)
        {
            model.TableId = id;
            return View("Form", model);
        }

        var result = await _tables.UpdateAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, model.TableNumber, model.Capacity, ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            model.TableId = id;
            return View("Form", model);
        }

        TempData["Success"] = "Table updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var result = await _tables.SetActiveAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, active, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (active ? "Table is back in service." : "Table taken out of service.")
            : result.Error;

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var result = await _tables.DeleteAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Table deleted."
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}
