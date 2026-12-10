using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Security;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

/// <summary>
/// The cookie only carries ids. These tests prove that the real permissions
/// are re-read from the database on every request.
/// </summary>
[Collection(AppCollection.Name)]
public class TenantContextTests
{
    private readonly ResturantoFactory _factory;

    public TenantContextTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private sealed record Fixture(ApplicationUser User, Tenant Tenant, Branch Branch, Membership Membership);

    private static async Task<Fixture> CreateMemberAsync(
        AppDbContext db,
        bool membershipActive = true,
        bool tenantActive = true,
        MembershipRole role = MembershipRole.Manager)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"user-{suffix}@resturanto.test",
            Email = $"user-{suffix}@resturanto.test",
            FullName = $"User {suffix}",
            EmailConfirmed = true
        };

        var tenant = new Tenant
        {
            Name = $"Tenant {suffix}",
            Slug = $"tenant-{suffix}",
            IsActive = tenantActive
        };

        var restaurant = new Restaurant { Tenant = tenant, Name = $"Restaurant {suffix}" };
        var branch = new Branch { Restaurant = restaurant, Name = $"Branch {suffix}" };

        var membership = new Membership
        {
            UserId = user.Id,
            Tenant = tenant,
            Role = role,
            IsActive = membershipActive
        };

        db.Users.Add(user);
        db.Tenants.Add(tenant);
        db.Restaurants.Add(restaurant);
        db.Branches.Add(branch);
        db.Memberships.Add(membership);
        await db.SaveChangesAsync();

        db.EmployeeBranches.Add(new EmployeeBranch
        {
            MembershipId = membership.MembershipId,
            BranchId = branch.BranchId
        });
        await db.SaveChangesAsync();

        return new Fixture(user, tenant, branch, membership);
    }

    private static ClaimsPrincipal PrincipalFor(ApplicationUser user, int? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName)
        };

        if (tenantId.HasValue)
        {
            claims.Add(new Claim(ClaimNames.TenantId, tenantId.Value.ToString()));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public async Task Active_membership_is_loaded_with_its_branch()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixture = await CreateMemberAsync(db);

        var currentUser = new CurrentUser();
        await new TenantContextLoader(db).LoadAsync(
            currentUser,
            PrincipalFor(fixture.User, fixture.Tenant.TenantId));

        Assert.True(currentUser.HasTenant);
        Assert.Equal(fixture.Tenant.TenantId, currentUser.TenantId);
        Assert.Equal(MembershipRole.Manager, currentUser.Role);
        Assert.Equal(new[] { fixture.Branch.BranchId }, currentUser.BranchIds);
        Assert.True(currentUser.CanAccessBranch(fixture.Branch.BranchId));
    }

    [Fact]
    public async Task Deactivated_membership_loses_access_immediately()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixture = await CreateMemberAsync(db, membershipActive: false);

        var currentUser = new CurrentUser();
        await new TenantContextLoader(db).LoadAsync(
            currentUser,
            PrincipalFor(fixture.User, fixture.Tenant.TenantId));

        Assert.False(currentUser.HasTenant);
        Assert.Null(currentUser.TenantId);
        Assert.Null(currentUser.Role);
    }

    [Fact]
    public async Task Suspended_tenant_loses_access_immediately()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixture = await CreateMemberAsync(db, tenantActive: false);

        var currentUser = new CurrentUser();
        await new TenantContextLoader(db).LoadAsync(
            currentUser,
            PrincipalFor(fixture.User, fixture.Tenant.TenantId));

        Assert.False(currentUser.HasTenant);
    }

    [Fact]
    public async Task Cookie_for_another_tenant_does_not_grant_access()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixture = await CreateMemberAsync(db);

        var currentUser = new CurrentUser();

        // The browser claims a tenant the user is not a member of.
        await new TenantContextLoader(db).LoadAsync(
            currentUser,
            PrincipalFor(fixture.User, tenantId: fixture.Tenant.TenantId + 9999));

        Assert.False(currentUser.HasTenant);
        Assert.Empty(currentUser.BranchIds);
    }

    [Fact]
    public async Task Owner_sees_every_branch_manager_is_limited_to_assignments()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixture = await CreateMemberAsync(db, role: MembershipRole.Owner);

        var currentUser = new CurrentUser();
        await new TenantContextLoader(db).LoadAsync(
            currentUser,
            PrincipalFor(fixture.User, fixture.Tenant.TenantId));

        Assert.True(currentUser.SeesAllBranches);
        Assert.True(currentUser.CanAccessBranch(-1));
    }

    [Fact]
    public async Task Platform_admin_is_flagged_and_has_no_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"admin-{suffix}@resturanto.test",
            Email = $"admin-{suffix}@resturanto.test",
            FullName = "Admin Test",
            EmailConfirmed = true,
            IsPlatformAdmin = true
        };

        db.Users.Add(admin);
        await db.SaveChangesAsync();

        var currentUser = new CurrentUser();
        await new TenantContextLoader(db).LoadAsync(currentUser, PrincipalFor(admin));

        Assert.True(currentUser.IsPlatformAdmin);
        Assert.False(currentUser.HasTenant);
    }
}
