using System.ComponentModel.DataAnnotations;

namespace Resturanto.Web.ViewModels;

// Reports/Index page
public class ReportsIndexViewModel
{
    public ReportFilterViewModel Filter { get; set; } = new();

    public SalesSummaryViewModel Summary { get; set; } = new();
    public List<DailySalesViewModel> DailySales { get; set; } = new();
    public List<TopItemViewModel> TopItems { get; set; } = new();
    public List<BranchSalesViewModel> BranchSales { get; set; } = new();
}

public class ReportFilterViewModel
{
    [DataType(DataType.Date)]
    [Display(Name = "From")]
    public DateTime From { get; set; } = DateTime.Today.AddDays(-30);

    [DataType(DataType.Date)]
    [Display(Name = "To")]
    public DateTime To { get; set; } = DateTime.Today;

    [Display(Name = "Branch")]
    public int? BranchId { get; set; }

    public List<BranchOptionViewModel> BranchOptions { get; set; } = new();
}

public class BranchOptionViewModel
{
    public int BranchId { get; set; }
    public string Name { get; set; } = null!;
}

public class SalesSummaryViewModel
{
    public decimal TotalRevenue { get; set; }
    public int TotalOrders { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int TotalItemsSold { get; set; }
}

public class DailySalesViewModel
{
    public DateTime Date { get; set; }
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
}

public class TopItemViewModel
{
    public int MenuItemId { get; set; }
    public string ItemName { get; set; } = null!;
    public string CategoryName { get; set; } = null!;
    public int QuantitySold { get; set; }
    public decimal Revenue { get; set; }
}

public class BranchSalesViewModel
{
    public int BranchId { get; set; }
    public