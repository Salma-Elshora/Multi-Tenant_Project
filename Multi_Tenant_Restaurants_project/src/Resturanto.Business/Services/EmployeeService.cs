using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record EmployeeRow(
    int MembershipId,
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    MembershipRole Role,
    bool IsActive,
    IReadOnlyList<string> BranchNames,
    DateTime CreatedAt,
    bool IsYou);

public record EmployeeBranchOption(int BranchId, string Name);

public record EmployeePlanLimits(string PlanName, int? MaxUsers, int CurrentUsers)
{
    public bool CanAdd => MaxUsers is null || CurrentUsers < MaxUsers;
}

/// <summary>
/// The tenant's team. A person is an <see cref="ApplicationUser"/> plus one
/// <see cref="Membership"/> that carries the role for this tenant. The same
/// person can therefore work for two restaurants with two different roles.
/// </summary>
public class EmployeeService
{
    private static readonly MembershipRole[] AssignableRoles =
    [
        MembershipRole.Manager,
        MembershipRole.Cashier,
        MembershipRole.Waiter,
        MembershipRole.Kitchen,
        MembershipRole.Accountant
    ];

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ActivityLogger _activity;

    public EmployeeService(AppDbContext db, UserManager<ApplicationUser> users, ActivityLogger activity)
    {
        _db = db;
        _users = users;
        _activity = activity;
    }

    public static IReadOnlyList<MembershipRole> Roles => AssignableRoles;

    public async Task<EmployeePlanLimits> GetLimitsAsync(int tenantId, CancellationToken ct = default)
    {
        var current = await _db.Memberships.CountAsync(m => m.TenantId == tenantId, ct);

        var plan = await _db.Subscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Status == SubscriptionStatus.Active)
            .Select(s => new { s.Plan.Name, s.Plan.MaxUsers })
            .FirstOrDefaultAsync(ct);

        return new EmployeePlanLimits(plan?.Name ?? "No plan", plan?.MaxUsers, current);
    }

    public async Task<List<EmployeeBranchOption>> GetBranchOptionsAsync(int tenantId, CancellationToken ct = default)
    {
        return await _db.Branches
            .Where(b => b.Restaurant.TenantId == tenantId && b.IsActive)
            .OrderBy(b => b.Name)
            .Select(b => new EmployeeBranchOption(b.BranchId, b.Name))
            .ToListAsync(ct);
    }

    public async Task<List<EmployeeRow>> ListAsync(
        int tenantId,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        var employees = await _db.Memberships
            .AsNoTracking()
            .Where(m => m.TenantId == tenantId)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.User.FullName)
            .Select(m => new
            {
                m.MembershipId,
                m.UserId,
                m.User.FullName,
                Email = m.User.Email ?? string.Empty,
                m.User.PhoneNumber,
                m.Role,
                m.IsActive,
                m.CreatedAt,
                Branches = m.EmployeeBranches.Select(eb => eb.Branch.Name).ToList()
            })
            .ToListAsync(ct);

        return employees
            .Select(m => new EmployeeRow(
                m.MembershipId,
                m.UserId,
                m.FullName,
                m.Email,
                m.PhoneNumber,
                m.Role,
                m.IsActive,
                m.Branches,
                m.CreatedAt,
                currentUserId.HasValue && m.UserId == currentUserId.Value))
            .ToList();
    }

    public async Task<EmployeeEditModel?> GetAsync(int tenantId, int membershipId, CancellationToken ct = default)
    {
        var membership = await _db.Memberships
            .AsNoTracking()
            .Where(m => m.MembershipId == membershipId && m.TenantId == tenantId)
            .Select(m => new EmployeeEditModel(
                m.MembershipId,
                m.User.FullName,
                m.User.Email ?? string.Empty,
                m.User.PhoneNumber,
                m.Role,
                m.IsActive,
                m.EmployeeBranches.Select(eb => eb.BranchId).ToList()))
            .FirstOrDefaultAsync(ct);

        return membership;
    }

    public async Task<Result<int>> CreateAsync(
        int tenantId,
        Guid? actorUserId,
        string fullName,
        string email,
        string? phone,
        string password,
        MembershipRole role,
        IReadOnlyCollection<int> branchIds,
        CancellationToken ct = default)
    {
        fullName = (fullName ?? string.Empty).Trim();
        email = (email ?? string.Empty).Trim().ToLowerInvariant();

        if (fullName.Length == 0)
        {
            return Result<int>.Failure("Full name is required.");
        }

        if (fullName.Length > 150)
        {
            return Result<int>.Failure("Full name must be 150 characters or fewer.");
        }

        if (!IsValidEmail(email))
        {
            return Result<int>.Failure("Enter a valid email address.");
        }

        if (role == MembershipRole.Owner || !AssignableRoles.Contains(role))
        {
            return Result<int>.Failure("Choose a staff role. There is only one owner per restaurant.");
        }

        var branches = await ResolveBranchesAsync(tenantId, branchIds, role, ct);
        if (!branches.Succeeded)
        {
            return Result<int>.Failure(branches.Error!);
        }

        var limits = await GetLimitsAsync(tenantId, ct);
        if (!limits.CanAdd)
        {
            var allowed = limits.MaxUsers == 1 ? "1 user" : $"{limits.MaxUsers} users";
            return Result<int>.Failure(
                $"The {limits.PlanName} plan allows {allowed}. Upgrade the plan to add another team member.");
        }

        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return Result<int>.Failure("This email already has a Resturanto account.");
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = Normalize(phone),
            EmailConfirmed = true,
            IsActive = true
        };

        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return Result<int>.Failure(string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        var membership = new Membership
        {
            UserId = user.Id,
            TenantId = tenantId,
            Role = role,
            IsActive = true,
            EmployeeBranches = branches.Value!
                .Select(branchId => new EmployeeBranch { BranchId = branchId })
                .ToList()
        };

        _db.Memberships.Add(membership);

        _activity.Track(tenantId, actorUserId, "EmployeeInvited", nameof(Membership), null,
            $"{fullName} added as {role}");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(membership.MembershipId);
    }

    public async Task<Result> UpdateAsync(
        int tenantId,
        int membershipId,
        Guid? actorUserId,
        string fullName,
        string? phone,
        MembershipRole role,
        bool isActive,
        IReadOnlyCollection<int> branchIds,
        CancellationToken ct = default)
    {
        fullName = (fullName ?? string.Empty).Trim();

        if (fullName.Length == 0)
        {
            return Result.Failure("Full name is required.");
        }

        var membership = await _db.Memberships
            .Include(m => m.User)
            .Include(m => m.EmployeeBranches)
            .FirstOrDefaultAsync(m => m.MembershipId == membershipId && m.TenantId == tenantId, ct);

        if (membership is null)
        {
            return Result.Failure("Team member not found.");
        }

        var isSelf = actorUserId.HasValue && membership.UserId == actorUserId.Value;

        if (membership.Role == MembershipRole.Owner && role != MembershipRole.Owner)
        {
            return Result.Failure("The owner's role cannot be changed.");
        }

        if (role == MembershipRole.Owner || !AssignableRoles.Contains(role))
        {
            return Result.Failure("Choose a staff role. There is only one owner per restaurant.");
        }

        if (isSelf && !isActive)
        {
            return Result.Failure("You cannot deactivate your own account.");
        }

        var branches = await ResolveBranchesAsync(tenantId, branchIds, role, ct);
        if (!branches.Succeeded)
        {
            return Result.Failure(branches.Error!);
        }

        membership.User.FullName = fullName;
        membership.User.PhoneNumber = Normalize(phone);
        membership.Role = role;
        membership.IsActive = isActive;

        _db.EmployeeBranches.RemoveRange(membership.EmployeeBranches);
        membership.EmployeeBranches = branches.Value!
            .Select(branchId => new EmployeeBranch { MembershipId = membershipId, BranchId = branchId })
            .ToList();

        _activity.Track(tenantId, actorUserId, "EmployeeUpdated", nameof(Membership), membershipId.ToString(),
            $"{fullName} updated ({(isActive ? "active" : "disabled")}, {role})");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> SetActiveAsync(
        int tenantId,
        int membershipId,
        Guid? actorUserId,
        bool isActive,
        CancellationToken ct = default)
    {
        var membership = await _db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.MembershipId == membershipId && m.TenantId == tenantId, ct);

        if (membership is null)
        {
            return Result.Failure("Team member not found.");
        }

        if (actorUserId.HasValue && membership.UserId == actorUserId.Value && !isActive)
        {
            return Result.Failure("You cannot deactivate your own account.");
        }

        membership.IsActive = isActive;

        _activity.Track(tenantId, actorUserId,
            isActive ? "EmployeeEnabled" : "EmployeeDisabled",
            nameof(Membership), membershipId.ToString(),
            $"{membership.User.FullName} {(isActive ? "enabled" : "disabled")}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    /// <summary>Removes the membership, never the user account: history must keep its author.</summary>
    public async Task<Result> RemoveAsync(
        int tenantId,
        int membershipId,
        Guid? actorUserId,
        CancellationToken ct = default)
    {
        var membership = await _db.Memberships
            .Include(m => m.User)
            .Include(m => m.EmployeeBranches)
            .FirstOrDefaultAsync(m => m.MembershipId == membershipId && m.TenantId == tenantId, ct);

        if (membership is null)
        {
            return Result.Failure("Team member not found.");
        }

        if (actorUserId.HasValue && membership.UserId == actorUserId.Value)
        {
            return Result.Failure("You cannot remove yourself from the team.");
        }

        if (membership.Role == MembershipRole.Owner)
        {
            return Result.Failure("The restaurant owner cannot be removed.");
        }

        _db.EmployeeBranches.RemoveRange(membership.EmployeeBranches);
        _db.Memberships.Remove(membership);

        _activity.Track(tenantId, actorUserId, "EmployeeRemoved", nameof(Membership), membershipId.ToString(),
            $"{membership.User.FullName} removed from the team");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> ResetPasswordAsync(
        int tenantId,
        int membershipId,
        Guid? actorUserId,
        string newPassword,
        CancellationToken ct = default)
    {
        var membership = await _db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.MembershipId == membershipId && m.TenantId == tenantId, ct);

        if (membership is null)
        {
            return Result.Failure("Team member not found.");
        }

        var remove = await _users.RemovePasswordAsync(membership.User);
        if (!remove.Succeeded)
        {
            return Result.Failure(string.Join(" ", remove.Errors.Select(e => e.Description)));
        }

        var add = await _users.AddPasswordAsync(membership.User, newPassword);
        if (!add.Succeeded)
        {
            return Result.Failure(string.Join(" ", add.Errors.Select(e => e.Description)));
        }

        // Invalidate any existing login cookie for that person.
        await _users.UpdateSecurityStampAsync(membership.User);

        _activity.Track(tenantId, actorUserId, "EmployeePasswordReset", nameof(Membership), membershipId.ToString(),
            $"Password reset for {membership.User.FullName}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    // ------------------------------------------------------------------ helpers

    private async Task<Result<List<int>>> ResolveBranchesAsync(
        int tenantId,
        IReadOnlyCollection<int> branchIds,
        MembershipRole role,
        CancellationToken ct)
    {
        // Cashiers, waiters and kitchen staff work in specific branches.
        // Managers and accountants are tenant-wide and need no rows.
        var branchScoped = role is MembershipRole.Cashier or MembershipRole.Waiter or MembershipRole.Kitchen;

        var requested = branchIds.Distinct().ToList();

        if (branchScoped && requested.Count == 0)
        {
            return Result<List<int>>.Failure($"Select at least one branch for this {role}.");
        }

        if (requested.Count > 0)
        {
            var valid = await _db.Branches
                .Where(b => requested.Contains(b.BranchId) && b.Restaurant.TenantId == tenantId)
                .Select(b => b.BranchId)
                .ToListAsync(ct);

            if (valid.Count != requested.Count)
            {
                return Result<List<int>>.Failure("One of the selected branches does not belong to your restaurant.");
            }

            return Result<List<int>>.Success(valid);
        }

        return Result<List<int>>.Success([]);
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length is < 5 or > 150 || !email.Contains('@'))
        {
            return false;
        }

        var parts = email.Split('@');
        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Contains('.') && !parts[1].StartsWith('.');
    }

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}

public record EmployeeEditModel(
    int MembershipId,
    string FullName,
    string Email,
    string? Phone,
    MembershipRole Role,
    bool IsActive,
    IReadOnlyList<int> BranchIds);
