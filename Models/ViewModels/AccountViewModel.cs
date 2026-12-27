using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // PATIENT REGISTRATION (Self-registration)
    // ============================================
    public class PatientRegisterViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Please select a province.")]
        [Display(Name = "Province")]
        public int ProvinceId { get; set; }

        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        [MaxLength(50)]
        [NMHL.Validation.PatientProfileField("name", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for your name.")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        [MaxLength(50)]
        [NMHL.Validation.PatientProfileField("name", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for your name.")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email Address")]
        [MaxLength(50)]
        public string Email { get; set; }

        [Required(ErrorMessage = "Password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        [StringLength(100, ErrorMessage = "Password must be at least {2} characters long.", MinimumLength = 8)]
        public string Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm Password")]
        [Compare("Password", ErrorMessage = "Passwords do not match")]
        public string ConfirmPassword { get; set; }

        [Required(ErrorMessage = "ID Number is required")]
        [Display(Name = "South African ID Number")]
        [StringLength(13, MinimumLength = 13, ErrorMessage = "ID Number must be exactly 13 digits")]
        [RegularExpression(@"^[0-9]{13}$", ErrorMessage = "ID Number must contain only digits")]
        public string IDNumber { get; set; }

        [Display(Name = "Date of Birth")]
        public DateOnly DOB { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [Display(Name = "Phone Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Phone number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Phone number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "Address Line 1 is required")]
        [Display(Name = "Address Line 1")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("street", ErrorMessage = "Enter a street address containing letters or numbers, without control characters.")]
        public string AddressLine1 { get; set; }

        [Display(Name = "Address Line 2 (Optional)")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("street", ErrorMessage = "Enter a street address containing letters or numbers, without control characters.")]
        public string? AddressLine2 { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a suburb")]
        [Display(Name = "Suburb")]
        public int SuburbId { get; set; }

        [Display(Name = "Postal Code")]
        public string PostalCode { get; set; }

        public string ProvinceName { get; set; } = string.Empty;
        public string CityName { get; set; } = string.Empty;

        [Range(1, int.MaxValue, ErrorMessage = "Please select a city or town")]
        [Display(Name = "City / Town")]
        public int CityId { get; set; }
    }

    // ============================================
    // ADD PATIENT (Doctor Only)
    // ============================================
    public class AddPatientViewModel
    {
        [Required]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required]
        [EmailAddress]
        [Display(Name = "Email (Username)")]
        public string Email { get; set; }

        [Required]
        [Display(Name = "ID Number")]
        [MaxLength(13)]
        [MinLength(13)]
        public string IDNumber { get; set; }

        // Date of Birth - Auto-populated from ID Number (hidden/readonly in view)
        [Display(Name = "Date of Birth")]
        [DataType(DataType.Date)]
        public DateOnly DOB { get; set; }

        [Required]
        [Display(Name = "Phone Number")]
        public string PhoneNumber { get; set; }

        // Address Fields
        [Display(Name = "Street Address")]
        public string StreetAddress { get; set; }

        [Display(Name = "Suburb")]
        public string Suburb { get; set; }

        [Display(Name = "Postal Code")]
        public string PostalCode { get; set; }

        [Display(Name = "City")]
        public string City { get; set; } = "Gqeberha";

        [Display(Name = "Province")]
        public string Province { get; set; } = string.Empty;

        [Display(Name = "Country")]
        public string Country { get; set; } = "South Africa";
    }

    // ============================================
    // ADD DOCTOR (Manager Only)
    // ============================================
    // ============================================
    // ADD DOCTOR (Manager Only)
    // ============================================
    public class AddDoctorViewModel
    {
        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "HPCSA number is required")]
        [Display(Name = "HPCSA Number")]
        public string HPCSANumber { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Contact number is required")]
        [Display(Name = "Contact Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Contact number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Contact number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        // ✅ ADD THIS
        public string GeneratedPassword { get; set; }
    }

    // ============================================
    // ADD TECHNICIAN (Manager Only)
    // ============================================
    // ============================================
    // ADD TECHNICIAN (Manager Only)
    // ============================================
    public class AddTechnicianViewModel
    {
        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "ID number is required")]
        [Display(Name = "SA ID Number")]
        public string IDNumber { get; set; }

        [Required(ErrorMessage = "Employee number is required")]
        [Display(Name = "Employee Number")]
        public string EmployeeNumber { get; set; }

        [Required(ErrorMessage = "Contact number is required")]
        [Display(Name = "Contact Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Contact number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Contact number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        // ✅ NO [Required] - Optional
        [Display(Name = "Assigned Test Types")]
        public List<int> SelectedTestTypeIds { get; set; }

        public string GeneratedPassword { get; set; }
    }

    // ============================================
    // LOGIN
    // ============================================
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; }

        [Display(Name = "Remember me")]
        public bool RememberMe { get; set; }
    }

    // ============================================
    // FIRST LOGIN CHANGE PASSWORD
    // ============================================
    public class FirstLoginChangePasswordViewModel
    {
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Current password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "Current Password (Temporary)")]
        public string CurrentPassword { get; set; }

        [Required(ErrorMessage = "New password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "New Password")]
        [StringLength(100, ErrorMessage = "The {0} must be at least {2} characters long.", MinimumLength = 8)]
        [RegularExpression(@"^(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{8,}$",
            ErrorMessage = "Password must contain at least 8 characters, one uppercase, one number, and one special character")]
        public string NewPassword { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm New Password")]
        [Compare("NewPassword", ErrorMessage = "The password and confirmation password do not match.")]
        public string ConfirmNewPassword { get; set; }
    }
    // ============================================
    // FORGOT PASSWORD
    // ============================================
    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }
    }

    // ============================================
    // RESET PASSWORD
    // ============================================
    public class ResetPasswordViewModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; }

        [Required]
        public string Token { get; set; }

        [Required(ErrorMessage = "Password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "New Password")]
        [StringLength(100, ErrorMessage = "The {0} must be at least {2} characters long.", MinimumLength = 8)]
        [RegularExpression(@"^(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{8,}$",
            ErrorMessage = "Password must contain at least 8 characters, one uppercase, one number, and one special character")]
        public string Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm Password")]
        [Compare("Password", ErrorMessage = "The password and confirmation password do not match.")]
        public string ConfirmPassword { get; set; }
    }

    // ============================================
    // CHANGE PASSWORD
    // ============================================
    public class ChangePasswordViewModel
    {
        [Required(ErrorMessage = "Current password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "Current Password")]
        public string CurrentPassword { get; set; }

        [Required(ErrorMessage = "New password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "New Password")]
        [StringLength(100, ErrorMessage = "The {0} must be at least {2} characters long.", MinimumLength = 8)]
        [RegularExpression(@"^(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{8,}$",
            ErrorMessage = "Password must contain at least 8 characters, one uppercase, one number, and one special character")]
        public string NewPassword { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm New Password")]
        [Compare("NewPassword", ErrorMessage = "The password and confirmation password do not match.")]
        public string ConfirmNewPassword { get; set; }
    }

    // ============================================
    // CHANGE USERNAME
    // ============================================
    public class ChangeUsernameViewModel
    {
        [Required(ErrorMessage = "Current email is required")]
        [EmailAddress]
        [Display(Name = "Current Email")]
        public string CurrentEmail { get; set; }

        [Required(ErrorMessage = "New email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "New Email")]
        public string NewEmail { get; set; }

        [Required(ErrorMessage = "Password is required")]
        [DataType(DataType.Password)]
        [Display(Name = "Current Password")]
        public string Password { get; set; }
    }
    // ============================================
    // DOCTOR CREATED VIEWMODEL
    // ============================================
    // ============================================
    // DOCTOR DASHBOARD VIEWMODEL
    // ============================================
    //public class DoctorDashboardViewModel
    //{
    //    public string DoctorName { get; set; }
    //    public int MyPatients { get; set; }
    //    public int MyTestRequests { get; set; }
    //    public int PendingResults { get; set; }
    //    public int CompletedResults { get; set; }
    //}
}
// ============================================
// DOCTOR CREATED VIEWMODEL
// ============================================
public class DoctorCreatedViewModel
{
    public int DoctorId { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
    public string Email { get; set; }
    public string HPCSANumber { get; set; }
    public string TempPassword { get; set; }
    public bool EmailSent { get; set; }
    public string EmailError { get; set; }
}

//// ============================================
//// TECHNICIAN DASHBOARD VIEWMODEL
//// ============================================
//public class TechnicianDashboardViewModel
//{
//    public string TechnicianName { get; set; }
//    //public int AssignedTests { get; set; }
//    //public int CompletedTests { get; set; }
//}
// ============================================
// TECHNICIAN CREATED VIEWMODEL
// ============================================
public class TechnicianCreatedViewModel
{
    public int TechnicianId { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
    public string Email { get; set; }
    public string IDNumber { get; set; }
    public string EmployeeNumber { get; set; }
    public string TempPassword { get; set; }
    public bool EmailSent { get; set; }
    public string EmailError { get; set; }
}
