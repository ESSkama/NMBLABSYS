using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    public class TechnicianProfileViewModel
    {
        public string EmployeeNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, MinimumLength = 2)]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [Display(Name = "Email Address")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Phone number is required.")]
        [RegularExpression(@"^0[0-9]{9}$",
            ErrorMessage = "Phone number must be 10 digits and start with 0.")]
        [Display(Name = "Phone Number")]
        public string ContactNumber { get; set; } = string.Empty;

        public bool EmailConfirmed { get; set; }

        public bool PhoneNumberConfirmed { get; set; }

        public IList<string> Roles { get; set; } = new List<string>();

        public bool TwoFactorEnabled { get; set; }

        public int AccessFailedCount { get; set; }

        public DateTime? LastLogin { get; set; }
    }
}