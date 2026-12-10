using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Security;


public class TenantContextLoader
{
    private readonly AppDbContext _db;

    public TenantContextLoader(AppDbContext db)
    {
        _db = db;
    }

    public async Task LoadAsync(CurrentUser currentUser, ClaimsPrincipal principal, CancellationToken ct = default)
    {
        currentUser.Clear();

        if (principal.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var idValue = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var userId))
        {
            return;
        }

        var user = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.FullName, u.ProfileImageUrl, u.IsActive, u.IsPlatformAdmin })
            .FirstOrDefaultAsync(ct);

        if (user is null || !user.IsActive)
        {
            return;
        }

        if (user.IsPlatformAdmin)
        {
            currentUser.SetPlatformAdmin(user.Id, user.FullName, user.ProfileImageUrl);
            return;
        }

        var memberships = await _db.Memberships
            .AsNoTracking()
            .Where(m => m.UserId == user.Id && m.IsActive && m.Tenant.IsActive)
            .Select(m => new
            {
                m.MembershipId,
                m.TenantId,
                m.Role,
                TenantName = m.Tenant.Name
            })
            .ToListAsync(ct);

        if (memberships.Count == 0)
        {
            return;
        }


        var tenantClaim = principal.FindFirstValue(ClaimNames.TenantId);
        var selected = int.TryParse(tenantClaim, out var tenantId)
            ? memberships.FirstOrDefault(m => m.TenantId == tenantId)
            : null;

        if (selected is null)
        {
            return;
        }

        var branchIds = await _db.EmployeeBranches
            .AsNoTracking()
            .Where(eb => eb.MembershipId == selected.MembershipId)
            .Select(eb => eb.BranchId)
            .ToListAsync(ct);

        currentUser.SetTenantMember(
            user.Id,
            user.FullName,
            selected.MembershipId,
            selected.TenantId,
            selected.TenantName,
            selected.Role,
            branchIds,
            user.ProfileImageUrl);
    }
}
