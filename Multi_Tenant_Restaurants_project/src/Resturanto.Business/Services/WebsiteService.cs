using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record WebsiteSettingsDto(
    int RestaurantId,
    string RestaurantName,
    string? Description,
    string Slug,
    bool IsPublished,
    string PrimaryColor,
    string SecondaryColor,
    string? AboutText,
    string? ContactInfo,
    string? Phone,
    string? FacebookUrl,
    string? InstagramUrl,
    string? WhatsAppNumber,
    string? HeroImageUrl,
    int ActiveBranchCount);

public class UpdateWebsiteSettingsRequest
{
    public string RestaurantName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Slug { get; set; } = string.Empty;
    public bool IsPublished { get; set; }
    public string PrimaryColor { get; set; } = "#111315";
    public string SecondaryColor { get; set; } = "#F4F1E8";
    public string? AboutText { get; set; }
    public string? ContactInfo { get; set; }
    public string? Phone { get; set; }
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? HeroImageUrl { get; set; }
}

public record PublicBranchDto(int BranchId, string Name, string? Address, string? Phone);

public record PublicMenuItemDto(
    int MenuItemId,
    string Name,
    string? Description,
    decimal Price,
    string? Image,
    bool IsAvailable);

public record PublicCategoryDto(
    int CategoryId,
    string Name,
    string? Description,
    IReadOnlyList<PublicMenuItemDto> Items);

public record PublicSiteDto(
    int RestaurantId,
    string RestaurantName,
    string? Description,
    string Slug,
    string PrimaryColor,
    string SecondaryColor,
    string? AboutText,
    string? ContactInfo,
    string? Phone,
    string? FacebookUrl,
    string? InstagramUrl,
    string? WhatsAppNumber,
    string? HeroImageUrl,
    int SelectedBranchId,
    string SelectedBranchName,
    IReadOnlyList<PublicBranchDto> Branches,
    IReadOnlyList<PublicCategoryDto> Categories);

public class PublicOrderLineInput
{
    public int MenuItemId { get; set; }
    public int Quantity { get; set; }
}

public class PublicOrderRequest
{
    public int BranchId { get; set; }
    public string OrderType { get; set; } = "Takeaway";
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string? DeliveryAddress { get; set; }
    public string? Notes { get; set; }
    public List<PublicOrderLineInput> Lines { get; set; } = new();
}

public record PublicOrderConfirmationDto(
    int OrderId,
    int OrderNumber,
    string RestaurantName,
    string BranchName,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    string CustomerName,
    DateTime CreatedAt,
    IReadOnlyList<OrderItemRow> Items);

/// <summary>
/// Manages each restaurant's public website settings, branding, and anonymous web ordering.
/// </summary>
public partial class WebsiteService
{
    private const int MaxQuantity = 99;
    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public WebsiteService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugRegex();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColorRegex();

    // ------------------------------------------------------------------ tenant settings

    public async Task<WebsiteSettingsDto?> GetSettingsAsync(int tenantId, CancellationToken ct = default)
    {
        return await _db.Restaurants
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId)
            .Select(r => new WebsiteSettingsDto(
                r.RestaurantId,
                r.Name,
                r.Description,
                r.Website != null ? r.Website.Slug : r.Tenant.Slug,
                r.Website != null && r.Website.IsPublished,
                r.Setting != null ? r.Setting.PrimaryColor : "#111315",
                r.Setting != null ? r.Setting.SecondaryColor : "#F4F1E8",
                r.Setting != null ? r.Setting.AboutText : null,
                r.Setting != null ? r.Setting.ContactInfo : null,
                r.Setting != null ? r.Setting.Phone : null,
                r.Setting != null ? r.Setting.FacebookUrl : null,
                r.Setting != null ? r.Setting.InstagramUrl : null,
                r.Setting != null ? r.Setting.WhatsAppNumber : null,
                r.Setting != null ? r.Setting.HeroImageUrl : null,
                r.Branches.Count(b => b.IsActive)))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Result> UpdateSettingsAsync(
        int tenantId,
        Guid? userId,
        UpdateWebsiteSettingsRequest request,
        CancellationToken ct = default)
    {
        var restaurantName = (request.RestaurantName ?? string.Empty).Trim();
        if (restaurantName.Length == 0 || restaurantName.Length > 150)
        {
            return Result.Failure("Restaurant name is required and must be 150 characters or fewer.");
        }

        var slug = (request.Slug ?? string.Empty).Trim().ToLowerInvariant();
        if (slug.Length < 2 || slug.Length > 80 || !SlugRegex().IsMatch(slug))
        {
            return Result.Failure("Public URL slug must be 2–80 characters using lowercase letters, numbers, and hyphens only.");
        }

        var primaryColor = (request.PrimaryColor ?? string.Empty).Trim();
        var secondaryColor = (request.SecondaryColor ?? string.Empty).Trim();
        if (!HexColorRegex().IsMatch(primaryColor) || !HexColorRegex().IsMatch(secondaryColor))
        {
            return Result.Failure("Colors must be valid 6-digit hex codes like #111315.");
        }

        if (!IsSafeWebUrl(request.FacebookUrl) || !IsSafeWebUrl(request.InstagramUrl))
        {
            return Result.Failure("Social links must use a valid https:// or http:// address.");
        }

        var restaurant = await _db.Restaurants
            .Include(r => r.Website)
            .Include(r => r.Setting)
            .FirstOrDefaultAsync(r => r.TenantId == tenantId, ct);

        if (restaurant is null)
        {
            return Result.Failure("This account has no restaurant yet.");
        }

        var slugTaken = await _db.RestaurantWebsites.AnyAsync(
            w => w.RestaurantId != restaurant.RestaurantId && w.Slug.ToLower() == slug, ct);

        if (slugTaken)
        {
            return Result.Failure("This public URL slug is already used by another restaurant.");
        }

        var nameDuplicate = await _db.Restaurants.AnyAsync(
            r => r.TenantId == tenantId && r.RestaurantId != restaurant.RestaurantId && r.Name.ToLower() == restaurantName.ToLower(), ct);

        if (nameDuplicate)
        {
            return Result.Failure("Another restaurant in your account already uses this name.");
        }

        restaurant.Name = restaurantName;
        restaurant.Description = Normalize(request.Description, 1000);

        if (restaurant.Website is null)
        {
            restaurant.Website = new RestaurantWebsite
            {
                RestaurantId = restaurant.RestaurantId,
                Slug = slug,
                IsPublished = request.IsPublished
            };
            _db.RestaurantWebsites.Add(restaurant.Website);
        }
        else
        {
            restaurant.Website.Slug = slug;
            restaurant.Website.IsPublished = request.IsPublished;
        }

        if (restaurant.Setting is null)
        {
            restaurant.Setting = new RestaurantSetting
            {
                RestaurantId = restaurant.RestaurantId,
                PrimaryColor = primaryColor.ToUpperInvariant(),
                SecondaryColor = secondaryColor.ToUpperInvariant(),
                AboutText = Normalize(request.AboutText, 2000),
                ContactInfo = Normalize(request.ContactInfo, 500),
                Phone = Normalize(request.Phone, 40),
                FacebookUrl = Normalize(request.FacebookUrl, 300),
                InstagramUrl = Normalize(request.InstagramUrl, 300),
                WhatsAppNumber = Normalize(request.WhatsAppNumber, 40),
                HeroImageUrl = Normalize(request.HeroImageUrl, 300)
            };
            _db.RestaurantSettings.Add(restaurant.Setting);
        }
        else
        {
            restaurant.Setting.PrimaryColor = primaryColor.ToUpperInvariant();
            restaurant.Setting.SecondaryColor = secondaryColor.ToUpperInvariant();
            restaurant.Setting.AboutText = Normalize(request.AboutText, 2000);
            restaurant.Setting.ContactInfo = Normalize(request.ContactInfo, 500);
            restaurant.Setting.Phone = Normalize(request.Phone, 40);
            restaurant.Setting.FacebookUrl = Normalize(request.FacebookUrl, 300);
            restaurant.Setting.InstagramUrl = Normalize(request.InstagramUrl, 300);
            restaurant.Setting.WhatsAppNumber = Normalize(request.WhatsAppNumber, 40);
            restaurant.Setting.HeroImageUrl = Normalize(request.HeroImageUrl, 300) ?? restaurant.Setting.HeroImageUrl;
        }

        _activity.Track(
            tenantId,
            userId,
            request.IsPublished ? "WebsitePublished" : "WebsiteUpdated",
            nameof(RestaurantWebsite),
            restaurant.RestaurantId.ToString(),
            $"Public page \"/r/{slug}\" updated ({(request.IsPublished ? "published" : "draft")})");

        await _db.SaveChangesAsync(ct);
        return Result.Success();
    }

    // ------------------------------------------------------------------ public site

    public async Task<PublicSiteDto?> GetPublicSiteAsync(
        string slug,
        int? branchId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();

        var site = await _db.RestaurantWebsites
            .AsNoTracking()
            .Where(w => w.Slug.ToLower() == normalizedSlug
                        && w.IsPublished
                        && w.Restaurant.IsActive
                        && w.Restaurant.Tenant.IsActive)
            .Select(w => new
            {
                w.RestaurantId,
                w.Slug,
                w.Restaurant.Name,
                w.Restaurant.Description,
                PrimaryColor = w.Restaurant.Setting != null ? w.Restaurant.Setting.PrimaryColor : "#111315",
                SecondaryColor = w.Restaurant.Setting != null ? w.Restaurant.Setting.SecondaryColor : "#F4F1E8",
                AboutText = w.Restaurant.Setting != null ? w.Restaurant.Setting.AboutText : null,
                ContactInfo = w.Restaurant.Setting != null ? w.Restaurant.Setting.ContactInfo : null,
                Phone = w.Restaurant.Setting != null ? w.Restaurant.Setting.Phone : null,
                FacebookUrl = w.Restaurant.Setting != null ? w.Restaurant.Setting.FacebookUrl : null,
                InstagramUrl = w.Restaurant.Setting != null ? w.Restaurant.Setting.InstagramUrl : null,
                WhatsAppNumber = w.Restaurant.Setting != null ? w.Restaurant.Setting.WhatsAppNumber : null,
                HeroImageUrl = w.Restaurant.Setting != null ? w.Restaurant.Setting.HeroImageUrl : null,
                Branches = w.Restaurant.Branches
                    .Where(b => b.IsActive)
                    .OrderBy(b => b.Name)
                    .Select(b => new PublicBranchDto(b.BranchId, b.Name, b.Address, b.Phone))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (site is null || site.Branches.Count == 0)
        {
            return null;
        }

        var selectedBranch = branchId.HasValue
            ? site.Branches.FirstOrDefault(b => b.BranchId == branchId.Value) ?? site.Branches[0]
            : site.Branches[0];

        var rawCategories = await _db.Categories
            .AsNoTracking()
            .Where(c => c.RestaurantId == site.RestaurantId && !c.IsArchived)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new
            {
                c.CategoryId,
                c.Name,
                c.Description,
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
                        i.Image,
                        Branch = i.BranchItems.FirstOrDefault(bi => bi.BranchId == selectedBranch.BranchId)
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        var categories = rawCategories
            .Select(c => new PublicCategoryDto(
                c.CategoryId,
                c.Name,
                c.Description,
                c.Items.Select(i => new PublicMenuItemDto(
                        i.MenuItemId,
                        i.Name,
                        i.Description,
                        i.Branch?.PriceOverride ?? i.Price,
                        i.Image,
                        i.IsAvailable && (i.Branch is null || i.Branch.IsAvailable)))
                    .ToList()))
            .Where(c => c.Items.Count > 0)
            .ToList();

        return new PublicSiteDto(
            site.RestaurantId,
            site.Name,
            site.Description,
            site.Slug,
            site.PrimaryColor,
            site.SecondaryColor,
            site.AboutText,
            site.ContactInfo,
            site.Phone,
            site.FacebookUrl,
            site.InstagramUrl,
            site.WhatsAppNumber,
            site.HeroImageUrl,
            selectedBranch.BranchId,
            selectedBranch.Name,
            site.Branches,
            categories);
    }

    public async Task<Result<(int OrderId, int OrderNumber)>> PlacePublicOrderAsync(
        string slug,
        PublicOrderRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return Result<(int, int)>.Failure("Restaurant page not found.");
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var website = await _db.RestaurantWebsites
            .Include(w => w.Restaurant)
                .ThenInclude(r => r.Tenant)
            .FirstOrDefaultAsync(w => w.Slug.ToLower() == normalizedSlug
                                      && w.IsPublished
                                      && w.Restaurant.IsActive
                                      && w.Restaurant.Tenant.IsActive, ct);

        if (website is null)
        {
            return Result<(int, int)>.Failure("This restaurant page is not currently accepting orders.");
        }

        if (!Enum.TryParse<OrderType>(request.OrderType, ignoreCase: true, out var orderType)
            || orderType is not (OrderType.Takeaway or OrderType.Delivery))
        {
            return Result<(int, int)>.Failure("Choose takeaway or delivery.");
        }

        var customerName = Normalize(request.CustomerName, 150);
        var customerPhone = Normalize(request.CustomerPhone, 30);
        if (customerName is null)
        {
            return Result<(int, int)>.Failure("Your name is required.");
        }

        if (customerPhone is null)
        {
            return Result<(int, int)>.Failure("Your phone number is required.");
        }

        var deliveryAddress = orderType == OrderType.Delivery ? Normalize(request.DeliveryAddress, 300) : null;
        if (orderType == OrderType.Delivery && deliveryAddress is null)
        {
            return Result<(int, int)>.Failure("Delivery address is required for delivery orders.");
        }

        var lines = request.Lines
            .Where(l => l.Quantity > 0)
            .GroupBy(l => l.MenuItemId)
            .Select(g => new PublicOrderLineInput
            {
                MenuItemId = g.Key,
                Quantity = g.Sum(l => l.Quantity)
            })
            .ToList();

        if (lines.Count == 0)
        {
            return Result<(int, int)>.Failure("Add at least one item to your order.");
        }

        if (lines.Any(l => l.Quantity > MaxQuantity))
        {
            return Result<(int, int)>.Failure($"Maximum quantity per item is {MaxQuantity}.");
        }

        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == request.BranchId
                                      && b.RestaurantId == website.RestaurantId
                                      && b.IsActive, ct);

        if (branch is null)
        {
            return Result<(int, int)>.Failure("Choose an active branch of this restaurant.");
        }

        var tenantId = website.Restaurant.TenantId;
        var itemIds = lines.Select(l => l.MenuItemId).ToList();

        var items = await _db.MenuItems
            .Include(i => i.Category)
            .Include(i => i.BranchItems)
            .Where(i => itemIds.Contains(i.MenuItemId) && i.Category.RestaurantId == website.RestaurantId)
            .ToListAsync(ct);

        if (items.Count != itemIds.Count)
        {
            return Result<(int, int)>.Failure("One of the selected items is no longer available.");
        }

        var pricedLines = new List<(MenuItem Item, int Quantity, decimal UnitPrice)>();
        foreach (var line in lines)
        {
            var item = items.Single(i => i.MenuItemId == line.MenuItemId);
            if (item.IsArchived || item.Category.IsArchived)
            {
                return Result<(int, int)>.Failure($"\"{item.Name}\" is no longer on the menu.");
            }

            var branchRow = item.BranchItems.FirstOrDefault(bi => bi.BranchId == branch.BranchId);
            var available = item.IsAvailable && (branchRow is null || branchRow.IsAvailable);
            if (!available)
            {
                return Result<(int, int)>.Failure($"\"{item.Name}\" is currently sold out at {branch.Name}.");
            }

            var unitPrice = decimal.Round(branchRow?.PriceOverride ?? item.Price, 2);
            pricedLines.Add((item, line.Quantity, unitPrice));
        }

        var subTotal = pricedLines.Sum(l => l.Quantity * l.UnitPrice);

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var nextNumber = (await _db.Orders
            .Where(o => o.BranchId == branch.BranchId)
            .Select(o => (int?)o.OrderNumber)
            .MaxAsync(ct) ?? 0) + 1;

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Phone == customerPhone, ct);

        if (customer is null)
        {
            customer = new Customer
            {
                TenantId = tenantId,
                Name = customerName,
                Phone = customerPhone
            };
            _db.Customers.Add(customer);
        }
        else
        {
            customer.Name = customerName;
        }

        var order = new Order
        {
            TenantId = tenantId,
            BranchId = branch.BranchId,
            Customer = customer,
            OrderNumber = nextNumber,
            OrderType = orderType,
            Status = OrderStatus.Pending,
            SubTotal = subTotal,
            DiscountAmount = 0m,
            TotalAmount = subTotal,
            Notes = Normalize(request.Notes, 500),
            CreatedByUserId = null,
            Source = OrderSource.Web,
            DeliveryAddress = deliveryAddress,
            CreatedAt = DateTime.UtcNow
        };

        foreach (var (item, quantity, unitPrice) in pricedLines)
        {
            order.Items.Add(new OrderItem
            {
                MenuItemId = item.MenuItemId,
                MenuItemName = item.Name,
                Quantity = quantity,
                UnitPrice = unitPrice,
                Subtotal = decimal.Round(quantity * unitPrice, 2)
            });
        }

        _db.Orders.Add(order);
        _activity.Track(tenantId, null, "PublicOrderPlaced", nameof(Order), null,
            $"Web order #{nextNumber:0000} at \"{branch.Name}\" for {subTotal:N2} EGP");

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Result<(int, int)>.Success((order.OrderId, order.OrderNumber));
    }

    public async Task<PublicOrderConfirmationDto?> GetPublicOrderConfirmationAsync(
        string slug,
        int orderId,
        int orderNumber,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();

        return await _db.Orders
            .AsNoTracking()
            .Where(o => o.OrderId == orderId
                        && o.OrderNumber == orderNumber
                        && o.Source == OrderSource.Web
                        && o.Branch.Restaurant.Website != null
                        && o.Branch.Restaurant.Website.Slug.ToLower() == normalizedSlug)
            .Select(o => new PublicOrderConfirmationDto(
                o.OrderId,
                o.OrderNumber,
                o.Branch.Restaurant.Name,
                o.Branch.Name,
                o.OrderType,
                o.Status,
                o.TotalAmount,
                o.Customer != null ? o.Customer.Name : "Guest",
                o.CreatedAt,
                o.Items
                    .OrderBy(i => i.OrderItemId)
                    .Select(i => new OrderItemRow(i.MenuItemName, i.Quantity, i.UnitPrice, i.Subtotal, i.Notes))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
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

    private static bool IsSafeWebUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }
}
