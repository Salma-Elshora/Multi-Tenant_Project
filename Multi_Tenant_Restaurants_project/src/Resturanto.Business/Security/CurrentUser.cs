using Resturanto.Data.Entities;

namespace Resturanto.Business.Security;

public class CurrentUser
{
    public Guid? UserId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string? ProfileImageUrl { get; private set; }
    public bool IsPlatformAdmin { get; private set; }

    public int? TenantId { get; private set; }
    public string? TenantName { get; private set; }
    public int? MembershipId { get; private set; }
    public MembershipRole? Role { get; private set; }
    public IReadOnlyList<int> BranchIds { get; private set; } = Array.Empty<int>();

    public bool IsAuthenticated => UserId.HasValue;
    public bool HasTenant => TenantId.HasValue && Role.HasValue;

    public bool IsOwner => Role == MembershipRole.Owner;
    public bool IsManager => Role == MembershipRole.Manager;

    public bool SeesAllBranches => Role is MembershipRole.Owner or MembershipRole.Manager or MembershipRole.Accountant;

    public bool CanAccessBranch(int branchId) => SeesAllBranches || BranchIds.Contains(branchId);

    public string RoleLabel => Role switch
    {
        MembershipRole.Owner => "Owner",
        MembershipRole.Manager => "Manager",
        MembershipRole.Cashier => "Cashier",
        MembershipRole.Waiter => "Waiter",
        MembershipRole.Kitchen => "Kitchen",
        MembershipRole.Accountant => "Accountant",
        _ => "Member"
    };

    public void SetPlatformAdmin(Guid userId, string fullName, string? profileImageUrl = null)
    {
        UserId = userId;
        FullName = fullName;
        ProfileImageUrl = profileImageUrl;
        IsPlatformAdmin = true;
    }

    public void SetTenantMember(
        Guid userId,
        string fullName,
        int membershipId,
        int tenantId,
        string tenantName,
        MembershipRole role,
        IEnumerable<int> branchIds,
        string? profileImageUrl = null)
    {
        UserId = userId;
        FullName = fullName;
        ProfileImageUrl = profileImageUrl;
        MembershipId = membershipId;
        TenantId = tenantId;
        TenantName = tenantName;
        Role = role;
        BranchIds = branchIds.ToArray();
    }

    public void Clear()
    {
        UserId = null;
        FullName = string.Empty;
        ProfileImageUrl = null;
        IsPlatformAdmin = false;
        TenantId = null;
        TenantName = null;
        MembershipId = null;
        Role = null;
        BranchIds = Array.Empty<int>();
    }
}
