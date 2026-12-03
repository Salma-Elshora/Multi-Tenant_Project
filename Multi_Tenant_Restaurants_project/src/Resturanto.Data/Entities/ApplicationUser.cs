using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace Resturanto.Data.Entities;

/// <summary>
/// The platform user. We do not use Identity roles: a user's role always belongs
/// to a tenant, so it lives on <see cref="Membership"/> instead.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? ProfileImageUrl { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Owner of the Resturanto platform itself. Has no tenant membership.</summary>
    public bool IsPlatformAdmin { get; set; }

    public DateTime CreatedAt { get; set; }

    public ICollection<Membership> Memberships { get; set; } = new List<Membership>();
}
