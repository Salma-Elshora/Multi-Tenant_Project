using Resturanto.Business.Services;
using Resturanto.Data.Entities;

namespace Resturanto.Web.ViewModels;

public class OrderListViewModel
{
    public List<OrderListRow> Orders { get; set; } = new();
    public List<PosBranchOption> Branches { get; set; } = new();

    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public OrderStatus? Status { get; set; }
    public int? BranchId { get; set; }
    public string? Search { get; set; }

    public decimal CompletedRevenue => Orders
        .Where(o => o.Status == OrderStatus.Completed)
        .Sum(o => o.TotalAmount);

    public int CompletedCount => Orders.Count(o => o.Status == OrderStatus.Completed);
    public int OpenCount => Orders.Count(o => o.Status is not (OrderStatus.Completed or OrderStatus.Cancelled));
    public bool HasFilters => Status.HasValue || BranchId.HasValue || !string.IsNullOrWhiteSpace(Search);
}

public class OrderDetailsViewModel
{
    public OrderDetailRow Order { get; set; } = default!;
    public bool CanTakePayment { get; set; }
}