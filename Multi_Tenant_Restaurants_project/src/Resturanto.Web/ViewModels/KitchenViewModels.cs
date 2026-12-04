using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class KitchenBoardViewModel
{
    public List<PosBranchOption> Branches { get; set; } = new();
    public int? BranchId { get; set; }
    public bool HasBranches => Branches.Count > 0;
}
