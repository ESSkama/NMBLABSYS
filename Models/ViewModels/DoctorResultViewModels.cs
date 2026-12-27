using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================================
    // DOCTOR RESULTS LIST
    // ============================================================

    public class DoctorResultListViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; }
            = string.Empty;

        public DateTime RequestDate { get; set; }

        public string PatientName { get; set; }
            = string.Empty;

        public string PatientIDNumber { get; set; }
            = string.Empty;

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }

        public int TotalTests { get; set; }

        public int VerifiedTests { get; set; }

        // Individual results can be released before the whole request.
        public int ReleasedTests { get; set; }

        public int AbnormalResults { get; set; }


        // --------------------------------------------------------
        // AllVerified measures the whole request; individual verified results
        // may be released before all other tests have been verified.
        // --------------------------------------------------------

        public bool AllVerified =>
            TotalTests > 0 &&
            VerifiedTests == TotalTests;


        public bool IsReleased =>
            Status == TestRequestStatus.ReleasedbyDoctor;

        public bool IsPartiallyReleased =>
            ReleasedTests > 0 && ReleasedTests < TotalTests;
    }


    // ============================================================
    // DOCTOR RESULT DETAILS
    // ============================================================

    public class DoctorResultDetailsViewModel
    {
        public int TestRequestId { get; set; }


        public string RequestNumber { get; set; }
            = string.Empty;

        public DateTime RequestDate { get; set; }

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }

        public string? ClinicalNotes { get; set; }


        // --------------------------------------------------------
        // PATIENT
        // --------------------------------------------------------

        public int PatientId { get; set; }

        public string PatientName { get; set; }
            = string.Empty;

        public string PatientIDNumber { get; set; }
            = string.Empty;

        public string PatientEmail { get; set; }
            = string.Empty;

        public string PatientPhoneNumber { get; set; }
            = string.Empty;


        // --------------------------------------------------------
        // RELEASE INFORMATION
        // --------------------------------------------------------

        public string? ReleaseNote { get; set; }

        public DateTime? DateReleased { get; set; }


        // --------------------------------------------------------
        // RESULTS
        // --------------------------------------------------------

        public List<DoctorResultItemViewModel> Results { get; set; }
            = new();


        public bool AllVerified =>
            Results.Count > 0 &&
            Results.All(r =>
                r.VerificationStatus ==
                    VerificationStatus.Verified);


        public int AbnormalCount =>
            Results.Count(r =>
                r.IsAbnormal == true);


        // Only the doctor who originally submitted the request may release it.
        public bool HasReleasePermission { get; set; }

        public bool CanRelease =>
            HasReleasePermission &&
            Status == TestRequestStatus.Completed &&
            AllVerified;


        public bool IsReleased =>
            Status ==
                TestRequestStatus.ReleasedbyDoctor;
    }


    // ============================================================
    // INDIVIDUAL RESULT
    // ============================================================

    public class DoctorResultItemViewModel
    {
        public int TestRequestDetailId { get; set; }

        public bool ReleasedToPatient { get; set; }

        public string TestName { get; set; }
            = string.Empty;

        public string CategoryName { get; set; }
            = string.Empty;

        public string? ResultValue { get; set; }

        public string UnitsOfMeasurement { get; set; }
            = string.Empty;

        public string ReferenceRange { get; set; }
            = string.Empty;

        public string? ResultNotes { get; set; }

        public bool? IsAbnormal { get; set; }

        public ResultFlag? ResultFlag { get; set; }

        public TestRequestDetailStatus Status { get; set; }

        public VerificationStatus VerificationStatus { get; set; }

        public DateTime? CompletionDate { get; set; }

        public DateTime? VerificationDate { get; set; }

        public string VerifiedBy { get; set; }
            = "Pending";
    }


    // ============================================================
    // RELEASE RESULTS
    // ============================================================

    public class DoctorReleaseResultsViewModel
    {
        public bool ReleaseAll { get; set; }
        public List<int> SelectedDetailIds { get; set; } = new();
        [ValidateNever]
        public List<TestRequestDetail> AvailableTests { get; set; } = new();

        public int TestRequestId { get; set; }

        [ValidateNever]
        public string RequestNumber { get; set; }
            = string.Empty;
        [ValidateNever]
        public string PatientName { get; set; }
            = string.Empty;


        [Required(
            ErrorMessage =
                "Please enter a note for the patient.")]
        [StringLength(
            1000,
            ErrorMessage =
                "Release note cannot exceed 1000 characters.")]
        [Display(Name = "Note to Patient")]
        public string ReleaseNote { get; set; }
            = string.Empty;


        [Required(
            ErrorMessage =
                "Please select how the patient should be notified.")]
        [Display(Name = "Patient Notification")]
        public DoctorReleaseOption ReleaseOption { get; set; }
    }


    // ============================================================
    // RELEASE EMAIL OPTION
    // ============================================================

    public enum DoctorReleaseOption
    {
        [Display(Name = "Email Results")]
        EmailResults,

        [Display(Name = "Ask Patient to Make Appointment")]
        RequestAppointment
    }
}