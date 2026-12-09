using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.TenantAdmin)]
public class EmployeesController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly EmployeeService _employees;

    public EmployeesController(CurrentUser currentUser, EmployeeService employees)
    {
        _currentUser = currentUser;
        _employees = employees;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;

        var model = new EmployeeListViewModel
        {
            Employees = await _employees.ListAsync(tenantId, _currentUser.UserId, ct),
            Limits = await _employees.GetLimitsAsync(tenantId, ct)
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var branches = await _employees.GetBranchOptionsAsync(tenantId, ct);

        return View("Form", new EmployeeFormViewModel
        {
            Role = MembershipRole.Cashier,
            IsActive = true,
            BranchIds = branches.Select(b => b.BranchId).ToList(),
            Branches = branches
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EmployeeFormViewModel model, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        model.Branches = await _employees.GetBranchOptionsAsync(tenantId, ct);

        var password = model.Password ?? string.Empty;
        if (password.Length < 8)
        {
            ModelState.AddModelError(nameof(model.Password), "Use at least 8 characters, including a number.");
        }

        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _employees.CreateAsync(
            tenantId,
            _currentUser.UserId,
            model.FullName,
            model.Email,
            model.Phone,
            password,
            model.Role,
            model.BranchIds,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"{model.FullName.Trim()} can now sign in with the password you set.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var employee = await _employees.GetAsync(tenantId, id, ct);

        if (employee is null)
        {
            return NotFound();
        }

        return View("Form", new EmployeeFormViewModel
        {
            MembershipId = employee.MembershipId,
            FullName = employee.FullName,
            Email = employee.Email,
            Phone = employee.Phone,
            Role = employee.Role,
            IsActive = employee.IsActive,
            BranchIds = employee.BranchIds.ToList(),
            Branches = await _employees.GetBranchOptionsAsync(tenantId, ct)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, EmployeeFormViewModel model, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        model.Branches = await _employees.GetBranchOptionsAsync(tenantId, ct);

        // Email is the sign-in name and stays fixed; changing it would need a confirmation flow.
        ModelState.Remove(nameof(model.Email));

        if (!ModelState.IsValid)
        {
            model.MembershipId = id;
            return View("Form", model);
        }

        var result = await _employees.UpdateAsync(
            tenantId,
            id,
            _currentUser.UserId,
            model.FullName,
            model.Phone,
            model.Role,
            model.IsActive,
            model.BranchIds,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            model.MembershipId = id;
            var current = await _employees.GetAsync(tenantId, id, ct);
            model.Email = current?.Email ?? model.Email;
            return View("Form", model);
        }

        TempData["Success"] = "Team member updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var result = await _employees.SetActiveAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, active, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (active ? "Team member enabled." : "Team member disabled. They cannot sign in until re-enabled.")
            : result.Error;

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Password(int id, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var employee = await _employees.GetAsync(tenantId, id, ct);

        if (employee is null)
        {
            return NotFound();
        }

        return View(new ResetPasswordViewModel
        {
            MembershipId = employee.MembershipId,
            FullName = employee.FullName,
            Email = employee.Email
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Password(int id, ResetPasswordViewModel model, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var employee = await _employees.GetAsync(tenantId, id, ct);

        if (employee is null)
        {
            return NotFound();
        }

        model.MembershipId = id;
        model.FullName = employee.FullName;
        model.Email = employee.Email;

        if (string.IsNullOrWhiteSpace(model.NewPassword) || model.NewPassword.Length < 8)
        {
            ModelState.AddModelError(nameof(model.NewPassword), "Use at least 8 characters, including a number.");
        }

        if (model.NewPassword != model.ConfirmPassword)
        {
            ModelState.AddModelError(nameof(model.ConfirmPassword), "The two passwords do not match.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _employees.ResetPasswordAsync(
            tenantId, id, _currentUser.UserId, model.NewPassword!, ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = $"Password reset for {employee.FullName}. Share the new password with them.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int id, CancellationToken ct)
    {
        var result = await _employees.RemoveAsync(
            _currentUser.TenantId!.Value, id, _currentUser.UserId, ct);

        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Team member removed."
            : result.Error;

        return RedirectToAction(nameof(Index));
    }
}
