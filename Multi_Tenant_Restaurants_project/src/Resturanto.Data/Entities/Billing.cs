using System.ComponentModel.DataAnnotations;

namespace Resturanto.Data.Entities;

public class Plan
{
    public int PlanId { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    /// <summary>Price in EGP per billing period.</summary>
    public decimal Price { get; set; }

    public BillingPeriod BillingPeriod { get; set; } = BillingPeriod.Monthly;

    /// <summary>Null means unlimited.</summary>
    public int? MaxBranches { get; set; }

    /// <summary>Null means unlimited.</summary>
    public int? MaxUsers { get; set; }

    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }

    public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}

public class Subscription : IHasCreatedAt
{
    public int SubscriptionId { get; set; }

    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public int PlanId { get; set; }
    public Plan Plan { get; set; } = null!;

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;

    /// <summary>Price charged when the subscription started. Kept even if the plan price changes.</summary>
    public decimal PriceAtPurchase { get; set; }

    public DateTime CreatedAt { get; set; }
}
