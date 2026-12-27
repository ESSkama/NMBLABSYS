using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
namespace NMHL.Models.ViewModels;

public class EditableStaffProfileViewModel
{
    [StringLength(50, MinimumLength = 2)]
    [RegularExpression(@"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$", ErrorMessage = "Use letters, spaces, apostrophes or hyphens.")]
    [Display(Name = "First Name")] public string? FirstName { get; set; }
    [StringLength(50, MinimumLength = 2)]
    [RegularExpression(@"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$", ErrorMessage = "Use letters, spaces, apostrophes or hyphens.")]
    [Display(Name = "Last Name")] public string? LastName { get; set; }
    [Required, EmailAddress, StringLength(50)]
    [Display(Name = "Email Address")] public string Email { get; set; } = "";
    [Required, RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Enter 10 digits starting with 0.")]
    [Display(Name = "Phone Number")] public string PhoneNumber { get; set; } = "";
    [StringLength(8), RegularExpression(@"^[A-Za-z0-9]+$", ErrorMessage = "Use letters and numbers only.")]
    [Display(Name = "HPCSA Number")] public string? HPCSANumber { get; set; }
    [StringLength(8), RegularExpression(@"^[A-Za-z0-9-]+$", ErrorMessage = "Use letters, numbers or hyphens only.")]
    [Display(Name = "Employee Number")] public string? EmployeeNumber { get; set; }
    [ValidateNever] public bool ShowName { get; set; }
    [ValidateNever] public bool ShowHpcsa { get; set; }
    // When true the HPCSA number is displayed but cannot be edited (doctors).
    [ValidateNever] public bool HpcsaReadOnly { get; set; }
    [ValidateNever] public bool ShowEmployee { get; set; }
    [ValidateNever] public string DashboardController { get; set; } = "Manager";
}