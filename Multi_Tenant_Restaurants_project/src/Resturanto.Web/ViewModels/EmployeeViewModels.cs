using System.ComponentModel.DataAnnotations;
using Resturanto.Business.Services;
using Resturanto.Data.Entities;

namespace Resturanto.Web.ViewModels;

public class EmployeeListViewModel
{
    public List<EmployeeRow> Employees { get; set; } = new();
    public EmployeePlanLimits Limits { get; set; } = default!;
}

public class EmployeeFormViewModel
{
    public int? MembershipId { get; set; }

    [Required(ErrorMessage = "Full name is required.")]
    [MaxLength(150)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [MaxLength(150)]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [MaxLength(30)]
    [Display(Name = "Phone")]
    public string? Phone { get; set; }

    [Display(Name = "Role")]
    public MembershipRole Role { get; set; } = MembershipRole.Cashier;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    public List<int> BranchIds { get; set; } = new();

    [Display(Name = "Initial password")]
    public string? Password { get; set; }

    public List<EmployeeBranchOption> Branches { get; set; } = new();
    public bool IsEdit => MembershipId.HasValue;
}

public class ResetPasswordViewModel
{
    public int MembershipId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a new password.")]
    [Display(Name = "New password")]
    public string? NewPassword { get; set; }

    [Required(ErrorMessage = "Repeat the new password.")]
    [Display(Name = "Repeat password")]
    public string? ConfirmPassword { get; set; }
}
