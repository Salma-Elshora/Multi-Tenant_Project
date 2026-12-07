using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Web.Security;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Areas.App.Controllers;

[Area("App")]
[Authorize(Policy = AuthorizationPolicies.TenantAdmin)]
public class WebsiteController : Controller
{
    private readonly CurrentUser _currentUser;
    private readonly WebsiteService _websites;
    private readonly IWebHostEnvironment _environment;

    public WebsiteController(CurrentUser currentUser, WebsiteService websites, IWebHostEnvironment environment)
    {
        _currentUser = currentUser;
        _websites = websites;
        _environment = environment;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var settings = await _websites.GetSettingsAsync(_currentUser.TenantId!.Value, ct);
        if (settings is null)
        {
            return NotFound();
        }

        return View(new WebsiteSettingsViewModel
        {
            RestaurantName = settings.RestaurantName,
            Description = settings.Description,
            Slug = settings.Slug,
            IsPublished = settings.IsPublished,
            PrimaryColor = settings.PrimaryColor,
            SecondaryColor = settings.SecondaryColor,
            AboutText = settings.AboutText,
            ContactInfo = settings.ContactInfo,
            Phone = settings.Phone,
            FacebookUrl = settings.FacebookUrl,
            InstagramUrl = settings.InstagramUrl,
            WhatsAppNumber = settings.WhatsAppNumber,
            CurrentHeroImageUrl = settings.HeroImageUrl,
            ActiveBranchCount = settings.ActiveBranchCount
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(WebsiteSettingsViewModel model, CancellationToken ct)
    {
        if (!_currentUser.HasTenant)
        {
            return RedirectToAction("ChooseTenant", "Account", new { area = "" });
        }

        var tenantId = _currentUser.TenantId!.Value;
        var current = await _websites.GetSettingsAsync(tenantId, ct);
        model.ActiveBranchCount = current?.ActiveBranchCount ?? 0;
        model.CurrentHeroImageUrl = current?.HeroImageUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var newHeroImageUrl = await SaveHeroImageAsync(model.HeroImageUpload, ct);
        if (model.HeroImageUpload is not null && newHeroImageUrl is null)
        {
            return View(model);
        }

        var result = await _websites.UpdateSettingsAsync(
            tenantId,
            _currentUser.UserId,
            new UpdateWebsiteSettingsRequest
            {
                RestaurantName = model.RestaurantName,
                Description = model.Description,
                Slug = model.Slug,
                IsPublished = model.IsPublished,
                PrimaryColor = model.PrimaryColor,
                SecondaryColor = model.SecondaryColor,
                AboutText = model.AboutText,
                ContactInfo = model.ContactInfo,
                Phone = model.Phone,
                FacebookUrl = model.FacebookUrl,
                InstagramUrl = model.InstagramUrl,
                WhatsAppNumber = model.WhatsAppNumber,
                HeroImageUrl = newHeroImageUrl ?? current?.HeroImageUrl
            },
            ct);

        if (!result.Succeeded)
        {
            if (newHeroImageUrl is not null) DeleteUploadedImage(newHeroImageUrl);
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        TempData["Success"] = model.IsPublished
            ? "Public website saved and published."
            : "Public website settings saved as draft.";

        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> SaveHeroImageAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return null;

        const long maxImageSize = 5 * 1024 * 1024;
        if (file.Length > maxImageSize)
        {
            ModelState.AddModelError(nameof(WebsiteSettingsViewModel.HeroImageUpload), "Choose an image smaller than 5 MB.");
            return null;
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var contentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => string.Empty
        };
        if (contentType.Length == 0 || !string.Equals(file.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(WebsiteSettingsViewModel.HeroImageUpload), "Use a JPG, PNG, or WebP image.");
            return null;
        }

        var header = new byte[12];
        await using (var input = file.OpenReadStream())
        {
            var read = await input.ReadAsync(header.AsMemory(), ct);
            var valid = extension switch
            {
                ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
                ".png" => read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
                ".webp" => read >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
                _ => false
            };
            if (!valid)
            {
                ModelState.AddModelError(nameof(WebsiteSettingsViewModel.HeroImageUpload), "The selected file is not a valid image.");
                return null;
            }
        }

        var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
        var uploadFolder = Path.Combine(webRoot, "uploads", "restaurant-hero");
        Directory.CreateDirectory(uploadFolder);
        var fileName = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + extension;
        await using (var output = System.IO.File.Create(Path.Combine(uploadFolder, fileName)))
        {
            await file.CopyToAsync(output, ct);
        }

        return $"/uploads/restaurant-hero/{fileName}";
    }

    private void DeleteUploadedImage(string imageUrl)
    {
        var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
        var fileName = Path.GetFileName(imageUrl);
        var filePath = Path.Combine(webRoot, "uploads", "restaurant-hero", fileName);
        if (System.IO.File.Exists(filePath)) System.IO.File.Delete(filePath);
    }
}
