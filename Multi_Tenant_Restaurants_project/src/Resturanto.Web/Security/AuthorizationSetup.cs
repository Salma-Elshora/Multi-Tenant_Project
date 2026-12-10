using Resturanto.Business.Security;

namespace Resturanto.Web.Security;

public static class AuthorizationPolicies
{
    public const string PlatformAdmin = "PlatformAdmin";

    public const string Staff = "Staff";


    public const string TenantAdmin = "TenantAdmin";

    public const string PosOperator = "PosOperator";


    public const string KitchenTeam = "KitchenTeam";


    public const string FinanceTeam = "FinanceTeam";
}

public static class AuthorizationSetup
{
    public static IServiceCollection AddResturantoAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicies.PlatformAdmin, policy =>
                policy.RequireAuthenticatedUser()
                      .RequireClaim(ClaimNames.PlatformAdmin, "true"));

            options.AddPolicy(AuthorizationPolicies.Staff, policy =>
                policy.RequireAuthenticatedUser()
                      .RequireClaim(ClaimNames.TenantId));

            options.AddPolicy(AuthorizationPolicies.TenantAdmin, policy =>
                policy.RequireClaim(ClaimNames.Role, "Owner", "Manager"));

            options.AddPolicy(AuthorizationPolicies.PosOperator, policy =>
                policy.RequireClaim(ClaimNames.Role, "Owner", "Manager", "Cashier", "Waiter"));

            options.AddPolicy(AuthorizationPolicies.KitchenTeam, policy =>
                policy.RequireClaim(ClaimNames.Role, "Owner", "Manager", "Kitchen"));

            options.AddPolicy(AuthorizationPolicies.FinanceTeam, policy =>
                policy.RequireClaim(ClaimNames.Role, "Owner", "Manager", "Accountant"));
        });

        return services;
    }
}
