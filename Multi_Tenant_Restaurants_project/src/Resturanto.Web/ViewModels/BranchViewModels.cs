using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class BranchListViewModel
{
    public List<BranchRow> Branches { get; set; } = new();
    public BranchPlanLimits Limits { get; set; } = default!;
}

public class BranchFormViewModel
{
    public int? BranchId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Phone { get; set; }

    public bool IsEdit => BranchId.HasValue;
}
