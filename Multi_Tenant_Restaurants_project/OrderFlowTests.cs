using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

/// <summary>
/// The sales engine. These tests are the safety net for money:
/// the browser never supplies a price, a table must belong to the branch,
/// and an order cannot skip the kitchen or be paid twice.
/// </summary>
[Collection(AppCollection.Name)]
public class OrderFlowTests
{
    private readonly ResturantoFactory _factory;

    public OrderFlowTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private static async Task<(Tenant Tenant, Branch Branch, Category Category, MenuItem Item, RestaurantTable Table, ApplicationUser User)>
        CreateShopAsync(AppDbContext db, decimal price = 100m, bool available = true, decimal? branchPrice = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var tenant = new Tenant { Name = $"Shop {suffix}", Slug = $"shop-{suffix}" };
        var restaurant = new Restaurant { Tenant = tenant, Name = $"Shop {suffix}" };
        var branch = new Branch { Restaurant = restaurant, Name = "Main" };
        var category = new Category
        {
            Tenant = tenant,
            Restaurant = restaurant,
            Name = "Mains",
            DisplayOrder = 1
        };
        var item = new MenuItem
        {
            Category = category,
            Name = "Koshari",
            Price = price,
            IsAvailable = available,
            DisplayOrder = 1
        };
        var table = new RestaurantTable { Branch = branch, TableNumber = "1", Capacity = 4 };
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"cashier-{suffix}@test.local",
            Email = $"cashier-{suffix}@test.local",
            FullName = "Cashier Person",
            EmailConfirmed = true
        };

        db.AddRange(tenant, restaurant, branch, category, item, table, user);
        await db.SaveChangesAsync();

        if (branchPrice.HasValue)
        {
            db.BranchMenuItems.Add(new BranchMenuItem
            {
                BranchId = branch.BranchId,
                MenuItemId = item.MenuItemId,
                PriceOverride = branchPrice.Value
            });
            await db.SaveChangesAsync();
        }

        return (tenant, branch, category, item, table, user);
    }

    private static CheckoutRequest Request(int branchId, int itemId, int quantity = 2, string type = "Takeaway")
    {
        return new CheckoutRequest
        {
            BranchId = branchId,
            OrderType = type,
            Lines = [new CheckoutLineRequest { MenuItemId = itemId, Quantity = quantity }]
        };
    }

    [Fact]
    public async Task Checkout_uses_the_database_price_and_branch_override()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db, price: 100m, branchPrice: 125.50m);

        var service = new OrderService(db, new ActivityLogger(db));

        var result = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 3));

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(376.50m, result.Value!.Total);

        var stored = await db.Orders.Include(o => o.Items).SingleAsync(o => o.OrderId == result.Value!.OrderId);
        Assert.Equal(376.50m, stored.SubTotal);
        Assert.Equal(125.50m, stored.Items.Single().UnitPrice);
        Assert.Equal(3, stored.Items.Single().Quantity);
    }

    [Fact]
    public async Task Sold_out_items_cannot_be_sold()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db, available: false);

        var service = new OrderService(db, new ActivityLogger(db));
        var result = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId));

        Assert.False(result.Succeeded);
        Assert.Contains("sold out", result.Error);
    }

    [Fact]
    public async Task An_item_from_another_tenant_is_rejected()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, branchA, _, _, _, userA) = await CreateShopAsync(db);
        var (_, _, _, itemB, _, _) = await CreateShopAsync(db);

        var service = new OrderService(db, new ActivityLogger(db));
        var result = await service.CheckoutAsync(
            tenantA.TenantId, userA.Id, null, Request(branchA.BranchId, itemB.MenuItemId));

        Assert.False(result.Succeeded);
        Assert.Contains("no longer on the menu", result.Error);
    }

    [Fact]
    public async Task Dine_in_needs_a_table_from_the_same_branch_that_is_free()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, table, user) = await CreateShopAsync(db);

        var otherBranch = new Branch { RestaurantId = branch.RestaurantId, Name = "Other" };
        var otherTable = new RestaurantTable { Branch = otherBranch, TableNumber = "9", Capacity = 2 };
        db.AddRange(otherBranch, otherTable);
        await db.SaveChangesAsync();

        var service = new OrderService(db, new ActivityLogger(db));

        var noTable = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 1, "DineIn"));
        Assert.False(noTable.Succeeded);
        Assert.Contains("Choose a table", noTable.Error);

        var foreignTable = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, new CheckoutRequest
            {
                BranchId = branch.BranchId,
                OrderType = "DineIn",
                TableId = otherTable.TableId,
                Lines = [new CheckoutLineRequest { MenuItemId = item.MenuItemId, Quantity = 1 }]
            });
        Assert.False(foreignTable.Succeeded);
        Assert.Contains("active table", foreignTable.Error);

        var first = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, new CheckoutRequest
            {
                BranchId = branch.BranchId,
                OrderType = "DineIn",
                TableId = table.TableId,
                Lines = [new CheckoutLineRequest { MenuItemId = item.MenuItemId, Quantity = 1 }]
            });
        Assert.True(first.Succeeded, first.Error);

        var second = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, new CheckoutRequest
            {
                BranchId = branch.BranchId,
                OrderType = "DineIn",
                TableId = table.TableId,
                Lines = [new CheckoutLineRequest { MenuItemId = item.MenuItemId, Quantity = 1 }]
            });
        Assert.False(second.Succeeded);
        Assert.Contains("already has an open order", second.Error);
    }

    [Fact]
    public async Task Delivery_needs_an_address()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db);

        var service = new OrderService(db, new ActivityLogger(db));
        var result = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 1, "Delivery"));

        Assert.False(result.Succeeded);
        Assert.Contains("address", result.Error);
    }

    [Fact]
    public async Task Order_numbers_are_sequential_per_branch()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db);

        var otherBranch = new Branch { RestaurantId = branch.RestaurantId, Name = "Second" };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var service = new OrderService(db, new ActivityLogger(db));

        var one = await service.CheckoutAsync(tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 1));
        var two = await service.CheckoutAsync(tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 1));
        var other = await service.CheckoutAsync(tenant.TenantId, user.Id, null, Request(otherBranch.BranchId, item.MenuItemId, 1));

        Assert.Equal(1, one.Value!.OrderNumber);
        Assert.Equal(2, two.Value!.OrderNumber);
        Assert.Equal(1, other.Value!.OrderNumber);
    }

    [Fact]
    public async Task A_discount_cannot_exceed_the_subtotal()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db, price: 50m);

        var service = new OrderService(db, new ActivityLogger(db));
        var request = Request(branch.BranchId, item.MenuItemId, 1);
        request.DiscountAmount = 80m;

        var result = await service.CheckoutAsync(tenant.TenantId, user.Id, null, request);

        Assert.False(result.Succeeded);
        Assert.Contains("discount cannot be larger", result.Error);
    }

    [Fact]
    public async Task Charging_at_the_terminal_closes_the_order_and_records_a_payment()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db, price: 40m);

        var service = new OrderService(db, new ActivityLogger(db));
        var request = Request(branch.BranchId, item.MenuItemId, 2);
        request.PaymentMethod = "Card";

        var result = await service.CheckoutAsync(tenant.TenantId, user.Id, null, request);

        Assert.True(result.Succeeded, result.Error);
        Assert.True(result.Value!.Paid);

        var order = await db.Orders.Include(o => o.Payments).SingleAsync(o => o.OrderId == result.Value!.OrderId);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(PaymentMethod.Card, order.Payments.Single().PaymentMethod);
        Assert.Equal(80m, order.Payments.Single().Amount);
    }

    [Fact]
    public async Task Sending_to_the_kitchen_shows_the_ticket_and_status_moves_forward_only()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db);

        var service = new OrderService(db, new ActivityLogger(db));
        var result = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 2));

        Assert.True(result.Succeeded, result.Error);

        var board = await service.GetKitchenBoardAsync(tenant.TenantId, null);
        var ticket = board.Single();
        Assert.Equal(OrderStatus.Confirmed, ticket.Status);
        Assert.Equal(2, ticket.Items.Single().Quantity);

        var jump = await service.ChangeStatusAsync(
            tenant.TenantId, result.Value!.OrderId, user.Id, OrderStatus.Completed, null);
        Assert.False(jump.Succeeded);

        Assert.True((await service.ChangeStatusAsync(
            tenant.TenantId, result.Value!.OrderId, user.Id, OrderStatus.Preparing, null)).Succeeded);
        Assert.True((await service.ChangeStatusAsync(
            tenant.TenantId, result.Value!.OrderId, user.Id, OrderStatus.Ready, null)).Succeeded);
        Assert.True((await service.ChangeStatusAsync(
            tenant.TenantId, result.Value!.OrderId, user.Id, OrderStatus.Served, null)).Succeeded);

        Assert.Empty(await service.GetKitchenBoardAsync(tenant.TenantId, null));
    }

    [Fact]
    public async Task Paying_an_open_order_closes_it_and_blocks_a_second_payment()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db, price: 60m);

        var service = new OrderService(db, new ActivityLogger(db));
        var created = await service.CheckoutAsync(
            tenant.TenantId, user.Id, null, Request(branch.BranchId, item.MenuItemId, 1));

        var paid = await service.TakePaymentAsync(
            tenant.TenantId, created.Value!.OrderId, user.Id, PaymentMethod.Cash, null);

        Assert.True(paid.Succeeded, paid.Error);
        Assert.Equal(60m, paid.Value);

        var again = await service.TakePaymentAsync(
            tenant.TenantId, created.Value!.OrderId, user.Id, PaymentMethod.Cash, null);
        Assert.False(again.Succeeded);
        Assert.Contains("already closed", again.Error);

        var cancel = await service.CancelAsync(tenant.TenantId, created.Value!.OrderId, user.Id, null);
        Assert.False(cancel.Succeeded);
    }

    [Fact]
    public async Task Orders_are_never_visible_to_another_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, branchA, _, itemA, _, userA) = await CreateShopAsync(db);
        var (tenantB, _, _, _, _, _) = await CreateShopAsync(db);

        var service = new OrderService(db, new ActivityLogger(db));
        var created = await service.CheckoutAsync(
            tenantA.TenantId, userA.Id, null, Request(branchA.BranchId, itemA.MenuItemId, 1));

        Assert.Null(await service.GetOrderAsync(tenantB.TenantId, created.Value!.OrderId, null));
        Assert.Empty(await service.GetOrdersAsync(tenantB.TenantId, null));
        Assert.Empty(await service.GetKitchenBoardAsync(tenantB.TenantId, null));

        var pay = await service.TakePaymentAsync(
            tenantB.TenantId, created.Value!.OrderId, userA.Id, PaymentMethod.Cash, null);
        Assert.False(pay.Succeeded);
    }

    [Fact]
    public async Task A_cashier_cannot_sell_through_another_branch()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _, item, _, user) = await CreateShopAsync(db);

        var otherBranch = new Branch { RestaurantId = branch.RestaurantId, Name = "Second" };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var service = new OrderService(db, new ActivityLogger(db));

        var result = await service.CheckoutAsync(
            tenant.TenantId, user.Id, [branch.BranchId], Request(otherBranch.BranchId, item.MenuItemId, 1));

        Assert.False(result.Succeeded);
        Assert.Contains("not assigned", result.Error);
    }
}
