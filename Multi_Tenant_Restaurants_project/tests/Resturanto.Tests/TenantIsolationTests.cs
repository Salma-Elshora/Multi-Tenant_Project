using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

[Collection(AppCollection.Name)]
public class TenantIsolationTests
{
    private readonly ResturantoFactory _factory;

    public TenantIsolationTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private async Task<(Tenant Alpha, Tenant Beta)> CreateTwoTenantsAsync(AppDbContext db)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var alpha = new Tenant { Name = $"Alpha {suffix}", Slug = $"alpha-{suffix}" };
        var beta = new Tenant { Name = $"Beta {suffix}", Slug = $"beta-{suffix}" };

        var alphaRestaurant = new Restaurant { Tenant = alpha, Name = $"Alpha Bistro {suffix}" };
        var betaRestaurant = new Restaurant { Tenant = beta, Name = $"Beta Bistro {suffix}" };

        var alphaBranch = new Branch { Restaurant = alphaRestaurant, Name = "Alpha Main" };
        var betaBranch = new Branch { Restaurant = betaRestaurant, Name = "Beta Main" };

        db.AddRange(alpha, beta, alphaRestaurant, betaRestaurant, alphaBranch, betaBranch);
        await db.SaveChangesAsync();

        db.Orders.AddRange(
            new Order
            {
                TenantId = alpha.TenantId,
                BranchId = alphaBranch.BranchId,
                OrderNumber = 1,
                OrderType = OrderType.Takeaway,
                Status = OrderStatus.Completed,
                SubTotal = 100m,
                TotalAmount = 100m,
                CreatedAt = DateTime.UtcNow
            },
            new Order
            {
                TenantId = beta.TenantId,
                BranchId = betaBranch.BranchId,
                OrderNumber = 1,
                OrderType = OrderType.Takeaway,
                Status = OrderStatus.Completed,
                SubTotal = 500m,
                TotalAmount = 500m,
                CreatedAt = DateTime.UtcNow
            });

        await db.SaveChangesAsync();
        return (alpha, beta);
    }

    [Fact]
    public async Task Dashboard_only_counts_rows_of_the_requested_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (alpha, _) = await CreateTwoTenantsAsync(db);

        var service = new DashboardService(db);
        var result = await service.GetTenantDashboardAsync(alpha.TenantId, null);

        Assert.Equal(1, result.BranchCount);
        Assert.Equal(1, result.TodayOrderCount);
        Assert.Single(result.RecentOrders);
        Assert.Equal("Alpha Main", result.RecentOrders[0].BranchName);
    }

    [Fact]
    public async Task Employee_restricted_to_no_branches_sees_no_branch_data()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (alpha, _) = await CreateTwoTenantsAsync(db);

        var service = new DashboardService(db);
        var result = await service.GetTenantDashboardAsync(alpha.TenantId, Array.Empty<int>());

        Assert.Equal(0, result.BranchCount);
        Assert.Empty(result.RecentOrders);
    }

    [Fact]
    public async Task Registration_creates_tenant_restaurant_branch_website_and_owner_membership()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var result = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
            "Test Owner",
            $"owner-{suffix}@resturanto.test",
            "Owner@12345",
            $"Test Bistro {suffix}"));

        Assert.True(result.Succeeded, result.Error);
        var tenantId = result.Value!.TenantId;

        var tenant = await db.Tenants
            .Include(t => t.Restaurants)
            .Include(t => t.Memberships)
                .ThenInclude(m => m.User)
            .Include(t => t.Subscriptions)
            .SingleAsync(t => t.TenantId == tenantId);

        Assert.Single(tenant.Restaurants);
        Assert.Single(tenant.Subscriptions);
        Assert.Equal(SubscriptionStatus.Active, tenant.Subscriptions.First().Status);

        var membership = Assert.Single(tenant.Memberships);
        Assert.Equal(MembershipRole.Owner, membership.Role);
        Assert.Equal($"owner-{suffix}@resturanto.test", membership.User.Email);

        var restaurantId = tenant.Restaurants.First().RestaurantId;
        Assert.True(await db.Branches.AnyAsync(b => b.RestaurantId == restaurantId));
        Assert.True(await db.RestaurantWebsites.AnyAsync(w => w.RestaurantId == restaurantId));
        Assert.True(await db.RestaurantSettings.AnyAsync(s => s.RestaurantId == restaurantId));
    }

    [Fact]
    public async Task Duplicate_email_registration_is_rejected()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"duplicate-{suffix}@resturanto.test";

        var first = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
            "First Owner", email, "Owner@12345", $"First Bistro {suffix}"));
        var second = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
            "Second Owner", email, "Owner@12345", $"Second Bistro {suffix}"));

        Assert.True(first.Succeeded, first.Error);
        Assert.False(second.Succeeded);
        Assert.Contains("already registered", second.Error);
    }
}
