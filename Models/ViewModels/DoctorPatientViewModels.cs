using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // DOCTOR - PATIENT LIST
    // ============================================
    public class DoctorPatientListViewModel
    {
        public int PatientId { get; set; }

        public string FullName { get; set; }

        public string IDNumber { get; set; }

        // DOB is displayed to the doctor,
        // but is automatically derived from the ID number.
        public DateOnly DOB { get; set; }

        public string PhoneNumber { get; set; }

        public string Email { get; set; }

        public int ConditionCount { get; set; }

        public int AllergyCount { get; set; }

        public int MedicationCount { get; set; }

        // True when the patient was created by this doctor or already has
        // at least one test request submitted by this doctor.
        public bool IsRelatedToCurrentDoctor { get; set; }

        // Used by the patient list to identify an exact-ID search result
        // that is not yet part of the doctor's normal patient list.
        public bool IsExternalSearchResult { get; set; }
    }

    // ============================================
    // DOCTOR - CREATE / EDIT PATIENT
    // ============================================
    public class DoctorCreatePatientViewModel
    {
        [Required(ErrorMessage = "First name is required.")]
        [StringLength(
            50,
            MinimumLength = 2,
            ErrorMessage = "First name must be between 2 and 50 characters.")]
        [RegularExpression(
            @"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$",
            ErrorMessage =
                "First name may only contain letters, spaces, apostrophes and hyphens.")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required.")]
        [StringLength(
            50,
            MinimumLength = 2,
            ErrorMessage = "Last name must be between 2 and 50 characters.")]
        [RegularExpression(
            @"^[A-Za-zÀ-ÿ]+(?:[ '\-][A-Za-zÀ-ÿ]+)*$",
            ErrorMessage =
                "Last name may only contain letters, spaces, apostrophes and hyphens.")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage =
            "South African ID number is required.")]
        [StringLength(
            13,
            MinimumLength = 13,
            ErrorMessage =
                "ID number must contain exactly 13 digits.")]
        [RegularExpression(
            @"^\d{13}$",
            ErrorMessage =
                "ID number must contain exactly 13 digits.")]
        [Display(Name = "South African ID Number")]
        public string IDNumber { get; set; }

        /*
         * DOB REMOVED.
         *
         * The doctor does not capture DOB.
         * DOB is automatically derived from the first
         * six digits of the South African ID number.
         */

        // ============================================
        // UPDATED: CELLPHONE MUST BE EXACTLY 10 DIGITS
        // ============================================
        [Required(ErrorMessage =
            "Cellphone number is required.")]
        [RegularExpression(
            @"^\d{10}$",
            ErrorMessage =
                "Cellphone number must contain exactly 10 digits and numbers only.")]
        [Display(Name = "Cellphone Number")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage =
            "Email address is required.")]
        [EmailAddress(
            ErrorMessage =
                "Please enter a valid email address.")]
        [StringLength(50)]
        [Display(Name = "Email Address")]
        public string Email { get; set; }

        /*
         * ADDRESS FIELDS REMOVED.
         *
         * The Doctor subsystem does not capture:
         * StreetAddress
         * Suburb
         * PostalCode
         * City
         * Province
         * Country
         */

        // ============================================
        // OPTIONAL MEDICAL HISTORY FOR NEW PATIENT
        // ============================================

        public List<int> SelectedConditionIds { get; set; }
            = new();

        public List<int> SelectedAllergyIds { get; set; }
            = new();

        public List<int> SelectedMedicationIds { get; set; }
            = new();

        public List<Condition> AvailableConditions { get; set; }
            = new();

        public List<Allergy> AvailableAllergies { get; set; }
            = new();

        public List<Medication> AvailableMedications { get; set; }
            = new();
    }

    // ============================================
    // DOCTOR - PATIENT DETAILS
    // ============================================
    public class DoctorPatientDetailsViewModel
    {
        public Patient Patient { get; set; }

        public List<PatientConditionViewModel> Conditions
        {
            get;
            set;
        }

        public List<PatientAllergyViewModel> Allergies
        {
            get;
            set;
        }

        public List<PatientMedicationViewModel> Medications
        {
            get;
            set;
        }

        // Relationship / consent information for the signed-in doctor.
        public bool CanRecordNewCare { get; set; }
        public bool CanViewPreviousMedicalHistory { get; set; }
        // Only show the protected-records consent notice if a record
        // is genuinely hidden from this doctor. Calculated on the server.
        public bool HasHiddenProtectedRecords { get; set; }
        public string MedicalHistoryConsentStatus { get; set; } = "NotRequested";
        public List<DoctorOwnClinicalEntryViewModel> ClinicalEntries { get; set; } = new();
        public bool IsCreatedByCurrentDoctor { get; set; }
        public bool HasCurrentDoctorRequests { get; set; }
        public bool HasHiddenReleasedRequests { get; set; }
        public bool HasActiveConsent { get; set; }

        public bool IsRelatedToCurrentDoctor =>
            IsCreatedByCurrentDoctor || HasCurrentDoctorRequests;

        public List<DoctorPatientPastRequestViewModel> PastTestRequests
        {
            get;
            set;
        } = new();
    }

    // ============================================
    // DOCTOR - PATIENT PAST TEST REQUEST
    // Only requests the current doctor is permitted to see are projected.
    // ============================================
    public class DoctorPatientPastRequestViewModel
    {
        public int TestRequestId { get; set; }
        public string RequestNumber { get; set; } = string.Empty;
        public DateTime RequestDate { get; set; }
        public string RequestingDoctorName { get; set; } = string.Empty;
        public TestRequestStatus Status { get; set; }
        public TestRequestUrgency Urgency { get; set; }
        public List<string> TestNames { get; set; } = new();
        public bool CanViewResults { get; set; }
        // Only the requesting doctor may track unfinished tests.
        public bool CanTrackRequest { get; set; }
        // Create Test Request patient-context display only.
        public bool IsOwnRequest { get; set; }
        public int VerifiedResultCount { get; set; }
        public int ReleasedResultCount { get; set; }
        public List<string> AvailableResultNames { get; set; } = new();
    }
    // ============================================
    // DOCTOR - ADD PATIENT CONDITION
    // Category must be selected before condition.
    // ============================================
    public class DoctorAddPatientConditionViewModel
    {
        // Exact ID lookup token only for the first consultation. Never display it in an error.
        public string? PatientIdNumber { get; set; }
        public int PatientId { get; set; }

        [Required(ErrorMessage =
            "Please select a condition category.")]
        [Display(Name = "Condition Category")]
        public int? CategoryConditionId { get; set; }

        [Required(ErrorMessage =
            "Please select a medical condition.")]
        [Display(Name = "Medical Condition")]
        public int? ConditionId { get; set; }

        [Required(ErrorMessage =
            "Diagnosis date is required.")]
        [Display(Name = "Diagnosis Date")]
        [DataType(DataType.Date)]
        public DateTime DiagnosisDate { get; set; } =
            DateTime.Today;

        [Display(Name = "Additional Notes")]
        [MaxLength(1000, ErrorMessage = "Notes must not exceed 1000 characters.")]
        public string? Notes { get; set; }
    }

    // ============================================
    // DOCTOR - ADD PATIENT ALLERGY
    // Category must be selected before allergy.
    // ============================================
    public class DoctorAddPatientAllergyViewModel
    {
        // Exact ID lookup token only for the first consultation. Never display it in an error.
        public string? PatientIdNumber { get; set; }
        public int PatientId { get; set; }

        [Required(ErrorMessage =
            "Please select an allergy category.")]
        [Display(Name = "Allergy Category")]
        public int? CategoryAllergyId { get; set; }

        [Required(ErrorMessage =
            "Please select an allergy.")]
        [Display(Name = "Allergy")]
        public int? AllergyId { get; set; }

        [Required(ErrorMessage =
            "Severity is required.")]
        [Display(Name = "Severity")]
        public AllergySeverity Severity { get; set; }

        [Display(Name = "Reaction Description")]
        [MaxLength(500)]
        public string? ReactionDescription { get; set; }

        [Display(Name = "First Reaction Date")]
        [DataType(DataType.Date)]
        public DateTime? FirstReactionDate { get; set; }
    }

    // ============================================
    // DOCTOR - ADD PATIENT MEDICATION
    // Category must be selected before medication.
    // ============================================
    public class DoctorAddPatientMedicationViewModel
    {
        // Exact ID lookup token only for the first consultation. Never display it in an error.
        public string? PatientIdNumber { get; set; }
        public int PatientId { get; set; }

        [Required(ErrorMessage =
            "Please select a medication category.")]
        [Display(Name = "Medication Category")]
        public int? CategoryMedicationId { get; set; }

        [Required(ErrorMessage =
            "Please select a medication.")]
        [Display(Name = "Medication")]
        public int? MedicationId { get; set; }

        [Required(ErrorMessage =
            "Dosage is required.")]
        [MaxLength(50)]
        public string Dosage { get; set; }

        [Required(ErrorMessage =
            "Frequency is required.")]
        [MaxLength(50)]
        public string Frequency { get; set; }

        [Required(ErrorMessage = "Please select a timing.")]
        [Display(Name = "Timing")]
        [MaxLength(100)]
        public string? Timing { get; set; }

        [Required(ErrorMessage =
            "Start date is required.")]
        [Display(Name = "Start Date")]
        [DataType(DataType.Date)]
        public DateTime StartDate { get; set; } =
            DateTime.Today;

        [Display(Name = "End Date")]
        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }

        [Display(Name = "Notes")]
        [MaxLength(1000, ErrorMessage = "Notes must not exceed 1000 characters.")]
        public string? Notes { get; set; }
    }

}
namespace NMHL.Models.ViewModels
{
    // Doctor-specific clinical entries are separate from legacy composite-key records.
    // They can be shown to their author even when previous records are locked.
    public class DoctorOwnClinicalEntryViewModel
    {
        public long Id { get; set; }
        public string RecordType { get; set; } = "";
        public string ItemName { get; set; } = "";
        public string Category { get; set; } = "";
        public string? CatalogueDescription { get; set; }
        public bool IsActive { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = "";
        public bool IsOwnEntry { get; set; }
        public bool IsCompleted => RecordType == "Medication" && IsActive &&
            EndDate.HasValue && EndDate.Value.Date < DateTime.Today;
        public DateTime EffectiveDate { get; set; }
        public string? Notes { get; set; }
        public string? Severity { get; set; }
        public string? ReactionDescription { get; set; }
        public DateTime? FirstReactionDate { get; set; }
        public string? Dosage { get; set; }
        public string? Frequency { get; set; }
        public string? Timing { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}
