using Microsoft.EntityFrameworkCore;
using Resturanto.Business.Results;
using Resturanto.Data;
using Resturanto.Data.Entities;

namespace Resturanto.Business.Services;

public record CategoryRow(
    int CategoryId,
    string Name,
    string? Description,
    int DisplayOrder,
    bool IsArchived,
    int ItemCount);

public record MenuItemRow(
    int MenuItemId,
    string Name,
    string? Description,
    decimal Price,
    int CategoryId,
    string CategoryName,
    bool IsAvailable,
    bool IsArchived,
    string? Image,
    int OrderCount);

public record MenuCategoryOption(int CategoryId, string Name);

public record BranchMenuOption(int BranchId, string Name, bool IsActive);

public record BranchMenuItemRow(
    int MenuItemId,
    string ItemName,
    string CategoryName,
    decimal BasePrice,
    bool BaseAvailable,
    decimal? PriceOverride,
    bool BranchAvailable)
{
    public decimal EffectivePrice => PriceOverride ?? BasePrice;
    public bool EffectiveAvailable => BaseAvailable && BranchAvailable;
}

/// <summary>
/// The menu of one restaurant: categories and items.
/// A category belongs to a restaurant; an item belongs to a category.
/// Ownership is checked by joining back to the tenant on every call.
/// </summary>
public class MenuService
{
    private const decimal MaxPrice = 1_000_000m;

    private readonly AppDbContext _db;
    private readonly ActivityLogger _activity;

    public MenuService(AppDbContext db, ActivityLogger activity)
    {
        _db = db;
        _activity = activity;
    }

    // ---------------------------------------------------------------- categories

    public async Task<List<CategoryRow>> GetCategoriesAsync(
        int tenantId,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var query = _db.Categories.Where(c => c.TenantId == tenantId);

        if (!includeArchived)
        {
            query = query.Where(c => !c.IsArchived);
        }

        return await query
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new CategoryRow(
                c.CategoryId,
                c.Name,
                c.Description,
                c.DisplayOrder,
                c.IsArchived,
                c.Items.Count(i => !i.IsArchived)))
            .ToListAsync(ct);
    }

    public async Task<List<MenuCategoryOption>> GetCategoryOptionsAsync(int tenantId, CancellationToken ct = default)
    {
        return await _db.Categories
            .Where(c => c.TenantId == tenantId && !c.IsArchived)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new MenuCategoryOption(c.CategoryId, c.Name))
            .ToListAsync(ct);
    }

    public async Task<Result<int>> CreateCategoryAsync(
        int tenantId,
        Guid? userId,
        string name,
        string? description,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            return Result<int>.Failure("Category name is required.");
        }

        if (name.Length > 100)
        {
            return Result<int>.Failure("Category name must be 100 characters or fewer.");
        }

        var restaurant = await _db.Restaurants.FirstOrDefaultAsync(r => r.TenantId == tenantId, ct);
        if (restaurant is null)
        {
            return Result<int>.Failure("This account has no restaurant yet.");
        }

        var duplicate = await _db.Categories.AnyAsync(
            c => c.TenantId == tenantId && !c.IsArchived && c.Name.ToLower() == name.ToLower(), ct);

        if (duplicate)
        {
            return Result<int>.Failure("A category with this name already exists.");
        }

        var nextOrder = await _db.Categories
            .Where(c => c.TenantId == tenantId)
            .Select(c => (int?)c.DisplayOrder)
            .MaxAsync(ct) ?? 0;

        var category = new Category
        {
            TenantId = tenantId,
            RestaurantId = restaurant.RestaurantId,
            Name = name,
            Description = Trim(description),
            DisplayOrder = nextOrder + 1
        };

        _db.Categories.Add(category);

        _activity.Track(tenantId, userId, "CategoryCreated", nameof(Category), null,
            $"Menu category \"{name}\" created");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(category.CategoryId);
    }

    public async Task<Result> UpdateCategoryAsync(
        int tenantId,
        int categoryId,
        Guid? userId,
        string name,
        string? description,
        CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            return Result.Failure("Category name is required.");
        }

        var category = await _db.Categories
            .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.TenantId == tenantId, ct);

        if (category is null)
        {
            return Result.Failure("Category not found.");
        }

        var duplicate = await _db.Categories.AnyAsync(
            c => c.TenantId == tenantId
                 && c.CategoryId != categoryId
                 && !c.IsArchived
                 && c.Name.ToLower() == name.ToLower(), ct);

        if (duplicate)
        {
            return Result.Failure("Another category already uses this name.");
        }

        category.Name = name;
        category.Description = Trim(description);

        _activity.Track(tenantId, userId, "CategoryUpdated", nameof(Category), categoryId.ToString(),
            $"Menu category renamed to \"{name}\"");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    /// <summary>Archiving a category also archives its items so the POS cannot sell them.</summary>
    public async Task<Result> SetCategoryArchivedAsync(
        int tenantId,
        int categoryId,
        Guid? userId,
        bool archived,
        CancellationToken ct = default)
    {
        var category = await _db.Categories
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.TenantId == tenantId, ct);

        if (category is null)
        {
            return Result.Failure("Category not found.");
        }

        category.IsArchived = archived;
        foreach (var item in category.Items)
        {
            item.IsArchived = archived;
            if (archived)
            {
                item.IsAvailable = false;
            }
        }

        _activity.Track(tenantId, userId,
            archived ? "CategoryArchived" : "CategoryRestored",
            nameof(Category), categoryId.ToString(),
            $"Menu category \"{category.Name}\" {(archived ? "archived" : "restored")}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> DeleteCategoryAsync(
        int tenantId,
        int categoryId,
        Guid? userId,
        CancellationToken ct = default)
    {
        var category = await _db.Categories
            .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.TenantId == tenantId, ct);

        if (category is null)
        {
            return Result.Failure("Category not found.");
        }

        if (await _db.MenuItems.AnyAsync(i => i.CategoryId == categoryId, ct))
        {
            return Result.Failure("Move or delete the items in this category first.");
        }

        _db.Categories.Remove(category);

        _activity.Track(tenantId, userId, "CategoryDeleted", nameof(Category), categoryId.ToString(),
            $"Menu category \"{category.Name}\" deleted");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    // --------------------------------------------------------------------- items

    public async Task<List<MenuItemRow>> GetItemsAsync(
        int tenantId,
        int? categoryId = null,
        string? search = null,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var query = _db.MenuItems.Where(i => i.Category.TenantId == tenantId);

        if (categoryId.HasValue)
        {
            query = query.Where(i => i.CategoryId == categoryId.Value);
        }

        if (!includeArchived)
        {
            query = query.Where(i => !i.IsArchived && !i.Category.IsArchived);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(i => i.Name.ToLower().Contains(term));
        }

        return await query
            .OrderBy(i => i.Category.DisplayOrder)
            .ThenBy(i => i.DisplayOrder)
            .ThenBy(i => i.Name)
            .Select(i => new MenuItemRow(
                i.MenuItemId,
                i.Name,
                i.Description,
                i.Price,
                i.CategoryId,
                i.Category.Name,
                i.IsAvailable,
                i.IsArchived,
                i.Image,
                i.OrderItems.Count))
            .ToListAsync(ct);
    }

    public async Task<MenuItem?> GetItemAsync(int tenantId, int menuItemId, CancellationToken ct = default)
    {
        return await _db.MenuItems
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.MenuItemId == menuItemId && i.Category.TenantId == tenantId, ct);
    }

    public async Task<Result<int>> CreateItemAsync(
        int tenantId,
        Guid? userId,
        int categoryId,
        string name,
        string? description,
        decimal price,
        CancellationToken ct = default,
        string? image = null)
    {
        name = (name ?? string.Empty).Trim();

        var validation = ValidateItem(name, price);
        if (validation is not null)
        {
            return Result<int>.Failure(validation);
        }

        var category = await _db.Categories
            .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.TenantId == tenantId, ct);

        if (category is null)
        {
            return Result<int>.Failure("Choose a category that belongs to your menu.");
        }

        if (category.IsArchived)
        {
            return Result<int>.Failure("This category is archived. Restore it before adding items.");
        }

        var nextOrder = await _db.MenuItems
            .Where(i => i.CategoryId == categoryId)
            .Select(i => (int?)i.DisplayOrder)
            .MaxAsync(ct) ?? 0;

        var item = new MenuItem
        {
            CategoryId = categoryId,
            Name = name,
            Description = Trim(description),
            Price = decimal.Round(price, 2),
            Image = image,
            DisplayOrder = nextOrder + 1,
            IsAvailable = true
        };

        _db.MenuItems.Add(item);

        _activity.Track(tenantId, userId, "MenuItemCreated", nameof(MenuItem), null,
            $"Menu item \"{name}\" added to \"{category.Name}\"");
        await _db.SaveChangesAsync(ct);

        return Result<int>.Success(item.MenuItemId);
    }

    public async Task<Result> UpdateItemAsync(
        int tenantId,
        int menuItemId,
        Guid? userId,
        int categoryId,
        string name,
        string? description,
        decimal price,
        CancellationToken ct = default,
        string? image = null)
    {
        name = (name ?? string.Empty).Trim();

        var validation = ValidateItem(name, price);
        if (validation is not null)
        {
            return Result.Failure(validation);
        }

        var item = await _db.MenuItems
            .FirstOrDefaultAsync(i => i.MenuItemId == menuItemId && i.Category.TenantId == tenantId, ct);

        if (item is null)
        {
            return Result.Failure("Menu item not found.");
        }

        var category = await _db.Categories
            .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.TenantId == tenantId, ct);

        if (category is null)
        {
            return Result.Failure("Choose a category that belongs to your menu.");
        }

        item.CategoryId = categoryId;
        item.Name = name;
        item.Description = Trim(description);
        item.Price = decimal.Round(price, 2);
        if (!string.IsNullOrWhiteSpace(image))
        {
            item.Image = image;
        }

        _activity.Track(tenantId, userId, "MenuItemUpdated", nameof(MenuItem), menuItemId.ToString(),
            $"Menu item \"{name}\" updated");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> SetItemAvailabilityAsync(
        int tenantId,
        int menuItemId,
        Guid? userId,
        bool isAvailable,
        CancellationToken ct = default)
    {
        var item = await _db.MenuItems
            .FirstOrDefaultAsync(i => i.MenuItemId == menuItemId && i.Category.TenantId == tenantId, ct);

        if (item is null)
        {
            return Result.Failure("Menu item not found.");
        }

        item.IsAvailable = isAvailable;

        _activity.Track(tenantId, userId,
            isAvailable ? "MenuItemAvailable" : "MenuItemSoldOut",
            nameof(MenuItem), menuItemId.ToString(),
            $"Menu item \"{item.Name}\" marked {(isAvailable ? "available" : "sold out")}");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    public async Task<Result> DeleteItemAsync(
        int tenantId,
        int menuItemId,
        Guid? userId,
        CancellationToken ct = default)
    {
        var item = await _db.MenuItems
            .FirstOrDefaultAsync(i => i.MenuItemId == menuItemId && i.Category.TenantId == tenantId, ct);

        if (item is null)
        {
            return Result.Failure("Menu item not found.");
        }

        if (await _db.OrderItems.AnyAsync(oi => oi.MenuItemId == menuItemId, ct))
        {
            return Result.Failure("This item appears in past orders and must be kept for history. Mark it unavailable instead.");
        }

        _db.BranchMenuItems.RemoveRange(_db.BranchMenuItems.Where(bi => bi.MenuItemId == menuItemId));
        _db.MenuItems.Remove(item);

        _activity.Track(tenantId, userId, "MenuItemDeleted", nameof(MenuItem), menuItemId.ToString(),
            $"Menu item \"{item.Name}\" deleted");
        await _db.SaveChangesAsync(ct);

        return Result.Success();
    }

    // ------------------------------------------------------------- branch overrides

    public async Task<List<BranchMenuOption>> GetBranchOptionsAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        CancellationToken ct = default)
    {
        var query = _db.Branches
            .AsNoTracking()
            .Where(b => b.Restaurant.TenantId == tenantId);

        if (allowedBranchIds is not null)
        {
            if (allowedBranchIds.Count == 0)
            {
                return [];
            }

            query = query.Where(b => allowedBranchIds.Contains(b.BranchId));
        }

        return await query
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new BranchMenuOption(b.BranchId, b.Name, b.IsActive))
            .ToListAsync(ct);
    }

    public async Task<Result<(int BranchId, string BranchName, List<BranchMenuItemRow> Items)>> GetBranchMenuAsync(
        int tenantId,
        IReadOnlyCollection<int>? allowedBranchIds,
        int branchId,
        int? categoryId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result<(int, string, List<BranchMenuItemRow>)>.Failure("Branch not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(branchId))
        {
            return Result<(int, string, List<BranchMenuItemRow>)>.Failure("You are not assigned to this branch.");
        }

        var query = _db.MenuItems
            .AsNoTracking()
            .Where(i => i.Category.TenantId == tenantId && !i.IsArchived && !i.Category.IsArchived);

        if (categoryId.HasValue)
        {
            query = query.Where(i => i.CategoryId == categoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(i => i.Name.ToLower().Contains(term));
        }

        var rows = await query
            .OrderBy(i => i.Category.DisplayOrder)
            .ThenBy(i => i.DisplayOrder)
            .ThenBy(i => i.Name)
            .Select(i => new
            {
                i.MenuItemId,
                i.Name,
                CategoryName = i.Category.Name,
                i.Price,
                i.IsAvailable,
                Override = i.BranchItems
                    .Where(bi => bi.BranchId == branchId)
                    .Select(bi => new { bi.PriceOverride, bi.IsAvailable })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var items = rows
            .Select(r => new BranchMenuItemRow(
                r.MenuItemId,
                r.Name,
                r.CategoryName,
                r.Price,
                r.IsAvailable,
                r.Override?.PriceOverride,
                r.Override is null || r.Override.IsAvailable))
            .ToList();

        return Result<(int, string, List<BranchMenuItemRow>)>.Success((branch.BranchId, branch.Name, items));
    }

    public async Task<Result> SaveBranchMenuItemAsync(
        int tenantId,
        Guid? userId,
        IReadOnlyCollection<int>? allowedBranchIds,
        int branchId,
        int menuItemId,
        decimal? priceOverride,
        bool isAvailable,
        CancellationToken ct = default)
    {
        var branch = await _db.Branches
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.Restaurant.TenantId == tenantId, ct);

        if (branch is null)
        {
            return Result.Failure("Branch not found.");
        }

        if (allowedBranchIds is not null && !allowedBranchIds.Contains(branchId))
        {
            return Result.Failure("You are not assigned to this branch.");
        }

        var item = await _db.MenuItems
            .Include(i => i.Category)
            .FirstOrDefaultAsync(i => i.MenuItemId == menuItemId && i.Category.TenantId == tenantId, ct);

        if (item is null || item.IsArchived || item.Category.IsArchived)
        {
            return Result.Failure("Menu item not found.");
        }

        decimal? roundedOverride = null;
        if (priceOverride.HasValue)
        {
            if (priceOverride.Value < 0)
            {
                return Result.Failure("Branch price cannot be negative.");
            }

            if (priceOverride.Value > MaxPrice)
            {
                return Result.Failure("Branch price looks too high. Check the number.");
            }

            roundedOverride = decimal.Round(priceOverride.Value, 2);
        }

        var existing = await _db.BranchMenuItems
            .FirstOrDefaultAsync(bi => bi.BranchId == branchId && bi.MenuItemId == menuItemId, ct);

        if (roundedOverride is null && isAvailable)
        {
            if (existing is not null)
            {
                _db.BranchMenuItems.Remove(existing);
            }
        }
        else if (existing is null)
        {
            _db.BranchMenuItems.Add(new BranchMenuItem
            {
                BranchId = branchId,
                MenuItemId = menuItemId,
                PriceOverride = roundedOverride,
                IsAvailable = isAvailable
            });
        }
        else
        {
            existing.PriceOverride = roundedOverride;
            existing.IsAvailable = isAvailable;
        }

        var summary = roundedOverride.HasValue
            ? $"{roundedOverride.Value:N2} EGP"
            : "base price";
        _activity.Track(
            tenantId,
            userId,
            "BranchMenuItemUpdated",
            nameof(BranchMenuItem),
            $"{branchId}:{menuItemId}",
            $"\"{item.Name}\" in \"{branch.Name}\" set to {summary} ({(isAvailable ? "available" : "sold out")})");

        await _db.SaveChangesAsync(ct);
        return Result.Success();
    }

    // ------------------------------------------------------------------- helpers

    private static string? ValidateItem(string name, decimal price)
    {
        if (name.Length == 0)
        {
            return "Item name is required.";
        }

        if (name.Length > 150)
        {
            return "Item name must be 150 characters or fewer.";
        }

        if (price < 0)
        {
            return "Price cannot be negative.";
        }

        if (price > MaxPrice)
        {
            return "Price looks too high. Check the number.";
        }

        return null;
    }

    private static string? Trim(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}