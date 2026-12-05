using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.PosOperator)]
public class CustomersController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly CustomerService _customers;

    public CustomersController(CurrentUser currentUser, CustomerService customers)
    {
        _currentUser = currentUser;
        _customers = customers;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var list = await _customers.ListAsync(_currentUser.TenantId!.Value, AllowedBranches(), search, ct);
        return View(new CustomerListViewModel
        {
            Customers = list,
            Search = search
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var detail = await _customers.GetDetailsAsync(
            _currentUser.TenantId!.Value, id, AllowedBranches(), ct);

        if (detail is null)
        {
            return NotFound();
        }

        return View(new CustomerDetailsViewModel { Customer = detail });
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View("Form", new CustomerFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CustomerFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var result = await _customers.CreateAsync(
            _currentUser.TenantId!.Value,
            _currentUser.UserId,
            model.Name,
            model.Phone,
            model.Email,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }

        TempData["Success"] = $"Customer \"{model.Name.Trim()}\" added.";
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var customer = await _customers.GetAsync(_currentUser.TenantId!.Value, id, ct);
        if (customer is null)
        {
            return NotFound();
        }

        return View("Form", new CustomerFormViewModel
        {
            CustomerId = customer.CustomerId,
            Name = customer.Name,
            Phone = customer.Phone,
            Email = customer.Email
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, CustomerFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            model.CustomerId = id;
            return View("Form", model);
        }

        var result = await _customers.UpdateAsync(
            _currentUser.TenantId!.Value,
            id,
            _currentUser.UserId,
            model.Name,
            model.Phone,
            model.Email,
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            model.CustomerId = id;
            return View("Form", model);
        }

        TempData["Success"] = "Customer updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private IReadOnlyCollection<int>? AllowedBranches()
        => _currentUser.SeesAllBranches ? null : _currentUser.BranchIds;
}
