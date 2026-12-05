using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record CustomerRow(
    int CustomerId,
    string Name,
    string? Phone,
    string? Email,
    int OrderCount,
    decimal TotalSpent,
    DateTime? LastOrderAt,
    DateTime CreatedAt);

public record CustomerOrderRow(
    int OrderId,
    int OrderNumber,
    string BranchName,
    OrderType OrderType,
    OrderStatus Status,
    OrderSource Source,
    decimal TotalAmount,
    DateTime CreatedAt,
    bool IsPaid);

public record CustomerDetailDto(
    int CustomerId,
    string Name,
    string? Phone,
    string? Email,
    DateTime CreatedAt,
    int OrderCount,
    decimal TotalSpent,
    IReadOnlyList<CustomerOrderRow> Orders);

/// <summary>
/// Manages tenant customers and their order history.
/// Every query is scoped to tenantId, and order history is further scoped to allowedBranchIds.
/// </summary>
public class CustomerService
{
    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public CustomerService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    public async Task<List<CustomerRow>> ListAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        string? search = null,
        CancellationToken ct = default)
    {
        var query = _db.Customers
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c =>
                c.Name.ToLower().Contains(term)
                || (c.Phone != null && c.Phone.ToLower().Contains(term))
                || (c.Email != null && c.Email.ToLower().Contains(term)));
        }

        if (allowedBranchIds is not null && allowedBranchIds.Count == 0)
        {
            return await query
                .OrderByDescending(c => c.CreatedAt)
                .Take(200)
                .Select(c => new CustomerRow(
                    c.CustomerId,
                    c.Name,
                    c.Phone,
                    c.Email,
                    0,
                    0m,
                    null,
                    c.CreatedAt))
                .ToListAsync(ct);
        }

        return await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(200)
            .Select(c => new CustomerRow(
                c.CustomerId,
                c.Name,
                c.Phone,
                c.Email,
                c.Orders.Count(o => allowedBranchIds == null || allowedBranchIds.Contains(o.BranchId)),
                c.Orders
                    .Where(o => o.Status != OrderStatus.Cancelled
                                && (allowedBranchIds == null || allowedBranchIds.Contains(o.BranchId)))
                    .Sum(o => (decimal?)o.TotalAmount) ?? 0m,
                c.Orders
                    .Where(o => allowedBranchIds == null || allowedBranchIds.Contains(o.BranchId))
                    .Max(o => (DateTime?)o.CreatedAt),
                c.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<CustomerDetailDto?> GetDetailsAsync(
        int tenantId,
        int customerId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var customer = await _db.Customers
            .AsNoTracking()
            .Where(c => c.CustomerId == customerId && c.TenantId == tenantId)
            .Select(c => new
            {
                c.CustomerId,
                c.Name,
                c.Phone,
                c.Email,
                c.CreatedAt
            })
            .FirstOrDefaultAsync(ct);

        if (customer is null)
        {
            return null;
        }

        List<CustomerOrderRow> orders;
        if (allowedBranchIds is not null && allowedBranchIds.Count == 0)
        {
            orders = [];
        }
        else
        {
            var ordersQuery = _db.Orders
                .AsNoTracking()
                .Where(o => o.TenantId == tenantId && o.CustomerId == customerId);

            if (allowedBranchIds is not null)
            {
                ordersQuery = ordersQuery.Where(o => allowedBranchIds.Contains(o.BranchId));
            }

            orders = await ordersQuery
                .OrderByDescending(o => o.CreatedAt)
                .Take(100)
                .Select(o => new CustomerOrderRow(
                    o.OrderId,
                    o.OrderNumber,
                    o.Branch.Name,
                    o.OrderType,
                    o.Status,
                    o.Source,
                    o.TotalAmount,
                    o.CreatedAt,
                    o.Payments.Any(p => p.PaymentStatus == PaymentStatus.Completed)))
                .ToListAsync(ct);
        }

        var totalSpent = orders
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Sum(o => o.TotalAmount);

        return new CustomerDetailDto(
            customer.CustomerId,
            customer.Name,
            customer.Phone,
            customer.Email,
            customer.CreatedAt,
            orders.Count,
            totalSpent,
            orders);
    }

    public async Task<Customer?> GetAsync(int tenantId, int customerId, CancellationToken ct = default)
    {
        return await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == customerId && c.TenantId == tenantId, ct);
    }

    public async Task<Result<int>> CreateAsync(
        int tenantId,
        Guid? userId,
        string name,
        string? phone,
        string? email,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();
        var normalizedPhone = Normalize(phone, 30);
        var normalizedEmail = Normalize(email, 150);

        var validation = Validate(name, normalizedEmail);
        if (validation is not null)
        {
            return Result<int>.Failure(validation);
        }

        if (normalizedPhone is not null)
        {
            var phoneExists = await _db.Customers.AnyAsync(
                c => c.TenantId == tenantId && c.Phone == normalizedPhone, ct);
            if (phoneExists)
            {
                return Result<int>.Failure("A customer with this phone number already exists.");
            }
        }

        var customer = new Customer
        {
            TenantId = tenantId,
            Name = name,
            Phone = normalizedPhone,
            Email = normalizedEmail
        };

        _db.Customers.Add(customer);
        await _db.SaveChangesAsync(ct);

        _activity.Track(tenantId, userId, "CustomerCreated", nameof(Customer), customer.CustomerId.ToString(),
            $"Customer \"{name}\" added");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(customer.CustomerId);
    }

    public async Task<Result> UpdateAsync(
        int tenantId,
        int customerId,
        Guid? userId,
        string name,
        string? phone,
        string? email,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();
        var normalizedPhone = Normalize(phone, 30);
        var normalizedEmail = Normalize(email, 150);

        var validation = Validate(name, normalizedEmail);
        if (validation is not null)
        {
            return Result.Failure(validation);
        }

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerId == customerId && c.TenantId == tenantId, ct);

        if (customer is null)
        {
            return Result.Failure("Customer not found.");
        }

        if (normalizedPhone is not null)
        {
            var phoneExists = await _db.Customers.AnyAsync(
                c => c.TenantId == tenantId && c.CustomerId != customerId && c.Phone == normalizedPhone, ct);
            if (phoneExists)
            {
                return Result.Failure("Another customer already uses this phone number.");
            }
        }

        customer.Name = name;
        customer.Phone = normalizedPhone;
        customer.Email = normalizedEmail;

        _activity.Track(tenantId, userId, "CustomerUpdated", nameof(Customer), customerId.ToString(),
            $"Customer \"{name}\" updated");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    private static string? Validate(string name, string? email)
    {
        if (name.Length == 0)
        {
            return "Customer name is required.";
        }

        if (name.Length > 150)
        {
            return "Customer name must be 150 characters or fewer.";
        }

        if (email is not null && !email.Contains('@'))
        {
            return "Enter a valid email address.";
        }

        return null;
    }

    private static string? Normalize(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
