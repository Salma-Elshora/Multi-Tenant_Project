using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record TableRow(
    int TableId,
    string TableNumber,
    int Capacity,
    bool IsActive,
    int BranchId,
    string BranchName,
    bool IsOccupied,
    string? ActiveOrderNumber,
    int OrderCount);

public record TableBranchOption(int BranchId, string Name);

/// <summary>
/// Dining tables of a branch. A table is where a dine-in order is served,
/// so this service also reports whether a table currently has an open order.
/// </summary>
public class TableService
{
    private static readonly OrderStatus[] OpenStatuses =
    [
        OrderStatus.Pending,
        OrderStatus.Confirmed,
        OrderStatus.Preparing,
        OrderStatus.Ready,
        OrderStatus.Served
    ];

    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public TableService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    public async Task<List<TableBranchOption>> GetBranchOptionsAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Branches.Where(b => b.Restaurant.TenantId == tenantId && b.IsActive);

        if (allowedBranchIds is not null && allowedBranchIds.Count > 0)
        {
            query = query.Where(b => allowedBranchIds.Contains(b.BranchId));
        }

        return await query
            .OrderBy(b => b.Name)
            .Select(b => new TableBranchOption(b.BranchId, b.Name))
            .ToListAsync(ct);
    }

    public async Task<List<TableRow>> ListAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        int? branchId = null,
        CancellationToken ct = default)
    {
        var query = _db.RestaurantTables
            .Where(t => t.Branch.Restaurant.TenantId == tenantId);

        if (branchId.HasValue)
        {
            query = query.Where(t => t.BranchId == branchId.Value);
        }

        if (allowedBranchIds is not null && allowedBranchIds.Count > 0)
        {
            query = query.Where(t => allowedBranchIds.Contains(t.BranchId));
        }

        var tables = await query
            .OrderBy(t => t.Branch.Name)
            .ThenBy(t => t.TableNumber)
            .Select(t => new
            {
                t.TableId,
                t.TableNumber,
                t.Capacity,
                t.IsActive,
                t.BranchId,
                BranchName = t.Branch.Name,
                OrderCount = t.Orders.Count,
                OpenOrders = t.Orders
                    .Where(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled)
                    .Select(o => o.OrderNumber)
                    .ToList()
            })
            .ToListAsync(ct);

        return tables
            .Select(t => new TableRow(
                t.TableId,
                t.TableNumber,
                t.Capacity,
                t.IsActive,
                t.BranchId,
                t.BranchName,
                t.OpenOrders.Count > 0,
                t.OpenOrders.Count > 0 ? $"#{t.OpenOrders[0]:0000}" : null,
                t.OrderCount))
            .ToList();
    }

    public async Task<RestaurantTable?> GetAsync(
        int tenantId,
        int tableId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var table = await _db.RestaurantTables
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TableId == tableId && t.Branch.Restaurant.TenantId == tenantId, ct);

        if (table is null)
        {
            return null;
        }

        if (allowedBranchIds is not null && allowedBranchIds.Count > 0 && !allowedBranchIds.Contains(table.BranchId))
        {
            return null;
        }

        return table;
    }

    public async Task<Result<int>> CreateAsync(
        int tenantId,
        Guid? userId,
        int branchId,
        string tableNumber,
        int capacity,
        CancellationToken ct = default)
    {
        tableNumber = (tableNumber ?? string.Empty).Trim();

        var validation = Validate(tableNumber, capacity);
        if (validation is not null)
        {
            return Result<int>.Failure(validation);
        }

        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result<int>.Failure("Choose a branch that belongs to your restaurant.");
        }

        var duplicate = await _db.RestaurantTables.AnyAsync(
            t => t.BranchId == branchId && t.TableNumber.ToLower() == tableNumber.ToLower(), ct);

        if (duplicate)
        {
            return Result<int>.Failure($"Branch \"{branch.Name}\" already has table {tableNumber}.");
        }

        var table = new RestaurantTable
        {
            BranchId = branchId,
            TableNumber = tableNumber,
            Capacity = capacity,
            IsActive = true
        };

        _db.RestaurantTables.Add(table);

        _activity.Track(tenantId, userId, "TableCreated", nameof(RestaurantTable), null,
            $"Table {tableNumber} added to \"{branch.Name}\"");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(table.TableId);
    }

    public async Task<Result> UpdateAsync(
        int tenantId,
        int tableId,
        Guid? userId,
        string tableNumber,
        int capacity,
        CancellationToken ct = default)
    {
        tableNumber = (tableNumber ?? string.Empty).Trim();

        var validation = Validate(tableNumber, capacity);
        if (validation is not null)
        {
            return Result.Failure(validation);
        }

        var table = await _db.RestaurantTables
            .Include(t => t.Branch)
            .FirstOrDefaultAsync(t => t.TableId == tableId && t.Branch.Restaurant.TenantId == tenantId, ct);

        if (table is null)
        {
            return Result.Failure("Table not found.");
        }

        var duplicate = await _db.RestaurantTables.AnyAsync(
            t => t.BranchId == table.BranchId
                 && t.TableId != tableId
                 && t.TableNumber.ToLower() == tableNumber.ToLower(), ct);

        if (duplicate)
        {
            return Result.Failure($"Branch \"{table.Branch.Name}\" already has table {tableNumber}.");
        }

        table.TableNumber = tableNumber;
        table.Capacity = capacity;

        _activity.Track(tenantId, userId, "TableUpdated", nameof(RestaurantTable), tableId.ToString(),
            $"Table {tableNumber} updated");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> SetActiveAsync(
        int tenantId,
        int tableId,
        Guid? userId,
        bool isActive,
        CancellationToken ct = default)
    {
        var table = await _db.RestaurantTables
            .FirstOrDefaultAsync(t => t.TableId == tableId && t.Branch.Restaurant.TenantId == tenantId, ct);

        if (table is null)
        {
            return Result.Failure("Table not found.");
        }

        if (!isActive)
        {
            var occupied = await _db.Orders.AnyAsync(
                o => o.TableId == tableId && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled, ct);

            if (occupied)
            {
                return Result.Failure("This table has an open order. Close the order before taking the table out of service.");
            }
        }

        table.IsActive = isActive;

        _activity.Track(tenantId, userId,
            isActive ? "TableReopened" : "TableClosed",
            nameof(RestaurantTable), tableId.ToString(),
            $"Table {table.TableNumber} {(isActive ? "put back in service" : "taken out of service")}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> DeleteAsync(
        int tenantId,
        int tableId,
        Guid? userId,
        CancellationToken ct = default)
    {
        var table = await _db.RestaurantTables
            .FirstOrDefaultAsync(t => t.TableId == tableId && t.Branch.Restaurant.TenantId == tenantId, ct);

        if (table is null)
        {
            return Result.Failure("Table not found.");
        }

        if (await _db.Orders.AnyAsync(o => o.TableId == tableId, ct))
        {
            return Result.Failure("This table appears in past orders and must be kept for history. Take it out of service instead.");
        }

        _db.RestaurantTables.Remove(table);

        _activity.Track(tenantId, userId, "TableDeleted", nameof(RestaurantTable), tableId.ToString(),
            $"Table {table.TableNumber} deleted");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    private static string? Validate(string tableNumber, int capacity)
    {
        if (tableNumber.Length == 0)
        {
            return "Table number is required.";
        }

        if (tableNumber.Length > 20)
        {
            return "Table number must be 20 characters or fewer.";
        }

        if (capacity < 1)
        {
            return "Capacity must be at least 1 seat.";
        }

        if (capacity > 100)
        {
            return "Capacity looks too high. Check the number.";
        }

        return null;
    }
}
