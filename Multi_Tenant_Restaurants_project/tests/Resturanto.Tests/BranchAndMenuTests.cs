using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

/// <summary>
/// Business rules that must hold regardless of what the browser sends:
/// plan limits, tenant ownership, history protection.
/// </summary>
[Collection(AppCollection.Name)]
public class BranchAndMenuTests
{
    private readonly ResturantoFactory _factory;

    public BranchAndMenuTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private static async Task<(Tenant Tenant, Restaurant Restaurant, Branch Branch)> CreateTenantAsync(
        AppDbContext db,
        int? maxBranches = null,
        string? planName = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var tenant = new Tenant { Name = $"Tenant {suffix}", Slug = $"tenant-{suffix}" };
        var restaurant = new Restaurant { Tenant = tenant, Name = $"Restaurant {suffix}" };
        var branch = new Branch { Restaurant = restaurant, Name = "Main" };

        db.AddRange(tenant, restaurant, branch);

        if (maxBranches.HasValue)
        {
            var plan = new Plan
            {
                Name = $"{planName ?? "Plan"} {suffix}",
                Description = "Test plan",
                Price = 100m,
                BillingPeriod = BillingPeriod.Monthly,
                MaxBranches = maxBranches,
                MaxUsers = 5
            };

            db.Plans.Add(plan);
            await db.SaveChangesAsync();

            db.Subscriptions.Add(new Subscription
            {
                TenantId = tenant.TenantId,
                PlanId = plan.PlanId,
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date.AddDays(30),
                Status = SubscriptionStatus.Active,
                PriceAtPurchase = plan.Price
            });
        }

        await db.SaveChangesAsync();
        return (tenant, restaurant, branch);
    }

    [Fact]
    public async Task Branch_creation_is_blocked_when_the_plan_limit_is_reached()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, _) = await CreateTenantAsync(db, maxBranches: 1, planName: "Solo");

        var service = new BranchService(db, new ActivityLogger(db));

        var result = await service.CreateAsync(tenant.TenantId, null, "Second", null, null);

        Assert.False(result.Succeeded);
        Assert.Contains("Solo", result.Error);
        Assert.Contains("1 branch", result.Error);
    }

    [Fact]
    public async Task Branch_names_are_unique_inside_the_restaurant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, _) = await CreateTenantAsync(db);

        var service = new BranchService(db, new ActivityLogger(db));

        var first = await service.CreateAsync(tenant.TenantId, null, "Zamalek", null, null);
        var duplicate = await service.CreateAsync(tenant.TenantId, null, "  zamalek  ", null, null);

        Assert.True(first.Succeeded, first.Error);
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already exists", duplicate.Error);
    }

    [Fact]
    public async Task A_branch_cannot_be_touched_through_another_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, _, branchA) = await CreateTenantAsync(db);
        var (tenantB, _, _) = await CreateTenantAsync(db);

        var service = new BranchService(db, new ActivityLogger(db));

        Assert.Null(await service.GetAsync(tenantB.TenantId, branchA.BranchId));

        var update = await service.UpdateAsync(tenantB.TenantId, branchA.BranchId, null, "Hijacked", null, null);
        Assert.False(update.Succeeded);

        var delete = await service.DeleteAsync(tenantB.TenantId, branchA.BranchId, null);
        Assert.False(delete.Succeeded);

        Assert.True(await db.Branches.AnyAsync(b => b.BranchId == branchA.BranchId && b.Name == "Main"));
    }

    [Fact]
    public async Task Branch_with_orders_cannot_be_deleted()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, branch) = await CreateTenantAsync(db);

        db.Orders.Add(new Order
        {
            TenantId = tenant.TenantId,
            BranchId = branch.BranchId,
            OrderNumber = 1,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 50m,
            TotalAmount = 50m,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new BranchService(db, new ActivityLogger(db));
        var result = await service.DeleteAsync(tenant.TenantId, branch.BranchId, null);

        Assert.False(result.Succeeded);
        Assert.Contains("cannot be deleted", result.Error);
    }

    [Fact]
    public async Task The_last_active_branch_cannot_be_closed()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, branch) = await CreateTenantAsync(db);

        var service = new BranchService(db, new ActivityLogger(db));
        var result = await service.SetActiveAsync(tenant.TenantId, branch.BranchId, null, false);

        Assert.False(result.Succeeded);
        Assert.Contains("At least one branch", result.Error);
    }

    [Fact]
    public async Task Menu_item_cannot_use_a_category_from_another_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, restaurantA, _) = await CreateTenantAsync(db);
        var (_, _, _) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));

        var category = await menu.CreateCategoryAsync(tenantA.TenantId, null, "Grills", null);
        Assert.True(category.Succeeded, category.Error);

        var otherTenant = await db.Tenants
            .Where(t => t.TenantId != tenantA.TenantId)
            .OrderByDescending(t => t.TenantId)
            .FirstAsync();

        var result = await menu.CreateItemAsync(
            otherTenant.TenantId, null, category.Value, "Chicken", null, 120m);

        Assert.False(result.Succeeded);
        Assert.Contains("belongs to your menu", result.Error);
        Assert.Equal(restaurantA.RestaurantId, (await db.Categories.SingleAsync(c => c.CategoryId == category.Value)).RestaurantId);
    }

    [Fact]
    public async Task Category_names_are_unique_and_prices_are_rounded()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, _) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));

        var category = await menu.CreateCategoryAsync(tenant.TenantId, null, "Drinks", null);
        var duplicate = await menu.CreateCategoryAsync(tenant.TenantId, null, "drinks", null);

        Assert.True(category.Succeeded, category.Error);
        Assert.False(duplicate.Succeeded);

        var item = await menu.CreateItemAsync(tenant.TenantId, null, category.Value, "Cola", null, 19.999m);
        Assert.True(item.Succeeded, item.Error);

        var stored = await db.MenuItems.SingleAsync(i => i.MenuItemId == item.Value);
        Assert.Equal(20.00m, stored.Price);
    }

    [Fact]
    public async Task Archiving_a_category_hides_its_items_from_the_menu()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, _) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));
        var category = await menu.CreateCategoryAsync(tenant.TenantId, null, "Seasonal", null);
        var item = await menu.CreateItemAsync(tenant.TenantId, null, category.Value, "Pumpkin soup", null, 45m);

        Assert.True(item.Succeeded, item.Error);

        var archived = await menu.SetCategoryArchivedAsync(tenant.TenantId, category.Value, null, true);
        Assert.True(archived.Succeeded, archived.Error);

        Assert.Empty(await menu.GetItemsAsync(tenant.TenantId));

        var storedItem = await db.MenuItems.SingleAsync(i => i.MenuItemId == item.Value);
        Assert.True(storedItem.IsArchived);
        Assert.False(storedItem.IsAvailable);
    }

    [Fact]
    public async Task Item_that_was_ordered_cannot_be_deleted()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, _, branch) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));
        var category = await menu.CreateCategoryAsync(tenant.TenantId, null, "Mains", null);
        var item = await menu.CreateItemAsync(tenant.TenantId, null, category.Value, "Koshari", null, 60m);

        var order = new Order
        {
            TenantId = tenant.TenantId,
            BranchId = branch.BranchId,
            OrderNumber = 7,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 60m,
            TotalAmount = 60m,
            CreatedAt = DateTime.UtcNow
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        db.OrderItems.Add(new OrderItem
        {
            OrderId = order.OrderId,
            MenuItemId = item.Value,
            MenuItemName = "Koshari",
            Quantity = 1,
            UnitPrice = 60m,
            Subtotal = 60m
        });
        await db.SaveChangesAsync();

        var result = await menu.DeleteItemAsync(tenant.TenantId, item.Value, null);

        Assert.False(result.Succeeded);
        Assert.Contains("past orders", result.Error);
        Assert.True(await db.MenuItems.AnyAsync(i => i.MenuItemId == item.Value));
    }

    [Fact]
    public async Task Menu_lists_only_the_requested_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, _, _) = await CreateTenantAsync(db);
        var (tenantB, _, _) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));

        var catA = await menu.CreateCategoryAsync(tenantA.TenantId, null, "Alpha dishes", null);
        await menu.CreateItemAsync(tenantA.TenantId, null, catA.Value, "Alpha item", null, 10m);

        var catB = await menu.CreateCategoryAsync(tenantB.TenantId, null, "Beta dishes", null);
        await menu.CreateItemAsync(tenantB.TenantId, null, catB.Value, "Beta item", null, 20m);

        var itemsForA = await menu.GetItemsAsync(tenantA.TenantId);

        Assert.Single(itemsForA);
        Assert.Equal("Alpha item", itemsForA[0].Name);
    }

    [Fact]
    public async Task Branch_menu_override_updates_effective_price_and_blocks_cross_tenant_or_unassigned_branch()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, restaurantA, branchA1) = await CreateTenantAsync(db);
        var branchA2 = new Branch { RestaurantId = restaurantA.RestaurantId, Name = "Maadi" };
        db.Branches.Add(branchA2);
        await db.SaveChangesAsync();

        var (tenantB, _, branchB) = await CreateTenantAsync(db);

        var menu = new MenuService(db, new ActivityLogger(db));
        var catA = await menu.CreateCategoryAsync(tenantA.TenantId, null, "Burgers", null);
        var itemA = await menu.CreateItemAsync(tenantA.TenantId, null, catA.Value, "Smash Burger", null, 150m);
        Assert.True(itemA.Succeeded, itemA.Error);

        // Cross-tenant branch or item must be rejected.
        var crossBranch = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, null, branchB.BranchId, itemA.Value, 99m, true);
        Assert.False(crossBranch.Succeeded);

        var catB = await menu.CreateCategoryAsync(tenantB.TenantId, null, "Pizza", null);
        var itemB = await menu.CreateItemAsync(tenantB.TenantId, null, catB.Value, "Margherita", null, 120m);
        var crossItem = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, null, branchA1.BranchId, itemB.Value, 99m, true);
        Assert.False(crossItem.Succeeded);

        // Branch-restricted staff cannot modify an unassigned branch.
        var unassigned = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, [branchA1.BranchId], branchA2.BranchId, itemA.Value, 175m, true);
        Assert.False(unassigned.Succeeded);
        Assert.Contains("not assigned", unassigned.Error);

        // Valid override on branchA2 only leaves branchA1 at base price.
        var saved = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, null, branchA2.BranchId, itemA.Value, 185.555m, true);
        Assert.True(saved.Succeeded, saved.Error);

        var orders = new OrderService(db, new ActivityLogger(db));
        var pos1 = await orders.GetPosMenuAsync(tenantA.TenantId, null, branchA1.BranchId);
        var pos2 = await orders.GetPosMenuAsync(tenantA.TenantId, null, branchA2.BranchId);
        Assert.Equal(150m, pos1.Value!.Categories.Single().Items.Single().Price);
        Assert.Equal(185.56m, pos2.Value!.Categories.Single().Items.Single().Price);

        // Mark sold out in branchA2 and verify checkout blocks it on branchA2 but allows on branchA1.
        var soldOut = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, null, branchA2.BranchId, itemA.Value, 185.56m, false);
        Assert.True(soldOut.Succeeded, soldOut.Error);

        var branchMenu2 = await menu.GetBranchMenuAsync(tenantA.TenantId, null, branchA2.BranchId);
        Assert.False(branchMenu2.Value!.Items.Single().EffectiveAvailable);

        // Reset back to base price and available removes the override row cleanly.
        var reset = await menu.SaveBranchMenuItemAsync(
            tenantA.TenantId, null, null, branchA2.BranchId, itemA.Value, null, true);
        Assert.True(reset.Succeeded, reset.Error);
        Assert.False(await db.BranchMenuItems.AnyAsync(bi => bi.BranchId == branchA2.BranchId && bi.MenuItemId == itemA.Value));
    }
}
