using System.ComponentModel.DataAnnotations;
using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class MenuIndexViewModel
{
    public List<MenuItemRow> Items { get; set; } = new();
    public List<MenuCategoryOption> Categories { get; set; } = new();
    public int? CategoryId { get; set; }
    public string? Search { get; set; }
    public bool HasCategories => Categories.Count > 0;
}

public class MenuItemFormViewModel
{
    public int? MenuItemId { get; set; }

    [Required(ErrorMessage = "Choose a category.")]
    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")]
    [Display(Name = "Category")]
    public int CategoryId { get; set; }

    [Required(ErrorMessage = "Item name is required.")]
    [MaxLength(150)]
    [Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    [Display(Name = "Description")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Price is required.")]
    [Range(0, 1000000, ErrorMessage = "Enter a price between 0 and 1,000,000.")]
    [Display(Name = "Price (EGP)")]
    public decimal Price { get; set; }

    [Display(Name = "Dish photo")]
    public IFormFile? ImageUpload { get; set; }

    public string? CurrentImage { get; set; }

    public List<MenuCategoryOption> Categories { get; set; } = new();
    public bool IsEdit => MenuItemId.HasValue;
}

public class MenuCategoriesViewModel
{
    public List<CategoryRow> Categories { get; set; } = new();
    public bool ShowArchived { get; set; }
}

public class BranchMenuViewModel
{
    public List<BranchMenuOption> Branches { get; set; } = new();
    public List<MenuCategoryOption> Categories { get; set; } = new();
    public List<BranchMenuItemRow> Items { get; set; } = new();
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public int? CategoryId { get; set; }
    public string? Search { get; set; }
    public bool HasBranches => Branches.Count > 0;
}