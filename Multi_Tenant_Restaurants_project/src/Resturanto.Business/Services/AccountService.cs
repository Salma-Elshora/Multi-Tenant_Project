using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Logging;
using Resturanto.Business.Results;
using Resturanto.Business.Security;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record RegisterOwnerRequest(
    string FullName,
    string Email,
    string Password,
    string RestaurantName);

public record MembershipOption(int MembershipId, int TenantId, string TenantName, MembershipRole Role);

public record TenantAccess(int TenantId, string TenantName, MembershipRole Role, string WebsiteSlug);


public class AccountService
{
    private const int TrialDays = 14;

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<AccountService> _logger;

    public AccountService(AppDbContext db, UserManager<ApplicationUser> users, ILogger<AccountService> logger)
    {
        _db = db;
        _users = users;
        _logger = logger;
    }


    public async Task<Result<TenantAccess>> RegisterOwnerAsync(RegisterOwnerRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim();

        if (await _users.FindByEmailAsync(email) is not null)
        {
            return Result<TenantAccess>.Failure("This email is already registered. Try signing in instead.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        try
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FullName = request.FullName.Trim()
            };

            var createResult = await _users.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                var message = string.Join(" ", createResult.Errors.Select(e => e.Description));
                return Result<TenantAccess>.Failure(message);
            }

            var workspaceResult = await AddOwnerWorkspaceAsync(user, request.RestaurantName, ct);
            if (!workspaceResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return workspaceResult;
            }

            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return workspaceResult;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            _logger.LogError(ex, "Tenant registration failed for {Email}", email);
            return Result<TenantAccess>.Failure("Registration failed. Please try again.");
        }
    }


    public async Task<Result<ApplicationUser>> CreateGoogleAccountAsync(
        string fullName,
        string email,
        string provider,
        string providerKey,
        CancellationToken ct = default)
    {
        email = email.Trim();
        if (!string.Equals(provider, "Google", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(providerKey)
            || string.IsNullOrWhiteSpace(email))
        {
            return Result<ApplicationUser>.Failure("Google account information is incomplete.");
        }

        if (await _users.FindByEmailAsync(email) is not null)
        {
            return Result<ApplicationUser>.Failure("An account already exists for this email. Sign in with that account first.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FullName = string.IsNullOrWhiteSpace(fullName) ? email : fullName.Trim(),
                EmailConfirmed = true
            };

            var createResult = await _users.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return Result<ApplicationUser>.Failure(
                    string.Join(" ", createResult.Errors.Select(e => e.Description)));
            }

            var loginResult = await _users.AddLoginAsync(
                user, new UserLoginInfo(provider, providerKey, provider));
            if (!loginResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return Result<ApplicationUser>.Failure("Google could not be linked to this new account.");
            }

            await transaction.CommitAsync(ct);
            return Result<ApplicationUser>.Success(user);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            _logger.LogError(ex, "Google account creation failed for {Email}", email);
            return Result<ApplicationUser>.Failure("Google registration failed. Please try again.");
        }
    }


    public async Task<Result<TenantAccess>> CompleteGoogleOwnerRegistrationAsync(
        Guid userId,
        string restaurantName,
        CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.EmailConfirmed)
        {
            return Result<TenantAccess>.Failure("This Google account cannot complete restaurant registration.");
        }

        var logins = await _users.GetLoginsAsync(user);
        if (!logins.Any(login => login.LoginProvider == "Google"))
        {
            return Result<TenantAccess>.Failure("Continue with Google to complete restaurant registration.");
        }

        if (await _db.Memberships.AnyAsync(m => m.UserId == userId, ct))
        {
            return Result<TenantAccess>.Failure("This account already has restaurant access.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await AddOwnerWorkspaceAsync(user, restaurantName, ct);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return result;
            }

            await _db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(ct);
            _logger.LogError(ex, "Google owner onboarding failed for user {UserId}", userId);
            return Result<TenantAccess>.Failure("Restaurant registration failed. Please try again.");
        }
    }

    public async Task<bool> CanCompleteGoogleOwnerRegistrationAsync(Guid userId)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.EmailConfirmed)
        {
            return false;
        }

        var logins = await _users.GetLoginsAsync(user);
        return logins.Any(login => login.LoginProvider == "Google")
            && !await _db.Memberships.AnyAsync(m => m.UserId == userId);
    }

    private async Task<Result<TenantAccess>> AddOwnerWorkspaceAsync(
        ApplicationUser user,
        string restaurantName,
        CancellationToken ct)
    {
        var plan = await _db.Plans
            .Where(p => p.IsActive)
            .OrderBy(p => p.Price)
            .FirstOrDefaultAsync(ct);

        if (plan is null)
        {
            return Result<TenantAccess>.Failure("No subscription plan is available. Contact the platform administrator.");
        }

        restaurantName = (restaurantName ?? string.Empty).Trim();
        var takenSlugs = await _db.Tenants.Select(t => t.Slug).ToListAsync(ct);
        takenSlugs.AddRange(await _db.RestaurantWebsites.Select(w => w.Slug).ToListAsync(ct));
        var baseSlug = SlugHelper.Create(restaurantName);
        var slug = SlugHelper.EnsureUnique(baseSlug, takenSlugs.Contains);

        var tenant = new Tenant { Name = restaurantName, Slug = slug };
        var restaurant = new Restaurant { Tenant = tenant, Name = restaurantName };
        var branch = new Branch { Restaurant = restaurant, Name = "Main Branch" };
        var website = new RestaurantWebsite { Restaurant = restaurant, Slug = slug, IsPublished = false };
        var settings = new RestaurantSetting { Restaurant = restaurant };
        var membership = new Membership
        {
            UserId = user.Id,
            Tenant = tenant,
            Role = MembershipRole.Owner
        };

        var today = DateTime.UtcNow.Date;
        var subscription = new Subscription
        {
            Tenant = tenant,
            PlanId = plan.PlanId,
            StartDate = today,
            EndDate = today.AddDays(TrialDays),
            Status = SubscriptionStatus.Active,
            PriceAtPurchase = plan.Price
        };

        _db.Tenants.Add(tenant);
        _db.Restaurants.Add(restaurant);
        _db.Branches.Add(branch);
        _db.RestaurantWebsites.Add(website);
        _db.RestaurantSettings.Add(settings);
        _db.Memberships.Add(membership);
        _db.Subscriptions.Add(subscription);
        _db.ActivityLogs.Add(new ActivityLog
        {
            Tenant = tenant,
            UserId = user.Id,
            Action = "TenantRegistered",
            EntityType = nameof(Tenant),
            Description = $"{restaurantName} registered on Resturanto",
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return Result<TenantAccess>.Success(
            new TenantAccess(tenant.TenantId, tenant.Name, MembershipRole.Owner, slug));
    }

    public async Task<List<MembershipOption>> GetMembershipsAsync(Guid userId, CancellationToken ct = default)
    {
        return await _db.Memberships
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.IsActive && m.Tenant.IsActive)
            .OrderBy(m => m.Tenant.Name)
            .Select(m => new MembershipOption(m.MembershipId, m.TenantId, m.Tenant.Name, m.Role))
            .ToListAsync(ct);
    }

    public async Task<MembershipOption?> FindMembershipAsync(Guid userId, int tenantId, CancellationToken ct = default)
    {
        return await _db.Memberships
            .AsNoTracking()
            .Where(m => m.UserId == userId && m.TenantId == tenantId && m.IsActive && m.Tenant.IsActive)
            .Select(m => new MembershipOption(m.MembershipId, m.TenantId, m.Tenant.Name, m.Role))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Subscription?> GetActiveSubscriptionAsync(int tenantId, CancellationToken ct = default)
    {
        return await _db.Subscriptions
            .AsNoTracking()
            .Include(s => s.Plan)
            .Where(s => s.TenantId == tenantId && s.Status == SubscriptionStatus.Active)
            .FirstOrDefaultAsync(ct);
    }
}
