using NMHL.Models;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // PATIENT DASHBOARD
    // ============================================
    public class PatientDashboardViewModel
    {
        public Patient Patient { get; set; }
        public int ConditionCount { get; set; }
        public int AllergyCount { get; set; }
        public int MedicationCount { get; set; }
        public int TestRequestCount { get; set; }
        public int ActiveConditions { get; set; }
        public int ActiveAllergies { get; set; }
        public int ActiveMedications { get; set; }
        public int PendingTestRequests { get; set; }
        public List<PatientConditionViewModel> RecentConditions { get; set; }
        public List<PatientAllergyViewModel> RecentAllergies { get; set; }
        public List<PatientMedicationViewModel> CurrentMedications { get; set; }
        public List<PatientTestRequestViewModel> RecentTestRequests { get; set; }
    }

    // ============================================
    // PATIENT MEDICAL HISTORY
    // ============================================
    public class PatientMedicalHistoryViewModel
    {
        public Patient Patient { get; set; }
        public int ConditionCount { get; set; }
        public int AllergyCount { get; set; }
        public int MedicationCount { get; set; }
        public int ActiveConditions { get; set; }
        public int ActiveAllergies { get; set; }
        public int ActiveMedications { get; set; }
        public List<PatientConditionViewModel> Conditions { get; set; }
        public List<PatientAllergyViewModel> Allergies { get; set; }
        public List<PatientMedicationViewModel> Medications { get; set; }
        public Dictionary<string, List<PatientConditionViewModel>> ConditionsByCategory { get; set; }
        public Dictionary<string, List<PatientAllergyViewModel>> AllergiesByCategory { get; set; }
        public Dictionary<string, List<PatientMedicationViewModel>> MedicationsByCategory { get; set; }
        public int TotalConditions { get; set; }
        public int TotalAllergies { get; set; }
        public int TotalMedications { get; set; }
    }

    // ============================================
    // PATIENT CONDITION
    // ============================================
    public class PatientConditionViewModel
    {
        public bool CanEditOriginal { get; set; }
        public List<DoctorClinicalEventViewModel> History { get; set; } = new();

        public int PatientConditionId { get; set; }
        public int PatientId { get; set; }
        public int ConditionId { get; set; }
        public string ConditionName { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public DateTime DiagnosisDate { get; set; }
        public bool IsActive { get; set; }
        public string DiagnosedBy { get; set; }
        public string? Notes { get; set; }

        public string DiagnosisDateFormatted => DiagnosisDate.ToString("dd MMM yyyy");
        public string Status => IsActive ? "Active" : "Discontinued";
        public string StatusColor => IsActive ? "success" : "secondary";
        public string StatusIcon => IsActive ? "fa-check-circle" : "fa-circle";
    }

    // ============================================
    // ADD 
    // ============================================
    public class AddPatientConditionViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Please select a category first.")]
        [Display(Name = "Category")]
        public int CategoryConditionId { get; set; }

        public int PatientId { get; set; }

        [Required(ErrorMessage = "Please select a condition")]
        [Display(Name = "Condition")]
        public int ConditionId { get; set; }

        [Required(ErrorMessage = "Diagnosis date is required")]
        [Display(Name = "Diagnosis Date")]
        [DataType(DataType.Date)]
        public DateTime DiagnosisDate { get; set; } = DateTime.Now;

        [Display(Name = "Diagnosed By")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? DiagnosedBy { get; set; }
        [Display(Name = "Description")]
        public string? Description { get; set; }
        public List<Condition>? AvailableConditions { get; set; }
    }

    // ============================================
    // EDIT 
    // ============================================
    public class EditPatientConditionViewModel
    {
        [Range(1, int.MaxValue)]
        public int ConditionId { get; set; }

        public int PatientConditionId { get; set; }
        public int PatientId { get; set; }

        public string ConditionName { get; set; }
        public string? Description { get; set; }
        public DateTime? DiagnosisDate { get; set; }
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? DiagnosedBy { get; set; }

        [Display(Name = "Still Active")]
        public bool IsActive { get; set; } = true;
    }

    // ============================================
    // PATIENT ALLERGY
    // ============================================
    public class PatientAllergyViewModel
    {
        public bool CanEditOriginal { get; set; }
        public List<DoctorClinicalEventViewModel> History { get; set; } = new();

        public int PatientAllergyId { get; set; }
        public int PatientId { get; set; }
        public int AllergyId { get; set; }
        public string AllergyName { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        [EnumDataType(typeof(AllergySeverity), ErrorMessage = "Choose a valid allergy severity.")]
        public AllergySeverity Severity { get; set; }
        public string ReactionDescription { get; set; }
        public DateTime? FirstReactionDate { get; set; }
        public bool IsActive { get; set; }
        public string DiagnosedBy { get; set; }

        public string SeverityDisplay => Severity.ToString();

        public string SeverityColor => Severity switch
        {
            AllergySeverity.Severe => "danger",
            AllergySeverity.Moderate => "warning",
            AllergySeverity.Mild => "success",
            _ => "secondary"
        };

        public string Status => IsActive ? "Active" : "Deactivated";
        public string StatusColor => IsActive ? "success" : "secondary";
    }

    public class AddPatientAllergyViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Please select a category first.")]
        [Display(Name = "Category")]
        public int CategoryAllergyId { get; set; }

        public int PatientId { get; set; }

        [Required(ErrorMessage = "Please select an allergy")]
        [Display(Name = "Allergy")]
        public int AllergyId { get; set; }

        [Required(ErrorMessage = "Severity is required")]
        [Display(Name = "Severity")]
        [EnumDataType(typeof(AllergySeverity), ErrorMessage = "Choose a valid allergy severity.")]
        public AllergySeverity Severity { get; set; }

        [Display(Name = "Reaction Description")]
        [MaxLength(500)]
        public string? ReactionDescription { get; set; }

        [Display(Name = "First Reaction Date")]
        [DataType(DataType.Date)]
        public DateTime? FirstReactionDate { get; set; }

        [Display(Name = "Diagnosed By")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? DiagnosedBy { get; set; }

        // For dropdown
        public List<Allergy>? AvailableAllergies { get; set; }
    }

    // ============================================
    // EDIT — same fields as Add + IsActive
    // ============================================
    public class EditPatientAllergyViewModel
    {
        [Range(1, int.MaxValue)]
        public int AllergyId { get; set; }

        public int PatientAllergyId { get; set; }
        public int PatientId { get; set; }

        [Required(ErrorMessage = "Severity is required")]
        [Display(Name = "Severity")]
        [EnumDataType(typeof(AllergySeverity), ErrorMessage = "Choose a valid allergy severity.")]
        public AllergySeverity Severity { get; set; }

        [Display(Name = "Reaction Description")]
        [MaxLength(500)]
        public string? ReactionDescription { get; set; }

        [Display(Name = "First Reaction Date")]
        [DataType(DataType.Date)]
        public DateTime? FirstReactionDate { get; set; }

        [Display(Name = "Diagnosed By")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? DiagnosedBy { get; set; }

        [Display(Name = "Is Active?")]
        public bool IsActive { get; set; } = true;
    }

    // ============================================
    // PATIENT MEDICATION - PRACTICAL
    // ============================================
    public class PatientMedicationViewModel
    {
        public bool CanEditCurrentCourse { get; set; }
        public List<DoctorClinicalEventViewModel> History { get; set; } = new();
        public List<DoctorMedicationCourseViewModel> Courses { get; set; } = new();

        public int PatientMedicationId { get; set; }
        public int PatientId { get; set; }
        public int MedicationId { get; set; }
        public string MedicationName { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public string Dosage { get; set; }
        public string Frequency { get; set; }
        public string Timing { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string PrescribedBy { get; set; }
        public bool IsActive { get; set; }
        public string AddedBy { get; set; }
        public string? Notes { get; set; }

        public string StartDateFormatted => StartDate.ToString("dd MMM yyyy");
        public string EndDateFormatted => EndDate?.ToString("dd MMM yyyy") ?? "Ongoing";

        // Preserve the distinction between a finished course and stopping medication early.
        public bool WasAutoCompleted { get; set; }
        public bool IsPast => EndDate.HasValue && EndDate.Value.Date < PatientDateClock.Today;
        public bool IsScheduled => IsActive && StartDate.Date > PatientDateClock.Today;
        public bool IsCurrentlyActive => IsActive && !IsPast && !IsScheduled;

        public int DurationDays
        {
            get
            {
                var end = EndDate?.Date ?? PatientDateClock.Today;
                return Math.Max(0, (end - StartDate.Date).Days + 1);
            }
        }
        public string DurationText => EndDate.HasValue
            ? $"{DurationDays} day{(DurationDays == 1 ? "" : "s")} course"
            : !IsActive ? "No fixed course length"
            : IsScheduled ? "Ongoing from start date"
            : $"Ongoing · {DurationDays} day{(DurationDays == 1 ? "" : "s")} since start";
        public string Status => !IsActive
            ? (WasAutoCompleted ? "Completed" : "Discontinued")
            : IsPast ? "Completed" : IsScheduled ? "Scheduled" : "Active";
        public string StatusColor => Status switch
        {
            "Completed" => "dark",
            "Discontinued" => "secondary",
            "Scheduled" => "secondary",
            _ => "success"
        };
    }

    public class AddPatientMedicationViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Enter a whole number of days greater than zero.")]
        [Display(Name = "Number of days")]
        public int? CourseDays { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a category first.")]
        [Display(Name = "Category")]
        public int CategoryMedicationId { get; set; }

        public int PatientId { get; set; }

        [Required(ErrorMessage = "Please select a medication")]
        public int MedicationId { get; set; }

        [Required(ErrorMessage = "Dosage is required")]
        [MaxLength(50)]
        [NMHL.Validation.MedicalHistoryField("dose", ErrorMessage = "Enter a positive dose with a unit, such as 500mg or 1 tablet.")]
        public string Dosage { get; set; }

        [Required(ErrorMessage = "Frequency is required")]
        [MaxLength(50)]
        [NMHL.Validation.MedicalHistoryField("frequency", ErrorMessage = "Choose a frequency from the list.")]
        public string Frequency { get; set; }

        [Display(Name = "Timing")]
        [MaxLength(100)]
        [NMHL.Validation.MedicalHistoryField("timing", ErrorMessage = "Choose a timing from the list.")]
        public string? Timing { get; set; }

        [Required(ErrorMessage = "Start date is required")]
        [DataType(DataType.Date)]
        public DateTime StartDate { get; set; }

        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }

        [Display(Name = "Prescribed By")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? PrescribedBy { get; set; }
        public string? Notes { get; set; }

        public List<Medication> AvailableMedications { get; set; }
    }

    public class EditPatientMedicationViewModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "Enter a whole number of days greater than zero.")]
        [Display(Name = "Number of days")]
        public int? CourseDays { get; set; }

        [Range(1, int.MaxValue)]
        public int MedicationId { get; set; }

        public int PatientMedicationId { get; set; }
        public int PatientId { get; set; }

        [Required(ErrorMessage = "Dosage is required")]
        [MaxLength(50)]
        [NMHL.Validation.MedicalHistoryField("dose", ErrorMessage = "Enter a positive dose with a unit, such as 500mg or 1 tablet.")]
        public string Dosage { get; set; }

        [Required(ErrorMessage = "Frequency is required")]
        [MaxLength(50)]
        [NMHL.Validation.MedicalHistoryField("frequency", ErrorMessage = "Choose a frequency from the list.")]
        public string Frequency { get; set; }

        [Display(Name = "Timing")]
        [MaxLength(100)]
        [NMHL.Validation.MedicalHistoryField("timing", ErrorMessage = "Choose a timing from the list.")]
        public string? Timing { get; set; }

        [Required(ErrorMessage = "Start date is required")]
        [DataType(DataType.Date)]
        public DateTime StartDate { get; set; }

        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }

        [Display(Name = "Prescribed By")]
        [MaxLength(100)]
        [NMHL.Validation.PatientProfileField("clinician", ErrorMessage = "Use letters, spaces, full stops, apostrophes or hyphens for the name.")]
        public string? PrescribedBy { get; set; }

        [Display(Name = "Still Active")]
        public bool IsActive { get; set; } = true;
    }
    // ============================================
    // SOFT DELETE — CONFIRMATION
    // ============================================
    public class SoftDeleteViewModel
    {
        public int Id { get; set; }
        public int PatientId { get; set; }

        public string EntityType { get; set; }
        public string ItemName { get; set; }
        public string ItemDetail { get; set; }
        public string Category { get; set; }
        public DateTime? CreatedDate { get; set; }

        [Display(Name = "Reason")]
        [MaxLength(200)]
        public string? Reason { get; set; }

        [Display(Name = "I understand this will be removed from my active list")]
        [Range(typeof(bool), "true", "true",
            ErrorMessage = "Please confirm you want to remove this item.")]
        public bool Confirmed { get; set; }

        public string EntityLabel => EntityType switch
        {
            "Condition" => "Condition",
            "Allergy" => "Allergy",
            "Medication" => "Medication",
            _ => "Item"
        };

        public string EntityIcon => EntityType switch
        {
            "Condition" => "fa-notes-medical",
            "Allergy" => "fa-allergies",
            "Medication" => "fa-pills",
            _ => "fa-circle"
        };

        public string DeleteAction => EntityType switch
        {
            "Condition" => "DeleteCondition",
            "Allergy" => "DeleteAllergy",
            "Medication" => "DeleteMedication",
            _ => "Index"
        };

        public string CreatedDateFormatted =>
            CreatedDate?.ToString("dd MMM yyyy") ?? "Unknown";
    }
    // ============================================
    // PATIENT TEST REQUESTS
    // ============================================
    public class PatientTestRequestViewModel
    {
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string DoctorName { get; set; }
        public int TestCount { get; set; }
        public string Status { get; set; }
        public string ClinicalNotes { get; set; }
        public string RequestDateFormatted => RequestDate.ToString("dd MMM yyyy");
        public string StatusColor
        {
            get
            {
                if (Enum.TryParse<TestRequestStatus>(Status, out var status))
                {
                    return status switch
                    {
                        TestRequestStatus.Completed => "success",
                        TestRequestStatus.ReleasedbyDoctor => "success",
                        TestRequestStatus.Submitted => "warning",
                        TestRequestStatus.SamplesReceived => "info",
                        TestRequestStatus.InProgress => "info",
                        TestRequestStatus.Cancelled => "danger",
                        _ => "secondary"
                    };
                }
                return "secondary";
            }
        }
    }

    public class PatientTestDetailViewModel
    {
        public PatientResultContextViewModel? ResultContext { get; set; }
        public int TestRequestDetailId { get; set; }
        public string TestTypeName { get; set; }
        public string TestCategory { get; set; }
        public TestRequestDetailStatus Status { get; set; }
        public string Result { get; set; }
        public DateTime? ResultDate { get; set; }
        public bool IsCompleted { get; set; }
        public bool HasResult { get; set; }
        public string ReviewNotes { get; set; }
        public string ReviewedBy { get; set; }
        public string StatusDisplay => Status == TestRequestDetailStatus.InProgress ? "In Progress" : Status.ToString();
        public string StatusColor => Status == TestRequestDetailStatus.Completed ? "success" : "warning";
    }

    public class PatientTestRequestDetailViewModel
    {
        public string? AppointmentLabel { get; set; }
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string DoctorName { get; set; }
        public string ClinicalNotes { get; set; }
        public TestRequestStatus Status { get; set; }
        public string StatusDisplay { get; set; }
        public string StatusColor { get; set; }
        public int TestCount { get; set; }
        public int CompletedTests { get; set; }
        public bool IsReleased { get; set; }
        public bool HasResults { get; set; }
        public string RequestDateFormatted => RequestDate.ToString("dd MMM yyyy");
        public string StatusProgress => $"{CompletedTests}/{TestCount} tests completed";
        public List<PatientTestDetailViewModel> TestDetails { get; set; }
    }

    public class PatientTestResultsViewModel
    {
        public Patient Patient { get; set; }
        public int RequestCount { get; set; }
        public int CompletedCount { get; set; }
        public int PendingCount { get; set; }
        public int ReleasedCount { get; set; }
        public List<PatientTestRequestDetailViewModel> TestRequests { get; set; }
    }

    public class PatientTestResultDetailViewModel
    {
        public TestRequest TestRequest { get; set; }
        public Patient Patient { get; set; }
        public string DoctorName { get; set; }
        public DateTime RequestDate { get; set; }
        public string ClinicalNotes { get; set; }
        public TestRequestStatus Status { get; set; }
        public string StatusDisplay { get; set; }
        public string StatusColor { get; set; }
        public bool CanViewResults { get; set; }
        public List<PatientTestDetailViewModel> TestDetails { get; set; }
    }

    // ============================================
    // PATIENT PROFILE
    // ============================================
    public class EditPatientProfileViewModel : IValidatableObject
    {
        [Required(ErrorMessage = "ID number is required.")]
        [RegularExpression(@"^[0-9]{13}$", ErrorMessage = "Enter exactly 13 digits, without letters or spaces.")]
        [Display(Name = "ID number")]
        public string IDNumber { get; set; } = "";

        [Required(ErrorMessage = "Date of birth is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Date of birth")]
        public DateOnly? DOB { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!DOB.HasValue) yield break;
            if (DOB.Value == default || DOB.Value > DateOnly.FromDateTime(PatientDateClock.Today))
                yield return new ValidationResult("Choose a valid date of birth on or before today.", new[] { nameof(DOB) });

            // The chosen full date resolves the century. Only YYMMDD and 13 digits
            // are required: no checksum, gender or citizenship-digit validation.
            if (IDNumber?.Length == 13 && IDNumber.All(c => c >= '0' && c <= '9')
                && !IDNumber.StartsWith(DOB.Value.ToString("yyMMdd", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                yield return new ValidationResult("The first six ID digits must match your date of birth in YYMMDD format.", new[] { nameof(IDNumber), nameof(DOB) });
        }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a province.")]
        [Display(Name = "Province")]
        public int ProvinceId { get; set; }

        public int PatientId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Please select a city or town.")]
        [Display(Name = "City / Town")]
        public int CityId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Please select a suburb.")]
        [Display(Name = "Suburb")]
        public int SuburbId { get; set; }
        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        [StringLength(50, ErrorMessage = "Names must be 50 characters or fewer.")]
        [NMHL.Validation.PatientProfileField("name", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for your name.")]
        public string FirstName { get; set; }
        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        [StringLength(50, ErrorMessage = "Names must be 50 characters or fewer.")]
        [NMHL.Validation.PatientProfileField("name", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for your name.")]
        public string LastName { get; set; }
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email Address")]
        [StringLength(50, ErrorMessage = "Email must be 50 characters or fewer.")]
        public string Email { get; set; }
        [Required(ErrorMessage = "Phone number is required")]
        [Display(Name = "Phone Number")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Enter a 10-digit phone number starting with 0, without spaces or letters.")]
        public string PhoneNumber { get; set; }
        [Required(ErrorMessage = "Street address is required")]
        [Display(Name = "Street Address")]
        [StringLength(250, ErrorMessage = "Street address must be 250 characters or fewer.")]
        [NMHL.Validation.PatientProfileField("street", ErrorMessage = "Enter a street address containing letters or numbers, without control characters.")]
        public string? StreetAddress { get; set; }

        [Display(Name = "Street Address 2 (Optional)")]
        [StringLength(250, ErrorMessage = "Second street address must be 250 characters or fewer.")]
        [NMHL.Validation.PatientProfileField("street", ErrorMessage = "Enter a street address containing letters or numbers, without control characters.")]
        public string? StreetAddress2 { get; set; }
        [Display(Name = "Suburb")]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string Suburb { get; set; }
        [Display(Name = "Postal Code")]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string PostalCode { get; set; }
        [Display(Name = "City")]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string City { get; set; } = "Gqeberha";
        [Display(Name = "Province")]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string Province { get; set; } = string.Empty;
        [Display(Name = "Country")]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string Country { get; set; } = "South Africa";
    }
}