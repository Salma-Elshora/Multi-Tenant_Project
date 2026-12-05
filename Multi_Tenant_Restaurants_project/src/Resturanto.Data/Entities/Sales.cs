using System.ComponentModel.DataAnnotations;

namespace Resturanto.Data.Entities;

public class RestaurantTable
{
    public int TableId { get; set; }

    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    [MaxLength(20)]
    public string TableNumber { get; set; } = string.Empty;

    public int Capacity { get; set; } = 2;

    public bool IsActive { get; set; } = true;

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

public class Customer : IHasCreatedAt
{
    public int CustomerId { get; set; }

    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(150)]
    public string? Email { get; set; }

    public DateTime CreatedAt { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

public class Order : IHasCreatedAt, IHasUpdatedAt
{
    public int OrderId { get; set; }

    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    public int? TableId { get; set; }
    public RestaurantTable? Table { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>Sequential number inside the branch: #0001, #0002 ...</summary>
    public int OrderNumber { get; set; }

    public OrderType OrderType { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    public decimal SubTotal { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal TotalAmount { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    /// <summary>Null for orders placed by a customer on the public website.</summary>
    public Guid? CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }

    public OrderSource Source { get; set; } = OrderSource.Pos;

    [MaxLength(300)]
    public string? DeliveryAddress { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}

public class OrderItem
{
    public int OrderItemId { get; set; }

    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int MenuItemId { get; set; }
    public MenuItem MenuItem { get; set; } = null!;

    /// <summary>Name at the moment of sale. Kept so old receipts never change.</summary>
    [MaxLength(150)]
    public string MenuItemName { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal Subtotal { get; set; }

    [MaxLength(300)]
    public string? Notes { get; set; }
}

public class Payment
{
    public int PaymentId { get; set; }

    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public decimal Amount { get; set; }

    public PaymentMethod PaymentMethod { get; set; }

    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Completed;

    public DateTime? PaidAt { get; set; }

    [MaxLength(100)]
    public string? Reference { get; set; }

    public Guid CreatedByUserId { get; set; }
    public ApplicationUser CreatedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
