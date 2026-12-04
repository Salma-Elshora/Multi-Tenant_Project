using System.ComponentModel.DataAnnotations;
using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class WebsiteSettingsViewModel
{
    [Required(ErrorMessage = "Restaurant name is required.")]
    [MaxLength(150)]
    [Display(Name = "Restaurant name")]
    public string RestaurantName { get; set; } = string.Empty;

    [MaxLength(1000)]
    [Display(Name = "Tagline / description")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Public URL slug is required.")]
    [MaxLength(80)]
    [RegularExpression("^[a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*$", ErrorMessage = "Use letters, numbers, and hyphens only.")]
    [Display(Name = "Public URL slug")]
    public string Slug { get; set; } = string.Empty;

    [Display(Name = "Publish public page")]
    public bool IsPublished { get; set; }

    [Required]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "Enter a 6-digit hex color like #111315.")]
    [Display(Name = "Primary color")]
    public string PrimaryColor { get; set; } = "#111315";

    [Required]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "Enter a 6-digit hex color like #F4F1E8.")]
    [Display(Name = "Accent / background color")]
    public string SecondaryColor { get; set; } = "#F4F1E8";

    [MaxLength(2000)]
    [Display(Name = "About us")]
    public string? AboutText { get; set; }

    [MaxLength(500)]
    [Display(Name = "Contact info")]
    public string? ContactInfo { get; set; }

    [MaxLength(40)]
    [Display(Name = "Phone number")]
    public string? Phone { get; set; }

    [MaxLength(300)]
    [Url]
    [Display(Name = "Facebook link")]
    public string? FacebookUrl { get; set; }

    [MaxLength(300)]
    [Url]
    [Display(Name = "Instagram link")]
    public string? InstagramUrl { get; set; }

    [MaxLength(40)]
    [Display(Name = "WhatsApp number")]
    public string? WhatsAppNumber { get; set; }

    [Display(Name = "Hero image")]
    public IFormFile? HeroImageUpload { get; set; }

    public string? CurrentHeroImageUrl { get; set; }

    public int ActiveBranchCount { get; set; }
}

public class PublicSiteViewModel
{
    public PublicSiteDto Site { get; set; } = default!;
    public PublicOrderFormModel OrderForm { get; set; } = new();
    public string? ErrorMessage { get; set; }
}

public class PublicOrderFormModel
{
    public int BranchId { get; set; }
    public string OrderType { get; set; } = "Takeaway";

    [Required(ErrorMessage = "Your name is required.")]
    [MaxLength(150)]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Your phone number is required.")]
    [MaxLength(30)]
    public string CustomerPhone { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? DeliveryAddress { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public List<PublicOrderLineInput> Lines { get; set; } = new();
}

public class PublicOrderConfirmationViewModel
{
    public string Slug { get; set; } = string.Empty;
    public PublicOrderConfirmationDto Order { get; set; } = default!;
}
