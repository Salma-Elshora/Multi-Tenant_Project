using Microsoft.Extensions.DependencyInjection;
using Resturanto.Business.Security;
using Resturanto.Business.Services;

namespace Resturanto.Business;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the business layer services. Concrete classes only: no interface per service.</summary>
    public static IServiceCollection AddResturantoBusiness(this IServiceCollection services)
    {
        services.AddScoped<CurrentUser>();
        services.AddScoped<TenantContextLoader>();
        services.AddScoped<AccountService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<PlatformService>();
        services.AddScoped<BranchService>();
        services.AddScoped<MenuService>();
        services.AddScoped<TableService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<OrderService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<ReportService>();
        services.AddScoped<WebsiteService>();
        services.AddScoped<ActivityLogger>();

        return services;
    }
}