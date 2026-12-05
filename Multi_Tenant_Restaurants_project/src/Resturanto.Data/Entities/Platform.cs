using System.ComponentModel.DataAnnotations;

namespace Resturanto.Data.Entities;

/// <summary>
/// A customer company of the platform. This is the isolation boundary:
/// every operational record belongs to exactly one tenant.
/// </summary>
public class Tenant : IHasCreatedAt
{
    public int TenantId { get; set; }

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    /// <summary>URL friendly unique name, used for internal references.</summary>
    [MaxLength(60)]
    public string Slug { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<Restaurant> Restaurants { get; set; } = new List<Restaurant>();
    public ICollection<Membership> Memberships { get; set; } = new List<Membership>();
    public ICollection<Customer> Customers { get; set; } = new List<Customer>();
    public ICollection<Category> Categories { get; set; } = new List<Category>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
    public ICollection<ActivityLog> ActivityLogs { get; set; } = new List<ActivityLog>();
}

public class Restaurant : IHasCreatedAt
{
    public int RestaurantId { get; set; }

    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    /// <summary>Relative path of the uploaded logo, e.g. /uploads/logos/abc.png</summary>
    [MaxLength(300)]
    public string? Logo { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public ICollection<Branch> Branches { get; set; } = new List<Branch>();
    public ICollection<Category> Categories { get; set; } = new List<Category>();
    public RestaurantWebsite? Website { get; set; }
    public RestaurantSetting? Setting { get; set; }
}

public class Branch
{
    public int BranchId { get; set; }

    public int RestaurantId { get; set; }
    public Restaurant Restaurant { get; set; } = null!;

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Address { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<EmployeeBranch> EmployeeBranches { get; set; } = new List<EmployeeBranch>();
    public ICollection<BranchMenuItem> BranchMenuItems { get; set; } = new List<BranchMenuItem>();
    public ICollection<RestaurantTable> Tables { get; set; } = new List<RestaurantTable>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

/// <summary>Links a user to a tenant with one role. Replaces the original "RestaurantUser".</summary>
public class Membership : IHasCreatedAt
{
    public int MembershipId { get; set; }

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public MembershipRole Role { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public ICollection<EmployeeBranch> EmployeeBranches { get; set; } = new List<EmployeeBranch>();
}

/// <summary>Which branches a membership may operate. Owners and managers do not need rows here.</summary>
public class EmployeeBranch
{
    public int EmployeeBranchId { get; set; }

    public int MembershipId { get; set; }
    public Membership Membership { get; set; } = null!;

    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
}

/// <summary>Simple audit trail shown to platform admins and tenant owners.</summary>
public class ActivityLog
{
    public long ActivityLogId { get; set; }

    public int? TenantId { get; set; }
    public Tenant? Tenant { get; set; }

    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    [MaxLength(80)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? EntityType { get; set; }

    [MaxLength(80)]
    public string? EntityId { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }
}
