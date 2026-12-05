using System.Data;
using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

// ------------------------------------------------------------------ POS read models

public record PosBranchOption(int BranchId, string Name);

public record PosMenuItemRow(
    int MenuItemId,
    int CategoryId,
    string CategoryName,
    string Name,
    string? Description,
    decimal Price,
    bool IsAvailable);

public record PosCategoryGroup(int CategoryId, string Name, IReadOnlyList<PosMenuItemRow> Items);

public record PosTableOption(int TableId, string TableNumber, int Capacity, bool IsOccupied, string? OpenOrderNumber);

// ------------------------------------------------------------------ checkout input

public class CheckoutLineRequest
{
    public int MenuItemId { get; set; }
    public int Quantity { get; set; }
    public string? Notes { get; set; }
}

public class CheckoutRequest
{
    public int BranchId { get; set; }
    public string OrderType { get; set; } = "Takeaway";
    public int? TableId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? Notes { get; set; }
    public decimal DiscountAmount { get; set; }

    /// <summary>"Cash", "Card", "Wallet" to charge now. Null sends the order to the kitchen unpaid.</summary>
    public string? PaymentMethod { get; set; }

    public List<CheckoutLineRequest> Lines { get; set; } = new();
}

public record CheckoutOutcome(int OrderId, int OrderNumber, decimal Total, bool Paid, string Message);

// ------------------------------------------------------------------ list / detail

public record OrderListRow(
    int OrderId,
    int OrderNumber,
    string BranchName,
    string? TableNumber,
    string? CustomerName,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    int ItemCount,
    DateTime CreatedAt,
    string? CreatedByName,
    bool IsPaid);

public record OrderItemRow(
    string Name,
    int Quantity,
    decimal UnitPrice,
    decimal Subtotal,
    string? Notes);

public record PaymentRow(decimal Amount, PaymentMethod Method, PaymentStatus Status, DateTime? PaidAt);

public record OrderDetailRow(
    int OrderId,
    int OrderNumber,
    int BranchId,
    string BranchName,
    string? TableNumber,
    string? CustomerName,
    string? CustomerPhone,
    OrderType OrderType,
    OrderStatus Status,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal TotalAmount,
    string? Notes,
    string? DeliveryAddress,
    DateTime CreatedAt,
    string? CreatedByName,
    IReadOnlyList<OrderItemRow> Items,
    IReadOnlyList<PaymentRow> Payments);

public record KitchenItem(string Name, int Quantity, string? Notes);

public record KitchenTicket(
    int OrderId,
    int OrderNumber,
    int BranchId,
    string BranchName,
    string? TableNumber,
    OrderType OrderType,
    OrderStatus Status,
    DateTime CreatedAt,
    string? Notes,
    IReadOnlyList<KitchenItem> Items);

/// <summary>
/// The sales engine. Prices always come from the database, never from the browser;
/// branch access is re-checked on every read and write; order numbers are sequential
/// per branch inside a serializable transaction.
/// </summary>
public class OrderService
{
    private const int MaxQuantity = 99;
    private const decimal MaxDiscount = 100_000m;

    private static readonly OrderStatus[] KitchenStatuses =
    [
        OrderStatus.Confirmed,
        OrderStatus.Preparing,
        OrderStatus.Ready
    ];

    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Pending] = [OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.Preparing, OrderStatus.Cancelled],
        [OrderStatus.Preparing] = [OrderStatus.Ready, OrderStatus.Cancelled],
        [OrderStatus.Ready] = [OrderStatus.Served, OrderStatus.Cancelled],
        [OrderStatus.Served] = [OrderStatus.Cancelled],
        [OrderStatus.Completed] = [],
        [OrderStatus.Cancelled] = []
    };

    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public OrderService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    // ------------------------------------------------------------------ branches

    public async Task<List<PosBranchOption>> GetBranchesAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Branches.Where(b => b.Restaurant.TenantId == tenantId && b.IsActive);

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
            .Select(b => new PosBranchOption(b.BranchId, b.Name))
            .ToListAsync(ct);
    }

    // ------------------------------------------------------------------ POS menu

    public async Task<Result<(int BranchId, string BranchName, List<PosCategoryGroup> Categories)>> GetPosMenuAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        int branchId,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId && b.IsActive, ct);

        if (branch is null)
        {
            return Result<(int, string, List<PosCategoryGroup>)>.Failure("Branch not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(branchId))
        {
            return Result<(int, string, List<PosCategoryGroup>)>.Failure("You are not assigned to this branch.");
        }

        var categories = await _db.Categories
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId && !c.IsArchived)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new
            {
                c.CategoryId,
                c.Name,
                Items = c.Items
                    .Where(i => !i.IsArchived)
                    .OrderBy(i => i.DisplayOrder)
                    .ThenBy(i => i.Name)
                    .Select(i => new
                    {
                        i.MenuItemId,
                        i.Name,
                        i.Description,
                        i.Price,
                        i.IsAvailable,
                        Branch = i.BranchItems.FirstOrDefault(bi => bi.BranchId == branchId)
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        var groups = categories
            .Select(c => new PosCategoryGroup(
                c.CategoryId,
                c.Name,
                c.Items.Select(i => new PosMenuItemRow(
                        i.MenuItemId,
                        c.CategoryId,
                        c.Name,
                        i.Name,
                        i.Description,
                        i.Branch?.PriceOverride ?? i.Price,
                        i.IsAvailable && (i.Branch is null || i.Branch.IsAvailable)))
                    .ToList()))
            .Where(g => g.Items.Count > 0)
            .ToList();

        return Result<(int, string, List<PosCategoryGroup>)>.Success((branch.BranchId, branch.Name, groups));
    }

    public async Task<List<PosTableOption>> GetTablesAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        int branchId,
        CancellationToken ct = default)
    {
        if (allowedBranchIds is not null && !allowedBranchIds.Contains(branchId))
        {
            return [];
        }

        var tables = await _db.RestaurantTables
            .AsNoTracking()
            .Where(t => t.BranchId == branchId && t.Branch.Restaurant.TenantId == tenantId)
            .OrderBy(t => t.TableNumber)
            .Select(t => new
            {
                t.TableId,
                t.TableNumber,
                t.Capacity,
                t.IsActive,
                OpenOrders = t.Orders
                    .Where(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled)
                    .Select(o => o.OrderNumber)
                    .ToList()
            })
            .ToListAsync(ct);

        return tables
            .Where(t => t.IsActive)
            .Select(t => new PosTableOption(
                t.TableId,
                t.TableNumber,
                t.Capacity,
                t.OpenOrders.Count > 0,
                t.OpenOrders.Count > 0 ? $"#{t.OpenOrders[0]:0000}" : null))
            .ToList();
    }

    // ------------------------------------------------------------------ checkout

    public async Task<Result<CheckoutOutcome>> CheckoutAsync(
        int tenantId,
        Guid? userId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CheckoutRequest request,
        CancellationToken ct = default)
    {
        if (!Enum.TryParse<OrderType>(request.OrderType, ignoreCase: true, out var orderType))
        {
            return Result<CheckoutOutcome>.Failure("Choose dine-in, takeaway or delivery.");
        }

        PaymentMethod? paymentMethod = null;
        if (!string.IsNullOrWhiteSpace(request.PaymentMethod))
        {
            if (!Enum.TryParse<PaymentMethod>(request.PaymentMethod, ignoreCase: true, out var method))
            {
                return Result<CheckoutOutcome>.Failure("Choose cash, card or wallet.");
            }

            paymentMethod = method;
        }

        var lines = request.Lines
            .Where(l => l.Quantity > 0)
            .GroupBy(l => l.MenuItemId)
            .Select(g => new CheckoutLineRequest
            {
                MenuItemId = g.Key,
                Quantity = g.Sum(l => l.Quantity),
                Notes = g.Select(l => l.Notes).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            })
            .ToList();

        if (lines.Count == 0)
        {
            return Result<CheckoutOutcome>.Failure("Add at least one item before sending the order.");
        }

        if (lines.Any(l => l.Quantity > MaxQuantity))
        {
            return Result<CheckoutOutcome>.Failure($"A single line cannot be more than {MaxQuantity}.");
        }

        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == request.BranchId
                                      && b.Restaurant.TenantId == tenantId
                                      && b.IsActive, ct);

        if (branch is null)
        {
            return Result<CheckoutOutcome>.Failure("Branch not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(branch.BranchId))
        {
            return Result<CheckoutOutcome>.Failure("You are not assigned to this branch.");
        }

        RestaurantTable? table = null;

        if (orderType == OrderType.DineIn)
        {
            if (!request.TableId.HasValue)
            {
                return Result<CheckoutOutcome>.Failure("Choose a table for a dine-in order.");
            }

            table = await _db.RestaurantTables
                .FirstOrDefaultAsync(t => t.TableId == request.TableId.Value && t.BranchId == branch.BranchId, ct);

            if (table is null || !table.IsActive)
            {
                return Result<CheckoutOutcome>.Failure("Choose an active table of this branch.");
            }

            var tableBusy = await _db.Orders.AnyAsync(
                o => o.TableId == table.TableId
                     && o.Status != OrderStatus.Completed
                     && o.Status != OrderStatus.Cancelled, ct);

            if (tableBusy)
            {
                return Result<CheckoutOutcome>.Failure($"Table {table.TableNumber} already has an open order. Close it first.");
            }
        }

        if (orderType == OrderType.Delivery && string.IsNullOrWhiteSpace(request.DeliveryAddress))
        {
            return Result<CheckoutOutcome>.Failure("A delivery order needs an address.");
        }

        var itemIds = lines.Select(l => l.MenuItemId).ToList();

        var items = await _db.MenuItems
            .Include(i => i.Category)
            .Include(i => i.BranchItems)
            .Where(i => itemIds.Contains(i.MenuItemId) && i.Category.TenantId == tenantId)
            .ToListAsync(ct);

        if (items.Count != itemIds.Count)
        {
            return Result<CheckoutOutcome>.Failure("One of the items is no longer on the menu.");
        }

        var pricedLines = new List<(MenuItem Item, int Quantity, decimal UnitPrice, string? Notes)>();

        foreach (var line in lines)
        {
            var item = items.Single(i => i.MenuItemId == line.MenuItemId);

            if (item.IsArchived || item.Category.IsArchived)
            {
                return Result<CheckoutOutcome>.Failure($"\"{item.Name}\" is no longer on the menu.");
            }

            var branchRow = item.BranchItems.FirstOrDefault(bi => bi.BranchId == branch.BranchId);
            var available = item.IsAvailable && (branchRow is null || branchRow.IsAvailable);

            if (!available)
            {
                return Result<CheckoutOutcome>.Failure($"\"{item.Name}\" is sold out.");
            }

            var unitPrice = decimal.Round(branchRow?.PriceOverride ?? item.Price, 2);
            pricedLines.Add((item, line.Quantity, unitPrice, Normalize(line.Notes)));
        }

        var subTotal = pricedLines.Sum(l => l.Quantity * l.UnitPrice);

        if (request.DiscountAmount < 0 || request.DiscountAmount > MaxDiscount)
        {
            return Result<CheckoutOutcome>.Failure("Enter a discount between 0 and 100,000.");
        }

        var discount = decimal.Round(request.DiscountAmount, 2);

        if (discount > subTotal)
        {
            return Result<CheckoutOutcome>.Failure("The discount cannot be larger than the order total.");
        }

        var total = subTotal - discount;

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var nextNumber = (await _db.Orders
            .Where(o => o.BranchId == branch.BranchId)
            .Select(o => (int?)o.OrderNumber)
            .MaxAsync(ct) ?? 0) + 1;

        Customer? customer = null;
        var customerName = Normalize(request.CustomerName);
        var customerPhone = Normalize(request.CustomerPhone);

        if (customerName is not null || customerPhone is not null)
        {
            if (customerPhone is not null)
            {
                customer = await _db.Customers
                    .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Phone == customerPhone, ct);
            }

            if (customer is null)
            {
                customer = new Customer
                {
                    TenantId = tenantId,
                    Name = customerName ?? "Guest",
                    Phone = customerPhone
                };
                _db.Customers.Add(customer);
            }
            else if (customerName is not null)
            {
                customer.Name = customerName;
            }
        }

        var order = new Order
        {
            TenantId = tenantId,
            BranchId = branch.BranchId,
            TableId = table?.TableId,
            Customer = customer,
            OrderNumber = nextNumber,
            OrderType = orderType,
            Status = paymentMethod.HasValue ? OrderStatus.Completed : OrderStatus.Confirmed,
            SubTotal = subTotal,
            DiscountAmount = discount,
            TotalAmount = total,
            Notes = Normalize(request.Notes),
            CreatedByUserId = userId,
            Source = OrderSource.Pos,
            DeliveryAddress = orderType == OrderType.Delivery ? Normalize(request.DeliveryAddress) : null,
            CreatedAt = DateTime.UtcNow
        };

        foreach (var (item, quantity, unitPrice, notes) in pricedLines)
        {
            order.Items.Add(new OrderItem
            {
                MenuItemId = item.MenuItemId,
                MenuItemName = item.Name,
                Quantity = quantity,
                UnitPrice = unitPrice,
                Subtotal = decimal.Round(quantity * unitPrice, 2),
                Notes = notes
            });
        }

        if (paymentMethod.HasValue && userId.HasValue && total > 0)
        {
            order.Payments.Add(new Payment
            {
                Amount = total,
                PaymentMethod = paymentMethod.Value,
                PaymentStatus = PaymentStatus.Completed,
                PaidAt = DateTime.UtcNow,
                CreatedByUserId = userId.Value,
                CreatedAt = DateTime.UtcNow
            });
        }

        _db.Orders.Add(order);

        _activity.Track(tenantId, userId, "OrderPlaced", nameof(Order), null,
            $"Order #{nextNumber:0000} at \"{branch.Name}\" for {total:N2} EGP");

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var message = paymentMethod.HasValue
            ? $"Order #{order.OrderNumber:0000} charged {total:N2} EGP."
            : $"Order #{order.OrderNumber:0000} sent to the kitchen.";

        return Result<CheckoutOutcome>.Success(
            new CheckoutOutcome(order.OrderId, order.OrderNumber, total, paymentMethod.HasValue, message));
    }

    // ------------------------------------------------------------------ orders list

    public async Task<List<OrderListRow>> GetOrdersAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        OrderStatus? status = null,
        int? branchId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.TenantId == tenantId);

        if (fromUtc.HasValue)
        {
            query = query.Where(o => o.CreatedAt >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(o => o.CreatedAt < toUtc.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (branchId.HasValue)
        {
            query = query.Where(o => o.BranchId == branchId.Value);
        }

        if (allowedBranchIds is not null)
        {
            if (allowedBranchIds.Count == 0)
            {
                return [];
            }

            query = query.Where(o => allowedBranchIds.Contains(o.BranchId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().TrimStart('#');

            if (int.TryParse(term, out var number))
            {
                query = query.Where(o => o.OrderNumber == number);
            }
            else
            {
                var lowered = term.ToLower();
                query = query.Where(o => o.Customer != null && o.Customer.Name.ToLower().Contains(lowered));
            }
        }

        return await query
            .OrderByDescending(o => o.CreatedAt)
            .Take(200)
            .Select(o => new OrderListRow(
                o.OrderId,
                o.OrderNumber,
                o.Branch.Name,
                o.Table != null ? o.Table.TableNumber : null,
                o.Customer != null ? o.Customer.Name : null,
                o.OrderType,
                o.Status,
                o.TotalAmount,
                o.Items.Count,
                o.CreatedAt,
                o.CreatedByUser != null ? o.CreatedByUser.FullName : null,
                o.Payments.Any(p => p.PaymentStatus == PaymentStatus.Completed)))
            .ToListAsync(ct);
    }

    public async Task<OrderDetailRow?> GetOrderAsync(
        int tenantId,
        int orderId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Where(o => o.OrderId == orderId && o.TenantId == tenantId)
            .Select(o => new OrderDetailRow(
                o.OrderId,
                o.OrderNumber,
                o.BranchId,
                o.Branch.Name,
                o.Table != null ? o.Table.TableNumber : null,
                o.Customer != null ? o.Customer.Name : null,
                o.Customer != null ? o.Customer.Phone : null,
                o.OrderType,
                o.Status,
                o.SubTotal,
                o.DiscountAmount,
                o.TotalAmount,
                o.Notes,
                o.DeliveryAddress,
                o.CreatedAt,
                o.CreatedByUser != null ? o.CreatedByUser.FullName : null,
                o.Items
                    .OrderBy(i => i.OrderItemId)
                    .Select(i => new OrderItemRow(i.MenuItemName, i.Quantity, i.UnitPrice, i.Subtotal, i.Notes))
                    .ToList(),
                o.Payments
                    .OrderBy(p => p.PaymentId)
                    .Select(p => new PaymentRow(p.Amount, p.PaymentMethod, p.PaymentStatus, p.PaidAt))
                    .ToList()))
            .FirstOrDefaultAsync(ct);

        if (order is null)
        {
            return null;
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(order.BranchId))
        {
            return null;
        }

        return order;
    }

    // ------------------------------------------------------------------ kitchen

    public async Task<List<KitchenTicket>> GetKitchenBoardAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Orders
            .AsNoTracking()
            .Where(o => o.TenantId == tenantId && KitchenStatuses.Contains(o.Status));

        if (allowedBranchIds is not null)
        {
            if (allowedBranchIds.Count == 0)
            {
                return [];
            }

            query = query.Where(o => allowedBranchIds.Contains(o.BranchId));
        }

        return await query
            .OrderBy(o => o.CreatedAt)
            .Select(o => new KitchenTicket(
                o.OrderId,
                o.OrderNumber,
                o.BranchId,
                o.Branch.Name,
                o.Table != null ? o.Table.TableNumber : null,
                o.OrderType,
                o.Status,
                o.CreatedAt,
                o.Notes,
                o.Items
                    .OrderBy(i => i.OrderItemId)
                    .Select(i => new KitchenItem(i.MenuItemName, i.Quantity, i.Notes))
                    .ToList()))
            .ToListAsync(ct);
    }

    // ------------------------------------------------------------------ status

    public async Task<Result> ChangeStatusAsync(
        int tenantId,
        int orderId,
        Guid? userId,
        OrderStatus newStatus,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var order = await _db.Orders
            .FirstOrDefaultAsync(o => o.OrderId == orderId && o.TenantId == tenantId, ct);

        if (order is null)
        {
            return Result.Failure("Order not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(order.BranchId))
        {
            return Result.Failure("You are not assigned to this order's branch.");
        }

        if (order.Status == newStatus)
        {
            return Result.Success();
        }

        if (!Transitions.TryGetValue(order.Status, out var allowed) || !allowed.Contains(newStatus))
        {
            return Result.Failure($"An order cannot move from {order.Status} to {newStatus}.");
        }

        if (newStatus == OrderStatus.Completed)
        {
            return Result.Failure("Take a payment to close the order.");
        }

        order.Status = newStatus;

        _activity.Track(tenantId, userId, "OrderStatusChanged", nameof(Order), orderId.ToString(),
            $"Order #{order.OrderNumber:0000} moved to {newStatus}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> CancelAsync(
        int tenantId,
        int orderId,
        Guid? userId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var order = await _db.Orders
            .FirstOrDefaultAsync(o => o.OrderId == orderId && o.TenantId == tenantId, ct);

        if (order is null)
        {
            return Result.Failure("Order not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(order.BranchId))
        {
            return Result.Failure("You are not assigned to this order's branch.");
        }

        if (order.Status == OrderStatus.Cancelled)
        {
            return Result.Success();
        }

        if (order.Status == OrderStatus.Completed)
        {
            return Result.Failure("A completed order cannot be cancelled.");
        }

        var paid = await _db.Payments.AnyAsync(
            p => p.OrderId == orderId && p.PaymentStatus == PaymentStatus.Completed, ct);

        if (paid)
        {
            return Result.Failure("This order is already paid and cannot be cancelled.");
        }

        order.Status = OrderStatus.Cancelled;

        _activity.Track(tenantId, userId, "OrderCancelled", nameof(Order), orderId.ToString(),
            $"Order #{order.OrderNumber:0000} cancelled");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result<decimal>> TakePaymentAsync(
        int tenantId,
        int orderId,
        Guid? userId,
        PaymentMethod method,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        if (!userId.HasValue)
        {
            return Result<decimal>.Failure("Sign in again to take a payment.");
        }

        var order = await _db.Orders
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.OrderId == orderId && o.TenantId == tenantId, ct);

        if (order is null)
        {
            return Result<decimal>.Failure("Order not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(order.BranchId))
        {
            return Result<decimal>.Failure("You are not assigned to this order's branch.");
        }

        if (order.Status == OrderStatus.Cancelled)
        {
            return Result<decimal>.Failure("A cancelled order cannot be paid.");
        }

        if (order.Status == OrderStatus.Completed)
        {
            return Result<decimal>.Failure("This order is already closed.");
        }

        if (order.Payments.Any(p => p.PaymentStatus == PaymentStatus.Completed))
        {
            return Result<decimal>.Failure("This order already has a payment.");
        }

        if (order.TotalAmount <= 0)
        {
            return Result<decimal>.Failure("The order total is zero; nothing to charge.");
        }

        order.Payments.Add(new Payment
        {
            Amount = order.TotalAmount,
            PaymentMethod = method,
            PaymentStatus = PaymentStatus.Completed,
            PaidAt = DateTime.UtcNow,
            CreatedByUserId = userId.Value,
            CreatedAt = DateTime.UtcNow
        });

        order.Status = OrderStatus.Completed;

        _activity.Track(tenantId, userId, "OrderPaid", nameof(Order), orderId.ToString(),
            $"Order #{order.OrderNumber:0000} paid {order.TotalAmount:N2} EGP by {method}");
        await _db.SaveChangesAsync(ct);

        return Result<decimal>.Success(order.TotalAmount);
    }

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
