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
/// End-to-end and business-rule checks for the public restaurant website (/r/{slug}),
/// website branding settings, and anonymous web ordering.
/// </summary>
[Collection(AppCollection.Name)]
public class WebsiteAndPublicOrderTests
{
    private readonly ResturantoFactory _factory;

    public WebsiteAndPublicOrderTests(ResturantoFactory factory)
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

    private static async Task<(int TenantId, int BranchId, int MenuItemId, string Slug)> CreateRestaurantWithItemAsync(
        IServiceProvider services,
        decimal price = 85m)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var accounts = services.GetRequiredService<AccountService>();
        var reg = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
            "Web Owner", $"web-{suffix}@resturanto.test", "Owner@12345", $"Web Bistro {suffix}"));
        Assert.True(reg.Succeeded, reg.Error);

        var tenantId = reg.Value!.TenantId;
        var slug = reg.Value.WebsiteSlug;

        var db = services.GetRequiredService<AppDbContext>();
        var branchId = await db.Branches
            .Where(b => b.Restaurant.TenantId == tenantId)
            .Select(b => b.BranchId)
            .SingleAsync();

        var menu = services.GetRequiredService<MenuService>();
        var cat = await menu.CreateCategoryAsync(tenantId, null, "Mains", null);
        Assert.True(cat.Succeeded, cat.Error);

        var item = await menu.CreateItemAsync(tenantId, null, cat.Value, "Grilled Kofta", "With tahini", price);
        Assert.True(item.Succeeded, item.Error);

        return (tenantId, branchId, item.Value, slug);
    }

    [Fact]
    public async Task Unpublished_site_returns_404_and_publishing_shows_menu_with_branding()
    {
        int tenantId;
        string slug;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            (tenantId, _, _, slug) = await CreateRestaurantWithItemAsync(scope.ServiceProvider, 95m);
        }

        var client = CreateClient();
        var draftResponse = await client.GetAsync($"/r/{slug}");
        Assert.Equal(HttpStatusCode.NotFound, draftResponse.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var websites = scope.ServiceProvider.GetRequiredService<WebsiteService>();
            var update = await websites.UpdateSettingsAsync(tenantId, null, new UpdateWebsiteSettingsRequest
            {
                RestaurantName = "Nile Grill",
                Description = "Fresh charcoal grill",
                Slug = slug,
                IsPublished = true,
                PrimaryColor = "#1F2937",
                SecondaryColor = "#F9FAFB",
                AboutText = "Open since 2020",
                ContactInfo = "Hotline 19999"
            });
            Assert.True(update.Succeeded, update.Error);
        }

        var liveResponse = await client.GetAsync($"/r/{slug}");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
        var html = await liveResponse.Content.ReadAsStringAsync();
        Assert.Contains("Nile Grill", html);
        Assert.Contains("Grilled Kofta", html);
        Assert.Contains("#1F2937", html);
        Assert.Contains("Open since 2020", html);
    }

    [Fact]
    public async Task Settings_enforce_unique_slug_and_valid_hex_colors()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var websites = scope.ServiceProvider.GetRequiredService<WebsiteService>();

        var (tenantA, _, _, slugA) = await CreateRestaurantWithItemAsync(scope.ServiceProvider);
        var (tenantB, _, _, _) = await CreateRestaurantWithItemAsync(scope.ServiceProvider);

        var stealSlug = await websites.UpdateSettingsAsync(tenantB, null, new UpdateWebsiteSettingsRequest
        {
            RestaurantName = "Tenant B",
            Slug = slugA,
            IsPublished = true,
            PrimaryColor = "#111315",
            SecondaryColor = "#F4F1E8"
        });
        Assert.False(stealSlug.Succeeded);
        Assert.Contains("already used", stealSlug.Error);

        var badColor = await websites.UpdateSettingsAsync(tenantA, null, new UpdateWebsiteSettingsRequest
        {
            RestaurantName = "Tenant A",
            Slug = slugA,
            IsPublished = false,
            PrimaryColor = "not-a-color",
            SecondaryColor = "#F4F1E8"
        });
        Assert.False(badColor.Succeeded);
        Assert.Contains("hex", badColor.Error);
    }

    [Fact]
    public async Task Public_order_over_http_creates_pending_web_order_with_branch_price_and_blocks_cross_tenant()
    {
        int tenantA;
        int branchA;
        int itemA;
        string slugA;
        int branchB;
        int itemB;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            (tenantA, branchA, itemA, slugA) = await CreateRestaurantWithItemAsync(scope.ServiceProvider, 100m);
            (_, branchB, itemB, _) = await CreateRestaurantWithItemAsync(scope.ServiceProvider, 50m);

            var menu = scope.ServiceProvider.GetRequiredService<MenuService>();
            Assert.True((await menu.SaveBranchMenuItemAsync(tenantA, null, null, branchA, itemA, 115m, true)).Succeeded);

            var websites = scope.ServiceProvider.GetRequiredService<WebsiteService>();
            Assert.True((await websites.UpdateSettingsAsync(tenantA, null, new UpdateWebsiteSettingsRequest
            {
                RestaurantName = "Cairo Kitchen",
                Slug = slugA,
                IsPublished = true,
                PrimaryColor = "#111315",
                SecondaryColor = "#F4F1E8"
            })).Succeeded);

            // Cross-tenant branch or item must be rejected.
            var wrongBranch = await websites.PlacePublicOrderAsync(slugA, new PublicOrderRequest
            {
                BranchId = branchB,
                OrderType = "Takeaway",
                CustomerName = "Guest",
                CustomerPhone = "01000000001",
                Lines = [new PublicOrderLineInput { MenuItemId = itemA, Quantity = 1 }]
            });
            Assert.False(wrongBranch.Succeeded);

            var wrongItem = await websites.PlacePublicOrderAsync(slugA, new PublicOrderRequest
            {
                BranchId = branchA,
                OrderType = "Takeaway",
                CustomerName = "Guest",
                CustomerPhone = "01000000001",
                Lines = [new PublicOrderLineInput { MenuItemId = itemB, Quantity = 1 }]
            });
            Assert.False(wrongItem.Succeeded);

            // DineIn is not allowed on the public site.
            var dineIn = await websites.PlacePublicOrderAsync(slugA, new PublicOrderRequest
            {
                BranchId = branchA,
                OrderType = "DineIn",
                CustomerName = "Guest",
                CustomerPhone = "01000000001",
                Lines = [new PublicOrderLineInput { MenuItemId = itemA, Quantity = 1 }]
            });
            Assert.False(dineIn.Succeeded);
        }

        var client = CreateClient();
        var siteHtml = await client.GetStringAsync($"/r/{slugA}");
        Assert.Contains("115.00 EGP", siteHtml);

        var postResponse = await client.PostAsync($"/r/{slugA}/Order", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["BranchId"] = branchA.ToString(),
            ["OrderType"] = "Delivery",
            ["CustomerName"] = "Mona Ali",
            ["CustomerPhone"] = "01012345678",
            ["DeliveryAddress"] = "15 Zamalek St",
            ["Notes"] = "No onions",
            ["Lines[0].MenuItemId"] = itemA.ToString(),
            ["Lines[0].Quantity"] = "2",
            ["__RequestVerificationToken"] = ExtractToken(siteHtml)
        }));

        Assert.Equal(HttpStatusCode.Redirect, postResponse.StatusCode);
        var location = postResponse.Headers.Location!.ToString();
        Assert.Contains($"/r/{slugA}/Confirmation", location);

        var confirmResponse = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);
        var confirmHtml = await confirmResponse.Content.ReadAsStringAsync();
        Assert.Contains("230.00 EGP", confirmHtml);
        Assert.Contains("Mona Ali", confirmHtml);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var savedOrder = await db.Orders
                .Include(o => o.Items)
                .SingleAsync(o => o.TenantId == tenantA);

            Assert.Equal(OrderSource.Web, savedOrder.Source);
            Assert.Equal(OrderStatus.Pending, savedOrder.Status);
            Assert.Null(savedOrder.CreatedByUserId);
            Assert.Equal(230.00m, savedOrder.TotalAmount);
            Assert.Equal(115.00m, savedOrder.Items.Single().UnitPrice);

            // Suspending the tenant hides its public website immediately.
            var platform = scope.ServiceProvider.GetRequiredService<PlatformService>();
            Assert.True((await platform.SetTenantActiveAsync(tenantA, null, false)).Succeeded);
        }

        var suspendedResponse = await client.GetAsync($"/r/{slugA}");
        Assert.Equal(HttpStatusCode.NotFound, suspendedResponse.StatusCode);
    }
}
