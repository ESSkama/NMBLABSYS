using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Doctor
    {
        //PK
        public int DoctorId { get; set; }

        //Properties
        [Required(ErrorMessage = "First name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "First name must be between 2 and 50 characters.")]
        [RegularExpression(
            @"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$",
            ErrorMessage =
                "First name may only contain letters, spaces, apostrophes and hyphens.")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "Last name must be between 2 and 50 characters.")]
        [RegularExpression(
            @"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$",
            ErrorMessage =
                "Last name may only contain letters, spaces, apostrophes and hyphens.")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }


        [Required(ErrorMessage = "HPCSA number is required.")]
        [StringLength(50,
            ErrorMessage = "HPCSA number cannot exceed 50 characters.")]
        [RegularExpression(
            @"^HPCSA-\d+$",
            ErrorMessage =
                "HPCSA number must be in format HPCSA-12345.")]
        [Display(Name = "HPCSA Number")]
        public string HPCSANumber { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Phone Number is required.")]
        [StringLength(10, MinimumLength = 10,
           ErrorMessage = "Phone Number must contain exactly 10 digits.")]
        [RegularExpression(
           @"^0[0-9]{9}$",
           ErrorMessage =
               "Phone Number must contain exactly 10 digits and start with 0.")]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; }

        // Link to Identity User
        public string IdentityUserId { get; set; }
        // ADDED: Navigation property to the doctor's ASP.NET Core Identity account.
        public IdentityUser IdentityUser { get; set; }

        //public string Specialization { get; set; }  
        public DateTime CreatedDate { get; set; }
        public string CreatedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Attribute is used to ensure the doctor changes password at 1st login
        public bool MustChangePassword { get; set; } = true;

        // Navigation Properties
        public ICollection<TestRequest> TestRequests { get; set; }

        // Patients whose accounts were originally created by this doctor.
        public ICollection<Patient> CreatedPatients { get; set; } = new List<Patient>();

        public ICollection<TestRequestAccess> AccessGrants { get; set; }
        //consent audit records involving this doctor 
        public ICollection<ConsentLog> ConsentLogs { get; set; }
        public ICollection<Notification> Notifications { get; set; }
    }
}