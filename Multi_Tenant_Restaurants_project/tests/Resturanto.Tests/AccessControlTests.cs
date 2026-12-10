using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Resturanto.Tests;

[Collection(AppCollection.Name)]
public class AccessControlTests
{
    private readonly HttpClient _client;

    public AccessControlTests(ResturantoFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    [Fact]
    public async Task Anonymous_visitor_is_redirected_from_the_tenant_area()
    {
        var response = await _client.GetAsync("/App/Dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Anonymous_visitor_is_redirected_from_the_platform_console()
    {
        var response = await _client.GetAsync("/Platform");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Login_page_is_public_and_contains_the_form()
    {
        var response = await _client.GetAsync("/Account/Login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Welcome back", html);
        Assert.Contains("__RequestVerificationToken", html);
    }

    [Fact]
    public async Task Root_redirects_to_login_when_not_authenticated()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }
}
