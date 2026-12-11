using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record BranchRow(
    int BranchId,
    string Name,
    string? Address,
    string? Phone,
    bool IsActive,
    int EmployeeCount,
    int OrderCount);

public record BranchPlanLimits(string PlanName, int? MaxBranches, int CurrentBranches)
{
    public bool CanAdd => MaxBranches is null || CurrentBranches < MaxBranches;
}

/// <summary>
/// Branches of the tenant's restaurant. Every method takes the tenant id that was
/// resolved from the authenticated membership, never from the request body.
/// </summary>
public class BranchService
{
    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public BranchService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    public async Task<List<BranchRow>> ListAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Branches.Where(b => b.Restaurant.TenantId == tenantId);

        if (allowedBranchIds is not null)
        {
            query = query.Where(b => allowedBranchIds.Contains(b.BranchId));
        }

        return await query
            .OrderBy(b => b.Name)
            .Select(b => new BranchRow(
                b.BranchId,
                b.Name,
                b.Address,
                b.Phone,
                b.IsActive,
                b.EmployeeBranches.Count,
                b.Orders.Count))
            .ToListAsync(ct);
    }

    public async Task<Branch?> GetAsync(int tenantId, int branchId, CancellationToken ct = default)
    {
        return await _db.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);
    }

    public async Task<BranchPlanLimits> GetPlanLimitsAsync(int tenantId, CancellationToken ct = default)
    {
        var current = await _db.Branches.CountAsync(b => b.Restaurant.TenantId == tenantId, ct);

        var plan = await _db.Subscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SubscriptionStatus.Active)
            .Select(s => new { s.Plan.Name, s.Plan.MaxBranches })
            .FirstOrDefaultAsync(ct);

        return new BranchPlanLimits(plan?.Name ?? "No plan", plan?.MaxBranches, current);
    }

    public async Task<Result<int>> CreateAsync(
        int tenantId,
        Guid? userId,
        string name,
        string? address,
        string? phone,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            return Result<int>.Failure("Branch name is required.");
        }

        if (name.Length > 150)
        {
            return Result<int>.Failure("Branch name must be 150 characters or fewer.");
        }

        var restaurant = await _db.Restaurants
            .FirstOrDefaultAsync(r => r.TenantId == tenantId, ct);

        if (restaurant is null)
        {
            return Result<int>.Failure("This account has no restaurant yet.");
        }

        var limits = await GetPlanLimitsAsync(tenantId, ct);
        if (!limits.CanAdd)
        {
            var allowed = limits.MaxBranches == 1 ? "1 branch" : $"{limits.MaxBranches} branches";
            return Result<int>.Failure(
                $"The {limits.PlanName} plan allows {allowed}. Upgrade the plan to add another branch.");
        }

        var duplicate = await _db.Branches.AnyAsync(
            b => b.RestaurantId == restaurant.RestaurantId && b.Name.ToLower() == name.ToLower(), ct);

        if (duplicate)
        {
            return Result<int>.Failure("A branch with this name already exists.");
        }

        var branch = new Branch
        {
            RestaurantId = restaurant.RestaurantId,
            Name = name,
            Address = Normalize(address),
            Phone = Normalize(phone),
            IsActive = true
        };

        _db.Branches.Add(branch);

        await _db.SaveChangesAsync(ct);

        _activity.Track(tenantId, userId, "BranchCreated", nameof(Branch), branch.BranchId.ToString(),
            $"Branch \"{name}\" created");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(branch.BranchId);
    }

    public async Task<Result> UpdateAsync(
        int tenantId,
        int branchId,
        Guid? userId,
        string name,
        string? address,
        string? phone,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            return Result.Failure("Branch name is required.");
        }

        if (name.Length > 150)
        {
            return Result.Failure("Branch name must be 150 characters or fewer.");
        }

        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result.Failure("Branch not found.");
        }

        var duplicate = await _db.Branches.AnyAsync(
            b => b.RestaurantId == branch.RestaurantId
                 && b.BranchId != branchId
                 && b.Name.ToLower() == name.ToLower(), ct);

        if (duplicate)
        {
            return Result.Failure("Another branch already uses this name.");
        }

        branch.Name = name;
        branch.Address = Normalize(address);
        branch.Phone = Normalize(phone);

        _activity.Track(tenantId, userId, "BranchUpdated", nameof(Branch), branchId.ToString(),
            $"Branch \"{name}\" updated");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> SetActiveAsync(
        int tenantId,
        int branchId,
        Guid? userId,
        bool isActive,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result.Failure("Branch not found.");
        }

        if (branch.IsActive == isActive)
        {
            return Result.Success();
        }

        if (!isActive)
        {
            var otherActive = await _db.Branches.AnyAsync(
                b => b.RestaurantId == branch.RestaurantId && b.BranchId != branchId && b.IsActive, ct);

            if (!otherActive)
            {
                return Result.Failure("At least one branch must stay active.");
            }
        }

        branch.IsActive = isActive;

        _activity.Track(tenantId, userId,
            isActive ? "BranchReopened" : "BranchClosed",
            nameof(Branch), branchId.ToString(),
            $"Branch \"{branch.Name}\" {(isActive ? "reopened" : "closed")}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    /// <summary>Only branches with no history can be deleted; otherwise they are closed.</summary>
    public async Task<Result> DeleteAsync(
        int tenantId,
        int branchId,
        Guid? userId,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result.Failure("Branch not found.");
        }

        var hasHistory = await _db.Orders.AnyAsync(o => o.BranchId == branchId, ct);
        if (hasHistory)
        {
            return Result.Failure("This branch already has orders and cannot be deleted. Close it instead.");
        }

        var memberCount = await _db.Branches.CountAsync(b => b.RestaurantId == branch.RestaurantId, ct);
        if (memberCount <= 1)
        {
            return Result.Failure("A restaurant needs at least one branch.");
        }

        _db.EmployeeBranches.RemoveRange(_db.EmployeeBranches.Where(eb => eb.BranchId == branchId));
        _db.BranchMenuItems.RemoveRange(_db.BranchMenuItems.Where(bi => bi.BranchId == branchId));
        _db.RestaurantTables.RemoveRange(_db.RestaurantTables.Where(t => t.BranchId == branchId));
        _db.Branches.Remove(branch);

        _activity.Track(tenantId, userId, "BranchDeleted", nameof(Branch), branchId.ToString(),
            $"Branch \"{branch.Name}\" deleted");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
