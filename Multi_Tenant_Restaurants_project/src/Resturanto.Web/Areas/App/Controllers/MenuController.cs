using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.TenantAdmin)]
public class MenuController : Controller
{
    private const long MaxImageSize = 5 * 1024 * 1024;
    private readonly CurrentUser _currentUser;
    private readonly MenuService _menu;
    private readonly IWebHostEnvironment _environment;

    public MenuController(CurrentUser currentUser, MenuService menu, IWebHostEnvironment environment)
    {
        _currentUser = currentUser;
        _menu = menu;
        _environment = environment;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? categoryId, string? search, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;

        var model = new MenuIndexViewModel
        {
            Items = await _menu.GetItemsAsync(tenantId, categoryId, search, ct: ct),
            Categories = await _menu.GetCategoryOptionsAsync(tenantId, ct),
            CategoryId = categoryId,
            Search = search
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> CreateItem(CancellationToken ct)
    {
        var categories = await _menu.GetCategoryOptionsAsync(_currentUser.TenantId!.Value, ct);

        if (categories.Count == 0)
        {
            TempData["Error"] = "Create a category first, then add items to it.";
            return RedirectToAction(nameof(Categories));
        }

        return View("ItemForm", new MenuItemFormViewModel
        {
            CategoryId = categories[0].CategoryId,
            Categories = categories
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateItem(MenuItemFormViewModel model, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        model.Categories = await _menu.GetCategoryOptionsAsync(tenantId, ct);

        if (!ModelState.IsValid)
        {
            return View("ItemForm", model);
        }

        var imagePath = await SaveImageAsync(model.ImageUpload, ct);
        if (!ModelState.IsValid)
        {
            return View("ItemForm", model);
        }

        var result = await _menu.CreateItemAsync(
            tenantId, _currentUser.UserId, model.CategoryId, model.Name, model.Description, model.Price, ct, imagePath);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("ItemForm", model);
        }

        TempData["Success"] = $"\"{model.Name.Trim()}\" added to the menu.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> EditItem(int id, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var item = await _menu.GetItemAsync(tenantId, id, ct);

        if (item is null)
        {
            return NotFound();
        }

        return View("ItemForm", new MenuItemFormViewModel
        {
            MenuItemId = item.MenuItemId,
            CategoryId = item.CategoryId,
            Name = item.Name,
            Description = item.Description,
            Price =