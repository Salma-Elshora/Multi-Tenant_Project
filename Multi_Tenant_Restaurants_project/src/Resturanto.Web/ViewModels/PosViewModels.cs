using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class PosViewModel
{
    public List<PosBranchOption> Branches { get; set; } = new();
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public bool HasBranches => Branches.Count > 0;
}