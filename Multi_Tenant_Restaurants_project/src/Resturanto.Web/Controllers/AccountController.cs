using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;
using Resturanto.Web.ViewModels;

namespace Resturanto.Web.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly AccountService _accounts;
    private readonly IWebHostEnvironment _environment;
    private readonly bool _googleLoginEnabled;

    public AccountController(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        AccountService accounts,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _users = users;
        _signIn = signIn;
        _accounts = accounts;
        _environment = environment;
        _googleLoginEnabled = !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"])
            && !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientSecret"]);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            // Each kind of account has its own home; never bounce an admin into a tenant area.
            return User.HasClaim(ClaimNames.PlatformAdmin, "true")
                ? RedirectToAction("Index", "Dashboard", new { area = "Platform" })
                : RedirectToAction("Index", "Dashboard", new { area = "App" });
        }

        ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        var user = await _users.FindByEmailAsync(model.Email.Trim());

        // Same message for "no such user" and "wrong password": do not leak which emails exist.
        if (user is null || !user.IsActive)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        var check = await _signIn.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);

        if (check.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Too many failed attempts. Try again in a few minutes.");
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        if (!check.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        return await SignInAndRedirectAsync(user, model.RememberMe, model.ReturnUrl, ct);
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin(string provider, string? returnUrl = null)
    {
        if (!_googleLoginEnabled || !string.Equals(provider, "Google", StringComparison.Ordinal))
        {
            return NotFound();
        }

        var callbackUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
        var properties = _signIn.ConfigureExternalAuthenticationProperties(provider, callbackUrl!);
        return Challenge(properties, provider);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, CancellationToken ct = default)
    {
        if (!_googleLoginEnabled)
        {
            return RedirectToAction(nameof(Login));
        }

        var info = await _signIn.GetExternalLoginInfoAsync();
        if (info is null || !string.Equals(info.LoginProvider, "Google", StringComparison.Ordinal))
        {
            TempData["Error"] = "Google sign-in could not be completed. Please try again.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        var user = await _users.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
        if (user is null)
        {
            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            var emailIsVerified = string.Equals(
                info.Principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);

            // Only connect Google to an existing account when Google confirms the email.
            if (string.IsNullOrWhiteSpace(email) || !emailIsVerified)
            {
                TempData["Error"] = "Google did not provide a verified email address. Sign in with your email and password.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var existingUser = await _users.FindByEmailAsync(email.Trim());
            if (existingUser is not null)
            {
                TempData["Error"] = "This email already belongs to a Resturanto account. Sign in with its email and password; Google linking for existing accounts is not available yet.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var createResult = await _accounts.CreateGoogleAccountAsync(
                info.Principal.FindFirstValue(ClaimTypes.Name) ?? email.Trim(),
                email,
                info.LoginProvider,
                info.ProviderKey,
                ct);

            if (!createResult.Succeeded || createResult.Value is null)
            {
                TempData["Error"] = createResult.Error ?? "Google registration failed. Please try again.";
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            user = createResult.Value;
            await _signIn.SignInWithClaimsAsync(user, isPersistent: true, BaseClaims(user));
            return RedirectToAction(nameof(CompleteGoogleRegistration));
        }

        if (!user.IsActive)
        {
            TempData["Error"] = "This account is inactive. Please contact your platform administrator.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        return await SignInAndRedirectAsync(user, rememberMe: true, returnUrl, ct);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register()
    {
        ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
        return View(new RegisterViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        var result = await _accounts.RegisterOwnerAsync(
            new RegisterOwnerRequest(model.FullName, model.Email, model.Password, model.RestaurantName),
            ct);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Registration failed.");
            ViewBag.GoogleLoginEnabled = _googleLoginEnabled;
            return View(model);
        }

        var user = await _users.FindByEmailAsync(model.Email.Trim());
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "Account created but sign in failed. Please log in.");
            return RedirectToAction(nameof(Login));
        }

        var memberships = await _accounts.GetMembershipsAsync(user.Id, ct);
        var membership = memberships.FirstOrDefault();

        if (membership is null)
        {
            return RedirectToAction(nameof(Login));
        }

        await SignInTenantAsync(user, membership, isPersistent: false);
        TempData["Success"] = "Your restaurant is ready. Add your menu and publish your page.";
        return RedirectToAction("Index", "Dashboard", new { area = "App" });
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> CompleteGoogleRegistration(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
        {
            return RedirectToAction(nameof(Login));
        }

        var memberships = await _accounts.GetMembershipsAsync(userId.Value, ct);
        if (memberships.Count > 0)
        {
            var existingUser = await _users.FindByIdAsync(userId.Value.ToString());
            return existingUser is null
                ? RedirectToAction(nameof(Login))
                : await SignInAndRedirectAsync(existingUser, rememberMe: true, returnUrl: null, ct);
        }

        if (!await _accounts.CanCompleteGoogleOwnerRegistrationAsync(userId.Value))
        {
            return Forbid();
        }

        return View(new GoogleRegistrationViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteGoogleRegistration(
        GoogleRegistrationViewModel model,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
        {
            return RedirectToAction(nameof(Login));
        }

        if (!await _accounts.CanCompleteGoogleOwnerRegistrationAsync(userId.Value))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _accounts.CompleteGoogleOwnerRegistrationAsync(
            userId.Value, model.RestaurantName, ct);
        if (!result.Succeeded || result.Value is null)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "Restaurant registration failed.");
            return View(model);
        }

        var user = await _users.FindByIdAsync(userId.Value.ToString());
        var membership = await _accounts.FindMembershipAsync(userId.Value, result.Value.TenantId, ct);
        if (user is null || membership is null)
        {
            return RedirectToAction(nameof(Login));
        }

        await SignInTenantAsync(user, membership, isPersistent: true);
        TempData["Success"] = "Your restaurant is ready. Add your menu and publish your page.";
        return RedirectToAction("Index", "Dashboard", new { area = "App" });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProfilePhoto(IFormFile? image, string? returnUrl, CancellationToken ct)
    {
        var userId = GetUserId();
        var user = userId.HasValue ? await _users.FindByIdAsync(userId.Value.ToString()) : null;
        if (user is null || image is null || image.Length == 0)
        {
            return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
        }

        if (image.Length > 2 * 1024 * 1024)
        {
            TempData["Error"] = "Choose a profile image smaller than 2 MB.";
            return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
        }

        var extension = Path.GetExtension(image.FileName).ToLowerInvariant();
        var contentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => string.Empty
        };
        if (contentType.Length == 0 || !string.Equals(image.ContentType, contentType, StringComparison.OrdinalIgnoreCase)
            || !await HasValidImageHeaderAsync(image, extension, ct))
        {
            TempData["Error"] = "Use a valid JPG, PNG, or WebP image.";
            return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
        }

        var webRoot = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
        var folder = Path.Combine(webRoot, "uploads", "profiles");
        Directory.CreateDirectory(folder);
        var fileName = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + extension;
        await using (var output = System.IO.File.Create(Path.Combine(folder, fileName)))
        {
            await image.CopyToAsync(output, ct);
        }

        user.ProfileImageUrl = $"/uploads/profiles/{fileName}";
        var update = await _users.UpdateAsync(user);
        if (!update.Succeeded)
        {
            TempData["Error"] = "Your profile photo could not be saved.";
            return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
        }

        await _signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Profile photo updated.";
        return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    private static async Task<bool> HasValidImageHeaderAsync(IFormFile image, string extension, CancellationToken ct)
    {
        var header = new byte[12];
        await using var input = image.OpenReadStream();
        var read = await input.ReadAsync(header.AsMemory(0, header.Length), ct);
        return extension switch
        {
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".webp" => read >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> ChooseTenant(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
        {
            return RedirectToAction(nameof(Login));
        }

        var memberships = await _accounts.GetMembershipsAsync(userId.Value, ct);
        if (memberships.Count == 0)
        {
            return RedirectToAction(nameof(AccessDenied));
        }

        var model = new ChooseTenantViewModel
        {
            Tenants = memberships
                .Select(m => new ChooseTenantViewModel.TenantChoice
                {
                    TenantId = m.TenantId,
                    TenantName = m.TenantName,
                    Role = m.Role.ToString()
                })
                .ToList()
        };

        return View(model);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChooseTenant(int tenantId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null)
        {
            return RedirectToAction(nameof(Login));
        }

        var membership = await _accounts.FindMembershipAsync(userId.Value, tenantId, ct);
        if (membership is null)
        {
            // The posted tenant is not one of this user's memberships.
            return Forbid();
        }

        var user = await _users.FindByIdAsync(userId.Value.ToString());
        if (user is null)
        {
            return RedirectToAction(nameof(Login));
        }

        await SignInTenantAsync(user, membership, isPersistent: true);
        return RedirectToAction("Index", "Dashboard", new { area = "App" });
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private async Task<IActionResult> SignInAndRedirectAsync(
        ApplicationUser user,
        bool rememberMe,
        string? returnUrl,
        CancellationToken ct)
    {
        if (user.IsPlatformAdmin)
        {
            var claims = BaseClaims(user);
            claims.Add(new Claim(ClaimNames.PlatformAdmin, "true"));
            await _signIn.SignInWithClaimsAsync(user, rememberMe, claims);
            return RedirectToAction("Index", "Dashboard", new { area = "Platform" });
        }

        var memberships = await _accounts.GetMembershipsAsync(user.Id, ct);

        if (memberships.Count == 0)
        {
            var logins = await _users.GetLoginsAsync(user);
            if (logins.Any(login => login.LoginProvider == "Google")
                && await _accounts.CanCompleteGoogleOwnerRegistrationAsync(user.Id))
            {
                await _signIn.SignInWithClaimsAsync(user, rememberMe, BaseClaims(user));
                return RedirectToAction(nameof(CompleteGoogleRegistration));
            }

            ModelState.AddModelError(string.Empty,
                "Your account has no active restaurant access. Ask the restaurant owner to invite you.");
            return View(nameof(Login), new LoginViewModel { Email = user.Email ?? string.Empty });
        }

        if (memberships.Count > 1)
        {
            // Sign in without a tenant, then let the user pick one.
            await _signIn.SignInWithClaimsAsync(user, rememberMe, BaseClaims(user));
            return RedirectToAction(nameof(ChooseTenant));
        }

        await SignInTenantAsync(user, memberships[0], rememberMe);

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard", new { area = "App" });
    }

    private async Task SignInTenantAsync(ApplicationUser user, MembershipOption membership, bool isPersistent)
    {
        var claims = BaseClaims(user);
        claims.Add(new Claim(ClaimNames.TenantId, membership.TenantId.ToString()));
        claims.Add(new Claim(ClaimNames.Role, membership.Role.ToString()));

        await _signIn.SignInWithClaimsAsync(user, isPersistent, claims);
    }

    private static List<Claim> BaseClaims(ApplicationUser user)
    {
        return new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email ?? string.Empty)
        };
    }

    private Guid? GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
