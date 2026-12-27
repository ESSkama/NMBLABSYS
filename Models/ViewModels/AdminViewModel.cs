using NMHL.Models;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    public class AdminDashboardViewModel
    {
        // Total Counts
        public int TotalConditions { get; set; }
        public int TotalAllergies { get; set; }
        public int TotalMedications { get; set; }
        public int TotalPatients { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalTechnicians { get; set; }
        public int TotalTestRequests { get; set; }
        public int TotalCategories { get; set; }
        public int TotalSuburbs { get; set; }

        // Monthly Stats
        public int NewConditionsThisMonth { get; set; }
        public int NewAllergiesThisMonth { get; set; }
        public int NewMedicationsThisMonth { get; set; }
        public int NewPatientsThisMonth { get; set; }

        // Lists
        public List<CategoryCountViewModel> CategoryCounts { get; set; }
        public List<RecentActivityViewModel> RecentActivities { get; set; }
    }

    public class CategoryCountViewModel
    {
        public string CategoryName { get; set; }
        public int Count { get; set; }
        public string Icon { get; set; }
        public string Color { get; set; }
        public string CategoryType { get; set; }  // "Condition", "Allergy", "Medication"
    }

    public class RecentActivityViewModel
    {
        public string Activity { get; set; }
        public string EntityType { get; set; }
        public string EntityName { get; set; }
        public DateTime Timestamp { get; set; }
        public string User { get; set; }
    }

    // ============================================
    // CONDITIONS
    // ============================================
    public class ConditionListViewModel
    {
        public int Id { get; set; }
        public string ConditionName { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }
        public bool IsChronic { get; set; }
        public bool IsActive { get; set; }
        public int PatientCount { get; set; }
        public DateTime CreatedDate { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string UpdatedBy { get; set; }
    }

    public class CreateConditionViewModel
    {
        public int ConditionId { get; set; }

        [Required(ErrorMessage = "Condition name is required")]
        [Display(Name = "Condition Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string ConditionName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryConditionId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        [Display(Name = "Chronic Condition")]
        public bool IsChronic { get; set; }

        // For dropdown
        public List<CategoryCondition> AvailableCategories { get; set; } = new();
    }
    public class EditConditionViewModel
    {
        public int ConditionId { get; set; }

        [Required(ErrorMessage = "Condition name is required")]
        [Display(Name = "Condition Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string ConditionName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryConditionId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        [Display(Name = "Chronic Condition")]
        public bool IsChronic { get; set; }

        [Display(Name = "Is Active")]
        public bool IsActive { get; set; } = true;

        public List<CategoryCondition> AvailableCategories { get; set; } = new();
    }

    // ============================================
    // ALLERGIES
    // ============================================
    public class AllergyListViewModel
    {
        public int Id { get; set; }
        public string AllergyName { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }

        //Reference data: what this allergen typically causes
        public string? CommonReactions { get; set; }

        public bool IsActive { get; set; }
        public int PatientCount { get; set; }
        public DateTime CreatedDate { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string UpdatedBy { get; set; }
    }
    public class CreateAllergyViewModel
    {
        public int AllergyId { get; set; }

        [Required(ErrorMessage = "Allergy name is required")]
        [Display(Name = "Allergy Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string AllergyName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryAllergyId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        //Reference data: what this allergen typically causes
        [Display(Name = "Common Reactions")]
        [MaxLength(500)]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Common reactions must contain letters and start with an uppercase letter when provided.")]
        public string? CommonReactions { get; set; }

        public List<CategoryAllergy> AvailableCategories { get; set; } = new();
    }

    public class EditAllergyViewModel
    {
        public int AllergyId { get; set; }

        [Required(ErrorMessage = "Allergy name is required")]
        [Display(Name = "Allergy Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string AllergyName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryAllergyId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        // Reference data: what this allergen typically causes
        [Display(Name = "Common Reactions")]
        [MaxLength(500)]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Common reactions must contain letters and start with an uppercase letter when provided.")]
        public string? CommonReactions { get; set; }

        [Display(Name = "Is Active")]
        public bool IsActive { get; set; } = true;

        public List<CategoryAllergy> AvailableCategories { get; set; } = new();
    }

    // ============================================
    // MEDICATION
    // ============================================
    public class MedicationListViewModel
    {
        public int Id { get; set; }
        public string MedicationName { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }
        public string DosageForm { get; set; }
        public string Strength { get; set; }
        public string Frequency { get; set; }
        public string Timing { get; set; }

        //Reference data: known side effects of this drug
        public string? CommonSideEffects { get; set; }

        public bool IsActive { get; set; }
        public int PatientCount { get; set; }
        public DateTime CreatedDate { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string UpdatedBy { get; set; }
    }
    public class CreateMedicationViewModel
    {
        public int MedicationId { get; set; }

        [Required(ErrorMessage = "Medication name is required")]
        [Display(Name = "Medication Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string MedicationName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryMedicationId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Dosage form is required.")]
        [Display(Name = "Dosage Form")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("form", ErrorMessage = "Select one of the available dosage form options.")]
        public string? DosageForm { get; set; }

        [Required(ErrorMessage = "Strength is required.")]
        [Display(Name = "Strength")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("strength", ErrorMessage = "Use a positive amount and recognised units, e.g. 500 mg, 10 mg/5 mL or 5%.")]
        public string? Strength { get; set; }

        [Required(ErrorMessage = "Frequency is required.")]
        [Display(Name = "Frequency")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("frequency", ErrorMessage = "Select one of the available frequency options.")]
        public string? Frequency { get; set; }

        [Required(ErrorMessage = "Timing is required.")]
        [Display(Name = "Timing")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("timing", ErrorMessage = "Select one of the available timing options.")]
        public string? Timing { get; set; }

        //Reference data: known side effects of this drug
        [Display(Name = "Common Side Effects")]
        [MaxLength(500)]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Common side effects must contain letters and start with an uppercase letter when provided.")]
        public string? CommonSideEffects { get; set; }

        public List<CategoryMedication> AvailableCategories { get; set; } = new();
    }

    public class EditMedicationViewModel
    {
        public int MedicationId { get; set; }

        [Required(ErrorMessage = "Medication name is required")]
        [Display(Name = "Medication Name")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Use a name containing letters; numbers and common name punctuation are allowed. The first letter must be uppercase.")]
        public string MedicationName { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryMedicationId { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [Display(Name = "Description")]
        [MaxLength(500)]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Dosage form is required.")]
        [Display(Name = "Dosage Form")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("form", ErrorMessage = "Select one of the available dosage form options.")]
        public string? DosageForm { get; set; }

        [Required(ErrorMessage = "Strength is required.")]
        [Display(Name = "Strength")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("strength", ErrorMessage = "Use a positive amount and recognised units, e.g. 500 mg, 10 mg/5 mL or 5%.")]
        public string? Strength { get; set; }

        [Required(ErrorMessage = "Frequency is required.")]
        [Display(Name = "Frequency")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("frequency", ErrorMessage = "Select one of the available frequency options.")]
        public string? Frequency { get; set; }

        [Required(ErrorMessage = "Timing is required.")]
        [Display(Name = "Timing")]
        [MaxLength(100)]
        [NMHL.Validation.AdminField("timing", ErrorMessage = "Select one of the available timing options.")]
        public string? Timing { get; set; }

        // Reference data: known side effects of this drug
        [Display(Name = "Common Side Effects")]
        [MaxLength(500)]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Common side effects must contain letters and start with an uppercase letter when provided.")]
        public string? CommonSideEffects { get; set; }

        [Display(Name = "Is Active")]
        public bool IsActive { get; set; } = true;

        public List<CategoryMedication> AvailableCategories { get; set; } = new();
    }

    // ============================================
    // ADMIN PROFILE
    // ============================================
    public class AdminProfileViewModel
    {
        [Required(ErrorMessage = "Name is required.")]
        [StringLength(100)]
        [RegularExpression(@"^[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ '’\-]*$", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for the name.")]
        [Display(Name = "Name")]
        [NMHL.Validation.AdminField("capital", ErrorMessage = "The first letter must be uppercase.")]
        public string FirstName { get; set; } = "";

        [Required(ErrorMessage = "Surname is required.")]
        [StringLength(100)]
        [RegularExpression(@"^[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ '’\-]*$", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for the surname.")]
        [Display(Name = "Surname")]
        [NMHL.Validation.AdminField("capital", ErrorMessage = "The first letter must be uppercase.")]
        public string LastName { get; set; } = "";

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [StringLength(256)]
        [Display(Name = "Email Address")]
        public string Email { get; set; }

        [Display(Name = "Username")]
        public string UserName { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [Display(Name = "Phone Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Phone number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Phone number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        [Display(Name = "Email Confirmed")]
        public bool IsEmailConfirmed { get; set; }
    }
}