using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Resturanto.Business.Services;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Controllers;

[AllowAnonymous]
public class RestaurantSiteController : Controller
{
    private readonly WebsiteService _websites;

    public RestaurantSiteController(WebsiteService websites)
    {
        _websites = websites;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string slug, int? branchId, CancellationToken ct)
    {
        var site = await _websites.GetPublicSiteAsync(slug, branchId, ct);
        if (site is null)
        {
            return NotFound();
        }

        return View(new PublicSiteViewModel
        {
            Site = site,
            OrderForm = new PublicOrderFormModel
            {
                BranchId = site.SelectedBranchId,
                OrderType = "Takeaway"
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Order(string slug, PublicOrderFormModel model, CancellationToken ct)
    {
        var site = await _websites.GetPublicSiteAsync(slug, model.BranchId, ct);
        if (site is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Please check your order details.";

            return View("Index", new PublicSiteViewModel
            {
                Site = site,
                OrderForm = model,
                ErrorMessage = firstError
            });
        }

        var result = await _websites.PlacePublicOrderAsync(
            slug,
            new PublicOrderRequest
            {
                BranchId = model.BranchId,
                OrderType = model.OrderType,
                CustomerName = model.CustomerName,
                CustomerPhone = model.CustomerPhone,
                DeliveryAddress = model.DeliveryAddress,
                Notes = model.Notes,
                Lines = model.Lines
            },
            ct);

        if (!result.Succeeded)
        {
            return View("Index", new PublicSiteViewModel
            {
                Site = site,
                OrderForm = model,
                ErrorMessage = result.Error
            });
        }

        var (orderId, orderNumber) = result.Value;
        return RedirectToAction(nameof(Confirmation), new { slug = site.Slug, id = orderId, number = orderNumber });
    }

    [HttpGet]
    public async Task<IActionResult> Confirmation(string slug, int id, int number, CancellationToken ct)
    {
        var confirmation = await _websites.GetPublicOrderConfirmationAsync(slug, id, number, ct);
        if (confirmation is null)
        {
            return NotFound();
        }

        return View(new PublicOrderConfirmationViewModel
        {
            Slug = slug,
            Order = confirmation
        });
    }
}
