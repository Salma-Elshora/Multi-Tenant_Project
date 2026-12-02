using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;
using Resturanto.Data.Seed;

namespace Resturanto.Tests;

/// <summary>
/// Isolation, authorization, and business-rule checks for:
/// customer directory & order history, read-only accountant finance reports, and idempotent demo seeding.
/// </summary>
[Collection(AppCollection.Name)]
public class CustomersAndReportsTests
{
    private readonly ResturantoFactory _factory;

    public CustomersAndReportsTests(ResturantoFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost")
    });

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!match.Success)
        {
            match = Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        }

        Assert.True(match.Success, "The antiforgery token was not found on the page.");
        return match.Groups[1].Value;
    }

    private static async Task SignInAsync(HttpClient client, string email, string password)
    {
        var page = await client.GetStringAsync("/Account/Login");
        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = ExtractToken(page)
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<(Tenant Tenant, Branch Branch1, Branch Branch2, ApplicationUser Owner)>
        CreateMultiBranchTenantAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var tenant = new Tenant { Name = $"Shop {suffix}", Slug = $"shop-{suffix}" };
        var restaurant = new Restaurant { Tenant = tenant, Name = $"Shop {suffix}" };
        var branch1 = new Branch { Restaurant = restaurant, Name = "Zamalek" };
        var branch2 = new Branch { Restaurant = restaurant, Name = "Maadi" };
        var owner = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"owner-{suffix}@test.local",
            Email = $"owner-{suffix}@test.local",
            FullName = "Owner",
            EmailConfirmed = true
        };

        db.AddRange(tenant, restaurant, branch1, branch2, owner);
        await db.SaveChangesAsync();

        return (tenant, branch1, branch2, owner);
    }

    [Fact]
    public async Task Customers_enforce_tenant_isolation_unique_phone_and_branch_scoped_order_history()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();

        var (tenantA, branchA1, branchA2, userA) = await CreateMultiBranchTenantAsync(scope.ServiceProvider);
        var (tenantB, _, _, _) = await CreateMultiBranchTenantAsync(scope.ServiceProvider);

        var created = await customers.CreateAsync(tenantA.TenantId, userA.Id, "Ali Omar", "0105550001", "ali@test.local");
        Assert.True(created.Succeeded, created.Error);

        // Duplicate phone inside same tenant is blocked, but allowed in another tenant.
        var dupSame = await customers.CreateAsync(tenantA.TenantId, userA.Id, "Other", "0105550001", null);
        Assert.False(dupSame.Succeeded);

        var samePhoneOtherTenant = await customers.CreateAsync(tenantB.TenantId, null, "Ali B", "0105550001", null);
        Assert.True(samePhoneOtherTenant.Succeeded, samePhoneOtherTenant.Error);

        // Cross-tenant read/update is blocked.
        Assert.Null(await customers.GetDetailsAsync(tenantB.TenantId, created.Value, null));
        var crossUpdate = await customers.UpdateAsync(tenantB.TenantId, created.Value, null, "Hijacked", null, null);
        Assert.False(crossUpdate.Succeeded);

        // Add one order in branchA1 and one in branchA2 for the same customer.
        db.Orders.AddRange(
            new Order
            {
                TenantId = tenantA.TenantId,
                BranchId = branchA1.BranchId,
                CustomerId = created.Value,
                OrderNumber = 1,
                OrderType = OrderType.Takeaway,
                Status = OrderStatus.Completed,
                SubTotal = 120m,
                TotalAmount = 120m,
                CreatedByUserId = userA.Id,
                CreatedAt = DateTime.UtcNow
            },
            new Order
            {
                TenantId = tenantA.TenantId,
                BranchId = branchA2.BranchId,
                CustomerId = created.Value,
                OrderNumber = 1,
                OrderType = OrderType.Takeaway,
                Status = OrderStatus.Completed,
                SubTotal = 300m,
                TotalAmount = 300m,
                CreatedByUserId = userA.Id,
                CreatedAt = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        // Owner sees both orders (420 EGP); branchA1-restricted staff sees only branchA1's order (120 EGP).
        var fullDetail = await customers.GetDetailsAsync(tenantA.TenantId, created.Value, null);
        Assert.NotNull(fullDetail);
        Assert.Equal(2, fullDetail.OrderCount);
        Assert.Equal(420m, fullDetail.TotalSpent);

        var branch1Detail = await customers.GetDetailsAsync(tenantA.TenantId, created.Value, [branchA1.BranchId]);
        Assert.NotNull(branch1Detail);
        Assert.Equal(1, branch1Detail.OrderCount);
        Assert.Equal(120m, branch1Detail.TotalSpent);
        Assert.Single(branch1Detail.Orders);
    }

    [Fact]
    public async Task Finance_reports_filter_correctly_and_isolate_tenants()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reports = scope.ServiceProvider.GetRequiredService<ReportService>();

        var (tenantA, branchA1, branchA2, userA) = await CreateMultiBranchTenantAsync(scope.ServiceProvider);
        var (tenantB, branchB1, _, userB) = await CreateMultiBranchTenantAsync(scope.ServiceProvider);

        var now = DateTime.UtcNow;
        var orderA1 = new Order
        {
            TenantId = tenantA.TenantId,
            BranchId = branchA1.BranchId,
            OrderNumber = 1,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 200m,
            DiscountAmount = 20m,
            TotalAmount = 180m,
            CreatedByUserId = userA.Id,
            CreatedAt = now,
            Payments = [new Payment { Amount = 180m, PaymentMethod = PaymentMethod.Cash, PaymentStatus = PaymentStatus.Completed, PaidAt = now, CreatedByUserId = userA.Id, CreatedAt = now }]
        };
        var orderA2 = new Order
        {
            TenantId = tenantA.TenantId,
            BranchId = branchA2.BranchId,
            OrderNumber = 1,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 300m,
            TotalAmount = 300m,
            CreatedByUserId = userA.Id,
            CreatedAt = now,
            Payments = [new Payment { Amount = 300m, PaymentMethod = PaymentMethod.Card, PaymentStatus = PaymentStatus.Completed, PaidAt = now, CreatedByUserId = userA.Id, CreatedAt = now }]
        };
        var orderB = new Order
        {
            TenantId = tenantB.TenantId,
            BranchId = branchB1.BranchId,
            OrderNumber = 1,
            OrderType = OrderType.Takeaway,
            Status = OrderStatus.Completed,
            SubTotal = 999m,
            TotalAmount = 999m,
            CreatedByUserId = userB.Id,
            CreatedAt = now,
            Payments = [new Payment { Amount = 999m, PaymentMethod = PaymentMethod.Card, PaymentStatus = PaymentStatus.Completed, PaidAt = now, CreatedByUserId = userB.Id, CreatedAt = now }]
        };

        db.Orders.AddRange(orderA1, orderA2, orderB);
        await db.SaveChangesAsync();

        var from = now.Date;
        var to = from.AddDays(1);

        var allA = await reports.GetFinanceReportAsync(tenantA.TenantId, null, from, to);
        Assert.Equal(480m, allA.TotalRevenue);
        Assert.Equal(2, allA.PaymentCount);
        Assert.Equal(20m, allA.TotalDiscounts);
        Assert.Equal(2, allA.ByBranch.Count);

        var cardOnlyA = await reports.GetFinanceReportAsync(tenantA.TenantId, null, from, to, paymentMethod: PaymentMethod.Card);
        Assert.Equal(300m, cardOnlyA.TotalRevenue);
        Assert.Single(cardOnlyA.Payments);

        var branch1OnlyA = await reports.GetFinanceReportAsync(tenantA.TenantId, null, from, to, branchId: branchA1.BranchId);
        Assert.Equal(180m, branch1OnlyA.TotalRevenue);
        Assert.Single(branch1OnlyA.Payments);
    }

    [Fact]
    public async Task Accountant_can_read_reports_and_is_denied_customers_while_cashier_is_denied_reports()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var ownerEmail = $"rep-owner-{suffix}@resturanto.test";
        var accountantEmail = $"rep-acc-{suffix}@resturanto.test";
        var cashierEmail = $"rep-cash-{suffix}@resturanto.test";

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
            var employees = scope.ServiceProvider.GetRequiredService<EmployeeService>();

            var reg = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
                "Report Owner", ownerEmail, "Owner@12345", $"Report Bistro {suffix}"));
            Assert.True(reg.Succeeded, reg.Error);
            var tenantId = reg.Value!.TenantId;

            var branchId = await db.Branches
                .Where(b => b.Restaurant.TenantId == tenantId)
                .Select(b => b.BranchId)
                .SingleAsync();

            var acc = await employees.CreateAsync(
                tenantId, null, "Accountant", accountantEmail, null, "Pass@12345", MembershipRole.Accountant, []);
            Assert.True(acc.Succeeded, acc.Error);

            var cash = await employees.CreateAsync(
                tenantId, null, "Cashier", cashierEmail, null, "Pass@12345", MembershipRole.Cashier, [branchId]);
            Assert.True(cash.Succeeded, cash.Error);
        }

        var accountantClient = CreateClient();
        await SignInAsync(accountantClient, accountantEmail, "Pass@12345");
        Assert.Equal(HttpStatusCode.OK, (await accountantClient.GetAsync("/App/Reports")).StatusCode);
        var accCustomers = await accountantClient.GetAsync("/App/Customers");
        Assert.Equal(HttpStatusCode.Redirect, accCustomers.StatusCode);
        Assert.Contains("/Account/AccessDenied", accCustomers.Headers.Location!.ToString());

        var cashierClient = CreateClient();
        await SignInAsync(cashierClient, cashierEmail, "Pass@12345");
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync("/App/Customers")).StatusCode);
        var cashReports = await cashierClient.GetAsync("/App/Reports");
        Assert.Equal(HttpStatusCode.Redirect, cashReports.StatusCode);
        Assert.Contains("/Account/AccessDenied", cashReports.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Demo_seed_is_idempotent_and_creates_sample_restaurant_data()
    {
        await SeedData.SeedDemoAsync(_factory.Services);
        await SeedData.SeedDemoAsync(_factory.Services);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var demoTenant = await db.Tenants
            .Include(t => t.Restaurants)
                .ThenInclude(r => r.Branches)
            .Include(t => t.Orders)
            .SingleAsync(t => t.Slug == SeedData.DemoTenantSlug);

        Assert.Equal("Demo Bistro", demoTenant.Name);
        Assert.Equal(2, demoTenant.Restaurants.Single().Branches.Count);
        Assert.Equal(3, demoTenant.Orders.Count);
    }
}
