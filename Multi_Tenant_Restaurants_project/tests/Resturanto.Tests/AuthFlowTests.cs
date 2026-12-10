using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Services;

namespace Resturanto.Tests;

/// <summary>End-to-end checks over real HTTP: cookies, antiforgery, redirects and policies.</summary>
[Collection(AppCollection.Name)]
public class AuthFlowTests
{
    private readonly ResturantoFactory _factory;

    public AuthFlowTests(ResturantoFactory factory)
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
    public async Task Platform_admin_signs_in_and_stays_in_the_platform_console()
    {
        var client = CreateClient();
        await SignInAsync(client, "admin@resturanto.app", "Admin@12345");

        var console = await client.GetAsync("/Platform");
        Assert.Equal(HttpStatusCode.OK, console.StatusCode);

        // A signed-in admin who opens the login page must not see "access denied".
        var login = await client.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Contains("/Platform", login.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Owner_signs_in_to_the_app_and_is_kept_out_of_the_platform_console()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"flow-{suffix}@resturanto.test";

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
            var result = await accounts.RegisterOwnerAsync(new RegisterOwnerRequest(
                "Flow Owner", email, "Owner@12345", $"Flow Bistro {suffix}"));
            Assert.True(result.Succeeded, result.Error);
        }

        var client = CreateClient();
        await SignInAsync(client, email, "Owner@12345");

        var dashboard = await client.GetAsync("/App/Dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains("Flow Bistro", await dashboard.Content.ReadAsStringAsync());

        var platform = await client.GetAsync("/Platform");
        Assert.Equal(HttpStatusCode.Redirect, platform.StatusCode);
        Assert.Contains("/Account/AccessDenied", platform.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Login_rejects_wrong_password_without_revealing_the_account_state()
    {
        var client = CreateClient();
        var page = await client.GetStringAsync("/Account/Login");

        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@resturanto.app",
            ["Password"] = "definitely-wrong",
            ["__RequestVerificationToken"] = ExtractToken(page)
        }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Invalid email or password", html);
        Assert.DoesNotContain("no such user", html, StringComparison.OrdinalIgnoreCase);
    }
}
