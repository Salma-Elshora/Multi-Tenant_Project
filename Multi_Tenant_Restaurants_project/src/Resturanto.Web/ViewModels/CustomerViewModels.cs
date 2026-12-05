using System.ComponentModel.DataAnnotations;
using Resturanto.Business.Services;

namespace Resturanto.Web.ViewModels;

public class CustomerListViewModel
{
    public List<CustomerRow> Customers { get; set; } = new();
    public string? Search { get; set; }
}

public class CustomerDetailsViewModel
{
    public CustomerDetailDto Customer { get; set; } = default!;
}

public class CustomerFormViewModel
{
    public int? CustomerId { get; set; }

    [Required(ErrorMessage = "Customer name is required.")]
    [MaxLength(150)]
    [Display(Name = "Full name")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    [Display(Name = "Phone")]
    public string? Phone { get; set; }

    [MaxLength(150)]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    public bool IsEdit => CustomerId.HasValue;
}