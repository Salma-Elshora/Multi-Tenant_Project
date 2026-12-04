using System.ComponentModel.DataAnnotations;

namespace Resturanto.Data.Entities;


public class RestaurantWebsite
{
    public int WebsiteId { get; set; }
    public int RestaurantId { get; set; }
    public Restaurant Restaurant { get; set; } = null!;

    [MaxLength(80)]
    public string Slug { get; set; } = string.Empty;
    public bool IsPublished { get; set; }
}


public class RestaurantSetting
{
    public int SettingId { get; set; }
    public int RestaurantId { get; set; }
    public Restaurant Restaurant { get; set; } = null!;

    [MaxLength(7)]
    public string PrimaryColor { get; set; } = "#111315";

    [MaxLength(7)]
    public string SecondaryColor { get; set; } = "#F4F1E8";

    [MaxLength(2000)]
    public string? AboutText { get; set; }

    [MaxLength(500)]
    public string? ContactInfo { get; set; }

    [MaxLength(40)]
    public string? Phone { get; set; }

    [MaxLength(300)]
    public string? FacebookUrl { get; set; }

    [MaxLength(300)]
    public string? InstagramUrl { get; set; }

    [MaxLength(40)]
    public string? WhatsAppNumber { get; set; }

    [MaxLength(300)]
    public string? HeroImageUrl { get; set; }
}
