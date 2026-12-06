using Microsoft.EntityFrameworkCore;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record RecentOrderRow(
    int OrderId,
    int OrderNumber,
    string BranchName,
    string? CustomerName,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    DateTime CreatedAt);

public record TenantDashboard(
    int BranchCount,
    int EmployeeCount,
    int TodayOrderCount,
    decimal TodayRevenue,
    int OpenOrderCount,
    int CategoryCount,
    int MenuItemCount,
    IReadOnlyList<RecentOrderRow> RecentOrders);

/// <summary>
/// Dashboard numbers for one tenant. Every query is scoped by tenantId,
/// and optionally restricted to the branches the user may see.
/// </summary>
public class DashboardService
{
    private readonly AppDbContext _db;

    public DashboardService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<TenantDashboard> GetTenantDashboardAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);

        var branches = _db.Branches.Where(b => b.Restaurant.TenantId == tenantId);
        if (allowedBranchIds is not null)
        {
            branches = branches.Where(b => allowedBranchIds.Contains(b.BranchId));
        }

        var orders = _db.Orders.Where(o => o.TenantId == tenantId);
        if (allowedBranchIds is not null)
        {
            orders = orders.Where(o => allowedBranchIds.Contains(o.BranchId));
        }

        var branchCount = await branches.CountAsync(ct);
        var employeeCount = await _db.Memberships.CountAsync(m => m.TenantId == tenantId && m.IsActive, ct);

        var todayOrders = orders.Where(o => o.CreatedAt >= today && o.CreatedAt < tomorrow);
        var todayOrderCount = await todayOrders.CountAsync(ct);

        var todayRevenue = await _db.Payments
            .Where(p => p.Order.TenantId == tenantId
                        && p.PaymentStatus == PaymentStatus.Completed
                        && p.PaidAt >= today && p.PaidAt < tomorrow
                        && (allowedBranchIds == null || allowedBranchIds.Contains(p.Order.BranchId)))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var openOrderCount = await orders.CountAsync(o =>
            o.Status == OrderStatus.Pending ||
            o.Status == OrderStatus.Confirmed ||
            o.Status == OrderStatus.Preparing ||
            o.Status == OrderStatus.Ready ||
            o.Status == OrderStatus.Served, ct);

        var recentOrders = await orders
            .OrderByDescending(o => o.CreatedAt)
            .Take(6)
            .Select(o => new RecentOrderRow(
                o.OrderId,
                o.OrderNumber,
                o.Branch.Name,
                o.Customer != null ? o.Customer.Name : null,
                o.OrderType,
                o.Status,
                o.TotalAmount,
                o.CreatedAt))
            .ToListAsync(ct);

        var categoryCount = await _db.Categories
            .CountAsync(c => c.TenantId == tenantId && !c.IsArchived, ct);

        var menuItemCount = await _db.MenuItems
            .CountAsync(i => i.Category.TenantId == tenantId && !i.IsArchived && !i.Category.IsArchived, ct);

        return new TenantDashboard(
            branchCount,
            employeeCount,
            todayOrderCount,
            todayRevenue,
            openOrderCount,
            categoryCount,
            menuItemCount,
            recentOrders);
    }
}