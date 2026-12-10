using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Tests;

/// <summary>
/// Integration and business-rule checks for the Platform Admin Console:
/// authorization, tenant suspension, plan CRUD, subscription assignment, and activity audit.
/// </summary>
[Collection(AppCollection.Name)]
public class PlatformConsoleTests
{
    private readonly ResturantoFactory _factory;

    public PlatformConsoleTests(ResturantoFactory factory)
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

    [Fact]
    public async Task Non_platform_users_are_kept_out_of_all_platform_pages()
    {
        var anonymous = CreateClient();
        foreach (var path in new[] { "/Platform/Tenants", "/Platform/Plans", "/Platform/Subscriptions", "/Platform/Activity" })
        {
            var res = await anonymous.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Contains("/Account/Login", res.Headers.Location!.ToString());
        }

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"owner-block-{suffix}@resturanto.test";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
            var reg = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
                "Blocked Owner", email, "Owner@12345", $"Blocked Bistro {suffix}"));
            Assert.True(reg.Succeeded, reg.Error);
        }

        var ownerClient = CreateClient();
        await SignInAsync(ownerClient, email, "Owner@12345");

        foreach (var path in new[] { "/Platform/Tenants", "/Platform/Plans", "/Platform/Subscriptions", "/Platform/Activity" })
        {
            var res = await ownerClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Contains("/Account/AccessDenied", res.Headers.Location!.ToString());
        }
    }

    [Fact]
    public async Task Platform_admin_can_open_all_management_pages()
    {
        var client = CreateClient();
        await SignInAsync(client, "admin@resturanto.app", "Admin@12345");

        foreach (var path in new[]
        {
            "/Platform",
            "/Platform/Tenants",
            "/Platform/Plans",
            "/Platform/Plans/Create",
            "/Platform/Subscriptions",
            "/Platform/Activity"
        })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Suspending_and_reactivating_a_tenant_takes_effect_immediately_over_http()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"suspend-{suffix}@resturanto.test";
        int tenantId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
            var reg = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
                "Suspend Owner", email, "Owner@12345", $"Suspend Bistro {suffix}"));
            Assert.True(reg.Succeeded, reg.Error);
            tenantId = reg.Value!.TenantId;
        }

        var ownerClient = CreateClient();
        await SignInAsync(ownerClient, email, "Owner@12345");
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync("/App/Dashboard")).StatusCode);

        var adminClient = CreateClient();
        await SignInAsync(adminClient, "admin@resturanto.app", "Admin@12345");
        var tenantsHtml = await adminClient.GetStringAsync("/Platform/Tenants");

        var suspendResponse = await adminClient.PostAsync("/Platform/Tenants/Toggle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["id"] = tenantId.ToString(),
            ["active"] = "false",
            ["__RequestVerificationToken"] = ExtractToken(tenantsHtml)
        }));
        Assert.Equal(HttpStatusCode.Redirect, suspendResponse.StatusCode);

        var blocked = await ownerClient.GetAsync("/App/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, blocked.StatusCode);
        Assert.Contains("/Account/AccessDenied", blocked.Headers.Location!.ToString());

        var tenantsHtmlAfter = await adminClient.GetStringAsync("/Platform/Tenants");
        var reactivateResponse = await adminClient.PostAsync("/Platform/Tenants/Toggle", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["id"] = tenantId.ToString(),
            ["active"] = "true",
            ["__RequestVerificationToken"] = ExtractToken(tenantsHtmlAfter)
        }));
        Assert.Equal(HttpStatusCode.Redirect, reactivateResponse.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync("/App/Dashboard")).StatusCode);
    }

    [Fact]
    public async Task Plan_creation_and_editing_enforce_uniqueness_and_validation()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"Custom {suffix}";

        var created = await platform.CreatePlanAsync(
            null, name, "Test tier", 299.999m, BillingPeriod.Monthly, 4, 15, 10);
        Assert.True(created.Succeeded, created.Error);

        var duplicate = await platform.CreatePlanAsync(
            null, $"  {name.ToLowerInvariant()}  ", null, 100m, BillingPeriod.Monthly, 1, 1, 1);
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already exists", duplicate.Error);

        var invalidLimits = await platform.CreatePlanAsync(
            null, $"Bad {suffix}", null, 100m, BillingPeriod.Monthly, 0, 5, 1);
        Assert.False(invalidLimits.Succeeded);

        var updated = await platform.UpdatePlanAsync(
            created.Value, null, $"{name} Updated", "Updated desc", 349.50m, BillingPeriod.Yearly, 8, 30, 11);
        Assert.True(updated.Succeeded, updated.Error);

        var plan = await platform.GetPlanAsync(created.Value);
        Assert.NotNull(plan);
        Assert.Equal($"{name} Updated", plan.Name);
        Assert.Equal(349.50m, plan.Price);
        Assert.Equal(BillingPeriod.Yearly, plan.BillingPeriod);
        Assert.Equal(8, plan.MaxBranches);
    }

    [Fact]
    public async Task Assigning_a_new_subscription_closes_the_previous_active_one_and_updates_limits()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        var platform = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var branches = scope.ServiceProvider.GetRequiredService<BranchService>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var reg = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
            "Upgrade Owner", $"upgrade-{suffix}@resturanto.test", "Owner@12345", $"Upgrade Bistro {suffix}"));
        Assert.True(reg.Succeeded, reg.Error);
        var tenantId = reg.Value!.TenantId;

        var customPlan = await platform.CreatePlanAsync(
            null, $"Scale {suffix}", null, 799m, BillingPeriod.Monthly, 5, 40, 20);
        Assert.True(customPlan.Succeeded, customPlan.Error);

        var assign = await platform.AssignSubscriptionAsync(null, tenantId, customPlan.Value, durationDays: 60);
        Assert.True(assign.Succeeded, assign.Error);

        var activeSubs = await db.Subscriptions
            .Where(s => s.TenantId == tenantId && s.Status == SubscriptionStatus.Active)
            .ToListAsync();

        var active = Assert.Single(activeSubs);
        Assert.Equal(customPlan.Value, active.PlanId);
        Assert.Equal(799m, active.PriceAtPurchase);
        Assert.Equal(60, (active.EndDate - active.StartDate).Days);

        var limits = await branches.GetPlanLimitsAsync(tenantId);
        Assert.Equal($"Scale {suffix}", limits.PlanName);
        Assert.Equal(5, limits.MaxBranches);
        Assert.True(limits.CanAdd);

        var logs = await platform.GetActivityLogsAsync(tenantId, "SubscriptionAssigned");
        Assert.Single(logs);
    }
}
