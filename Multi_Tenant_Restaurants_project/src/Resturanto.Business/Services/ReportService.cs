using Microsoft.EntityFrameworkCore;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record ReportBranchOption(int BranchId, string Name);

public record PaymentMethodSummary(PaymentMethod Method, int Count, decimal TotalAmount);

public record BranchRevenueSummary(int BranchId, string BranchName, int PaymentCount, decimal TotalAmount);

public record FinancePaymentRow(
    int PaymentId,
    int OrderId,
    int OrderNumber,
    string BranchName,
    PaymentMethod Method,
    PaymentStatus Status,
    decimal Amount,
    DateTime? PaidAt,
    string? CollectedByName);

public record FinanceReportDto(
    decimal TotalRevenue,
    int PaymentCount,
    int CompletedOrdersCount,
    int CancelledOrdersCount,
    decimal TotalDiscounts,
    IReadOnlyList<PaymentMethodSummary> ByMethod,
    IReadOnlyList<BranchRevenueSummary> ByBranch,
    IReadOnlyList<FinancePaymentRow> Payments);

/// <summary>
/// Read-only financial reporting for owners, managers, and accountants.
/// Strictly scoped by tenantId and optional allowedBranchIds.
/// </summary>
public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<ReportBranchOption>> GetBranchOptionsAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Branches
            .AsNoTracking()
            .Where(b => b.Restaurant.TenantId == tenantId);

        if (allowedBranchIds is not null)
        {
            if (allowedBranchIds.Count == 0)
            {
                return [];
            }

            query = query.Where(b => allowedBranchIds.Contains(b.BranchId));
        }

        return await query
            .OrderBy(b => b.Name)
            .Select(b => new ReportBranchOption(b.BranchId, b.Name))
            .ToListAsync(ct);
    }

    public async Task<FinanceReportDto> GetFinanceReportAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        DateTime fromUtc,
        DateTime toUtc,
        int? branchId = null,
        PaymentMethod? paymentMethod = null,
        CancellationToken ct = default)
    {
        if (allowedBranchIds is not null && allowedBranchIds.Count == 0)
        {
            return new FinanceReportDto(0m, 0, 0, 0, 0m, [], [], []);
        }

        if (branchId.HasValue && allowedBranchIds is not null && !allowedBranchIds.Contains(branchId.Value))
        {
            return new FinanceReportDto(0m, 0, 0, 0, 0m, [], [], []);
        }

        var paymentsQuery = _db.Payments
            .AsNoTracking()
            .Where(p => p.Order.TenantId == tenantId
                        && p.PaymentStatus == PaymentStatus.Completed
                        && p.PaidAt >= fromUtc
                        && p.PaidAt < toUtc);

        var ordersQuery = _db.Orders
            .AsNoTracking()
            .Where(o => o.TenantId == tenantId
                        && o.CreatedAt >= fromUtc
                        && o.CreatedAt < toUtc);

        if (allowedBranchIds is not null)
        {
            paymentsQuery = paymentsQuery.Where(p => allowedBranchIds.Contains(p.Order.BranchId));
            ordersQuery = ordersQuery.Where(o => allowedBranchIds.Contains(o.BranchId));
        }

        if (branchId.HasValue)
        {
            paymentsQuery = paymentsQuery.Where(p => p.Order.BranchId == branchId.Value);
            ordersQuery = ordersQuery.Where(o => o.BranchId == branchId.Value);
        }

        if (paymentMethod.HasValue)
        {
            paymentsQuery = paymentsQuery.Where(p => p.PaymentMethod == paymentMethod.Value);
        }

        var totalRevenue = await paymentsQuery.SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var paymentCount = await paymentsQuery.CountAsync(ct);

        var completedOrdersCount = await ordersQuery.CountAsync(o => o.Status == OrderStatus.Completed, ct);
        var cancelledOrdersCount = await ordersQuery.CountAsync(o => o.Status == OrderStatus.Cancelled, ct);
        var totalDiscounts = await ordersQuery
            .Where(o => o.Status != OrderStatus.Cancelled)
            .SumAsync(o => (decimal?)o.DiscountAmount, ct) ?? 0m;

        var byMethodRaw = await paymentsQuery
            .GroupBy(p => p.PaymentMethod)
            .Select(g => new
            {
                Method = g.Key,
                Count = g.Count(),
                TotalAmount = g.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToListAsync(ct);

        var byMethod = byMethodRaw
            .Select(x => new PaymentMethodSummary(x.Method, x.Count, x.TotalAmount))
            .ToList();

        var byBranchRaw = await paymentsQuery
            .GroupBy(p => new { p.Order.BranchId, p.Order.Branch.Name })
            .Select(g => new
            {
                g.Key.BranchId,
                g.Key.Name,
                PaymentCount = g.Count(),
                TotalAmount = g.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToListAsync(ct);

        var byBranch = byBranchRaw
            .Select(x => new BranchRevenueSummary(x.BranchId, x.Name, x.PaymentCount, x.TotalAmount))
            .ToList();

        var payments = await paymentsQuery
            .OrderByDescending(p => p.PaidAt)
            .Take(200)
            .Select(p => new FinancePaymentRow(
                p.PaymentId,
                p.OrderId,
                p.Order.OrderNumber,
                p.Order.Branch.Name,
                p.PaymentMethod,
                p.PaymentStatus,
                p.Amount,
                p.PaidAt,
                p.CreatedByUser.FullName))
            .ToListAsync(ct);

        return new FinanceReportDto(
            totalRevenue,
            paymentCount,
            completedOrdersCount,
            cancelledOrdersCount,
            totalDiscounts,
            byMethod,
            byBranch,
            payments);
    }
}