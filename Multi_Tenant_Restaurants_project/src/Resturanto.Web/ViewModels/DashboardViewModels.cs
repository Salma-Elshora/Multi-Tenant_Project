using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class AppDashboardViewModel
{
    public string FullName { get; set; } = string.Empty;
    public string RestaurantName { get; set; } = string.Empty;
    public string RoleLabel { get; set; } = string.Empty;
    public string? PlanName { get; set; }
    public int? DaysLeft { get; set; }
    public string? WebsiteSlug { get; set; }
    public bool IsWebsitePublished { get; set; }
    public TenantDashboard Summary { get; set; } = default!;
    public FinanceReportDto? Finance { get; set; }
}

public class PlatformDashboardViewModel
{
    public PlatformOverview Overview { get; set; } = default!;
}