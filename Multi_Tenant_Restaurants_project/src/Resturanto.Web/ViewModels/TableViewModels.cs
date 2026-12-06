using System.ComponentModel.DataAnnotations;
using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class TableListViewModel
{
    public List<TableRow> Tables { get; set; } = new();
    public List<TableBranchOption> Branches { get; set; } = new();
    public int? BranchId { get; set; }
}

public class TableFormViewModel
{
    public int? TableId { get; set; }

    [Required(ErrorMessage = "Choose a branch.")]
    [Range(1, int.MaxValue, ErrorMessage = "Choose a branch.")]
    [Display(Name = "Branch")]
    public int BranchId { get; set; }

    [Required(ErrorMessage = "Table number is required.")]
    [MaxLength(20)]
    [Display(Name = "Table number")]
    public string TableNumber { get; set; } = string.Empty;

    [Range(1, 100, ErrorMessage = "Capacity must be between 1 and 100 seats.")]
    [Display(Name = "Seats")]
    public int Capacity { get; set; } = 2;

    public List<TableBranchOption> Branches { get; set; } = new();
    public bool IsEdit => TableId.HasValue;
}
