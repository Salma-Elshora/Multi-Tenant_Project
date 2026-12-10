using System.Security.Claims;
using Resturanto.Business.Security;

namespace Resturanto.Web.Security;

public class TenantContextMiddleware
{
    private readonly RequestDelegate _next;

    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, CurrentUser currentUser, TenantContextLoader loader)
    {
        await loader.LoadAsync(currentUser, context.User, context.RequestAborted);

        if (context.User.Identity?.IsAuthenticated == true)
        {
            context.User = RefreshClaims(context.User, currentUser);
        }

        await _next(context);
    }

    private static ClaimsPrincipal RefreshClaims(ClaimsPrincipal principal, CurrentUser currentUser)
    {
        var identity = principal.Identities.FirstOrDefault();
        if (identity is null)
        {
            return principal;
        }

        // Keep identity claims (name, id, security stamp, ...) and drop the
        // authorization claims that we are about to recompute.
        var claims = principal.Claims
            .Where(c => c.Type is not (ClaimNames.Role or ClaimNames.TenantId or ClaimNames.PlatformAdmin))
            .ToList();

        if (currentUser.IsPlatformAdmin)
        {
            claims.Add(new Claim(ClaimNames.PlatformAdmin, "true"));
        }
        else if (currentUser.HasTenant)
        {
            claims.Add(new Claim(ClaimNames.TenantId, currentUser.TenantId!.Value.ToString()));
            claims.Add(new Claim(ClaimNames.Role, currentUser.Role!.Value.ToString()));
        }
        // If neither is true, the account is suspended or lost its membership:
        // no tenant claims are added, so every tenant policy fails.

        var refreshed = new ClaimsIdentity(
            claims,
            identity.AuthenticationType,
            identity.NameClaimType,
            identity.RoleClaimType);

        return new ClaimsPrincipal(refreshed);
    }
}
