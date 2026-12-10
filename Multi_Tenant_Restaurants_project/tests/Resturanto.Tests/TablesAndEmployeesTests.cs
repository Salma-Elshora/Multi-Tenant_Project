using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Security;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

/// <summary>
/// Tables and team members: plan limits, branch scoping, history protection,
/// and the rule that a membership change takes effect on the next request.
/// </summary>
[Collection(AppCollection.Name)]
public class TablesAndEmployeesTests
{
    private readonly ResturantoFactory _factory;

    public TablesAndEmployeesTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private static async Task<(Tenant Tenant, Branch Branch, Membership Owner)> CreateTenantAsync(
        AppDbContext db,
        int? maxUsers = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var tenant = new Tenant { Name = $"Tenant {suffix}", Slug = $"tenant-{suffix}" };
        var restaurant = new Restaurant { Tenant = tenant, Name = $"Restaurant {suffix}" };
        var branch = new Branch { Restaurant = restaurant, Name = "Main" };

        var owner = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"owner-{suffix}@test.local",
            Email = $"owner-{suffix}@test.local",
            FullName = "Owner Person",
            EmailConfirmed = true
        };

        var membership = new Membership { User = owner, Tenant = tenant, Role = MembershipRole.Owner };

        db.AddRange(tenant, restaurant, branch, owner, membership);

        if (maxUsers.HasValue)
        {
            var plan = new Plan
            {
                Name = $"Plan {suffix}",
                Description = "Test plan",
                Price = 100m,
                BillingPeriod = BillingPeriod.Monthly,
                MaxBranches = 3,
                MaxUsers = maxUsers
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
        return (tenant, branch, membership);
    }

    [Fact]
    public async Task Table_numbers_are_unique_inside_a_branch_but_repeat_across_branches()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _) = await CreateTenantAsync(db);

        var second = new Branch { RestaurantId = branch.RestaurantId, Name = "Second" };
        db.Branches.Add(second);
        await db.SaveChangesAsync();

        var service = new TableService(db, new ActivityLogger(db));

        var first = await service.CreateAsync(tenant.TenantId, null, branch.BranchId, "1", 4);
        var duplicate = await service.CreateAsync(tenant.TenantId, null, branch.BranchId, " 1 ", 2);
        var otherBranch = await service.CreateAsync(tenant.TenantId, null, second.BranchId, "1", 2);

        Assert.True(first.Succeeded, first.Error);
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already has table 1", duplicate.Error);
        Assert.True(otherBranch.Succeeded, otherBranch.Error);
    }

    [Fact]
    public async Task A_table_from_another_tenant_cannot_be_edited_or_deleted()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantA, branchA, _) = await CreateTenantAsync(db);
        var (tenantB, _, _) = await CreateTenantAsync(db);

        var service = new TableService(db, new ActivityLogger(db));
        var created = await service.CreateAsync(tenantA.TenantId, null, branchA.BranchId, "7", 2);

        Assert.Null(await service.GetAsync(tenantB.TenantId, created.Value, null));

        var update = await service.UpdateAsync(tenantB.TenantId, created.Value, null, "99", 2);
        Assert.False(update.Succeeded);

        var delete = await service.DeleteAsync(tenantB.TenantId, created.Value, null);
        Assert.False(delete.Succeeded);
    }

    [Fact]
    public async Task Table_with_an_open_order_cannot_go_out_of_service()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _) = await CreateTenantAsync(db);

        var service = new TableService(db, new ActivityLogger(db));
        var table = await service.CreateAsync(tenant.TenantId, null, branch.BranchId, "3", 4);

        db.Orders.Add(new Order
        {
            TenantId = tenant.TenantId,
            BranchId = branch.BranchId,
            TableId = table.Value,
            OrderNumber = 1,
            OrderType = OrderType.DineIn,
            Status = OrderStatus.Preparing,
            SubTotal = 80m,
            TotalAmount = 80m,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var close = await service.SetActiveAsync(tenant.TenantId, table.Value, null, false);
        Assert.False(close.Succeeded);
        Assert.Contains("open order", close.Error);

        var rows = await service.ListAsync(tenant.TenantId, null);
        Assert.True(rows.Single().IsOccupied);
    }

    [Fact]
    public async Task Table_with_history_cannot_be_deleted()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenant, branch, _) = await CreateTenantAsync(db);

        var service = new TableService(db, new ActivityLogger(db));
        var table = await service.CreateAsync(tenant.TenantId, null, branch.BranchId, "5", 4);

        db.Orders.Add(new Order
        {
            TenantId = tenant.TenantId,
            BranchId = branch.BranchId,
            TableId = table.Value,
            OrderNumber = 2,
            OrderType = OrderType.DineIn,
            Status = OrderStatus.Completed,
            SubTotal = 50m,
            TotalAmount = 50m,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var delete = await service.DeleteAsync(tenant.TenantId, table.Value, null);
        Assert.False(delete.Succeeded);
        Assert.Contains("past orders", delete.Error);
    }

    [Fact]
    public async Task Employee_creation_rejects_owner_role_and_missing_branch_for_cashier()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (tenant, branch, _) = await CreateTenantAsync(db);

        var service = new EmployeeService(db, users, new ActivityLogger(db));
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"cashier-{suffix}@test.local";

        var asOwner = await service.CreateAsync(
            tenant.TenantId, null, "Second Owner", $"owner2-{suffix}@test.local", null,
            "Password123", MembershipRole.Owner, [branch.BranchId]);

        Assert.False(asOwner.Succeeded);
        Assert.Contains("only one owner", asOwner.Error);

        var noBranch = await service.CreateAsync(
            tenant.TenantId, null, "Cashier Person", email, null,
            "Password123", MembershipRole.Cashier, []);

        Assert.False(noBranch.Succeeded);
        Assert.Contains("at least one branch", noBranch.Error);

        var created = await service.CreateAsync(
            tenant.TenantId, null, "Cashier Person", email, null,
            "Password123", MembershipRole.Cashier, [branch.BranchId]);

        Assert.True(created.Succeeded, created.Error);

        var user = await db.Users.SingleAsync(u => u.Email == email);
        Assert.True(await users.CheckPasswordAsync(user, "Password123"));
    }

    [Fact]
    public async Task Employee_cannot_be_assigned_a_branch_of_another_tenant()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (tenantA, _, _) = await CreateTenantAsync(db);
        var (_, branchB, _) = await CreateTenantAsync(db);

        var service = new EmployeeService(db, users, new ActivityLogger(db));
        var email = $"waiter-{Guid.NewGuid().ToString("N")[..8]}@test.local";

        var result = await service.CreateAsync(
            tenantA.TenantId, null, "Waiter Person", email, null,
            "Password123", MembershipRole.Waiter, [branchB.BranchId]);

        Assert.False(result.Succeeded);
        Assert.Contains("does not belong to your restaurant", result.Error);
        Assert.False(await db.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task Plan_seat_limit_blocks_a_new_membership()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (tenant, branch, _) = await CreateTenantAsync(db, maxUsers: 1);

        var service = new EmployeeService(db, users, new ActivityLogger(db));

        var result = await service.CreateAsync(
            tenant.TenantId, null, "Extra Person", $"extra-{Guid.NewGuid().ToString("N")[..8]}@test.local", null,
            "Password123", MembershipRole.Waiter, [branch.BranchId]);

        Assert.False(result.Succeeded);
        Assert.Contains("1 user", result.Error);
    }

    [Fact]
    public async Task Owner_cannot_be_demoted_or_removed_and_nobody_can_remove_themselves()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (tenant, branch, owner) = await CreateTenantAsync(db);

        var service = new EmployeeService(db, users, new ActivityLogger(db));

        var demote = await service.UpdateAsync(
            tenant.TenantId, owner.MembershipId, owner.UserId,
            "Owner Person", null, MembershipRole.Manager, true, [branch.BranchId]);

        Assert.False(demote.Succeeded);
        Assert.Contains("owner's role cannot be changed", demote.Error);

        var removeOwner = await service.RemoveAsync(tenant.TenantId, owner.MembershipId, Guid.NewGuid());
        Assert.False(removeOwner.Succeeded);

        var removeSelf = await service.RemoveAsync(tenant.TenantId, owner.MembershipId, owner.UserId);
        Assert.False(removeSelf.Succeeded);
    }

    [Fact]
    public async Task Disabling_a_membership_takes_effect_without_deleting_the_user()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var (tenant, branch, _) = await CreateTenantAsync(db);

        var service = new EmployeeService(db, users, new ActivityLogger(db));
        var email = $"kitchen-{Guid.NewGuid().ToString("N")[..8]}@test.local";

        var created = await service.CreateAsync(
            tenant.TenantId, null, "Kitchen Person", email, null,
            "Password123", MembershipRole.Kitchen, [branch.BranchId]);

        var disable = await service.SetActiveAsync(tenant.TenantId, created.Value, null, false);
        Assert.True(disable.Succeeded, disable.Error);

        var membership = await db.Memberships.SingleAsync(m => m.MembershipId == created.Value);
        Assert.False(membership.IsActive);
        Assert.True(await db.Users.AnyAsync(u => u.Email == email));

        var loader = scope.ServiceProvider.GetRequiredService<TenantContextLoader>();
        var currentUser = new CurrentUser();
        var principal = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                [
                    new System.Security.Claims.Claim(
                        System.Security.Claims.ClaimTypes.NameIdentifier, membership.UserId.ToString()),
                    new System.Security.Claims.Claim(ClaimNames.TenantId, tenant.TenantId.ToString())
                ],
                "Test"));

        await loader.LoadAsync(currentUser, principal);

        Assert.False(currentUser.HasTenant);
    }
}
