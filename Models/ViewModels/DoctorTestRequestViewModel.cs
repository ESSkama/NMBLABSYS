using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================================
    // CREATE TEST REQUEST
    // ============================================================

    public class DoctorCreateTestRequestViewModel
    {
        // --------------------------------------------------------
        // PATIENT
        // --------------------------------------------------------

        [Required(ErrorMessage = "Please select a patient.")]
        [Display(Name = "Patient")]
        public int PatientId { get; set; }

        // Posted with PatientId so the server can verify that an externally
        // searched patient was selected using their exact SA ID number.
        public string? PatientIDNumber { get; set; }


        // --------------------------------------------------------
        // URGENCY
        // --------------------------------------------------------

        [Required(ErrorMessage = "Please select the request urgency.")]
        [Display(Name = "Urgency")]
        public TestRequestUrgency Urgency { get; set; }


        // --------------------------------------------------------
        // CLINICAL NOTES
        // --------------------------------------------------------

        [Display(Name = "Clinical Notes")]
        [StringLength(
            500,
            ErrorMessage = "Clinical notes cannot exceed 500 characters.")]
        public string? ClinicalNotes { get; set; }


        // --------------------------------------------------------
        // TEST TYPES SELECTED BY THE DOCTOR
        // --------------------------------------------------------

        public List<int> SelectedTestTypeIds { get; set; }
            = new();


        // --------------------------------------------------------
        // SAMPLE BARCODES ENTERED BY THE DOCTOR
        // --------------------------------------------------------

        public List<DoctorSampleInputViewModel> Samples { get; set; }
            = new();


        // --------------------------------------------------------
        // DISPLAY LISTS
        // --------------------------------------------------------

        public List<DoctorPatientOptionViewModel> AvailablePatients
        {
            get;
            set;
        } = new();


        public List<DoctorTestTypeOptionViewModel> AvailableTestTypes
        {
            get;
            set;
        } = new();

        public List<DoctorTestCategoryOptionViewModel> AvailableTestCategories
        {
            get;
            set;
        } = new();

        // Populated for the currently selected patient.
        [ValidateNever]
        public DoctorTestRequestPatientContextViewModel? PatientContext
        {
            get;
            set;
        }
    }


    // ============================================================
    // PATIENT OPTION
    // ============================================================

    public class DoctorPatientOptionViewModel
    {
        public int PatientId { get; set; }

        public string FullName { get; set; }

        public string IDNumber { get; set; }
    }


    // ============================================================
    // TEST CATEGORY OPTION
    // ============================================================

    public class DoctorTestCategoryOptionViewModel
    {
        public int TestCategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
    }

    // ============================================================
    // TEST TYPE OPTION
    // ============================================================

    public class DoctorTestTypeOptionViewModel
    {
        public int TestTypeId { get; set; }

        public string TestName { get; set; }

        public int TestCategoryId { get; set; }

        public string CategoryName { get; set; }

        public int SampleTypeId { get; set; }

        public string SampleTypeName { get; set; }

        public int TurnAroundTime { get; set; }
    }


    // ============================================================
    // SAMPLE INPUT
    // ============================================================

    public class DoctorSampleInputViewModel
    {
        // Each selected test receives its own physical sample.
        public int TestTypeId { get; set; }

        public string? TestName { get; set; }

        public int SampleTypeId { get; set; }

        public string? SampleTypeName { get; set; }


        [Required(ErrorMessage = "Sample barcode is required.")]
        [StringLength(
            13,
            ErrorMessage = "Sample barcode cannot exceed 13 characters.")]
        [Display(Name = "Sample Barcode")]
        public string SampleBarcode { get; set; }
    }


    // ============================================================
    // PATIENT CONTEXT SHOWN ON CREATE TEST REQUEST
    // ============================================================
    public class DoctorTestRequestPatientContextViewModel
    {
        public int PatientId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string IDNumber { get; set; } = string.Empty;
        public DateOnly DOB { get; set; }
        public int Age { get; set; }
        public string PhoneNumber { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

        public List<string> MedicalConditions { get; set; } = new();
        public List<DoctorTestRequestAllergySummary> Allergies { get; set; } = new();
        public List<DoctorTestRequestMedicationSummary> CurrentMedications { get; set; } = new();
        public List<DoctorPatientPastRequestViewModel> PastTestRequests { get; set; } = new();

        public bool HasHiddenReleasedRequests { get; set; }
    }

    // These display summaries are server-filtered to the current doctor's
    // own clinical entries plus history made visible by medical-history consent.
    public class DoctorTestRequestAllergySummary
    {
        public string Name { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
    }

    public class DoctorTestRequestMedicationSummary
    {
        public string Name { get; set; } = string.Empty;
        public string Dosage { get; set; } = string.Empty;
        public string Frequency { get; set; } = string.Empty;
    }

    // ============================================================
    // DOCTOR TEST REQUEST LIST
    // ============================================================

    public class DoctorTestRequestListViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; }

        public DateTime RequestDate { get; set; }

        public string PatientName { get; set; }

        public string PatientIDNumber { get; set; }

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }

        public int TestCount { get; set; }

        public int SampleCount { get; set; }
    }


    // ============================================================
    // DOCTOR TEST REQUEST DETAILS
    // ============================================================

    public class DoctorTestRequestDetailsViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; }

        public DateTime RequestDate { get; set; }

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }

        public string? ClinicalNotes { get; set; }


        // --------------------------------------------------------
        // PATIENT
        // --------------------------------------------------------

        public int PatientId { get; set; }

        public string PatientName { get; set; }

        public string PatientIDNumber { get; set; }

        public string PatientEmail { get; set; }

        public string PatientPhoneNumber { get; set; }

        // Request-level milestones, derived from test-result data.
        // These are NOT additional TestRequestStatus enum members.
        public bool AllTestsCaptured { get; set; }
        public bool AllTestsVerified { get; set; }

        // --------------------------------------------------------
        // TESTS
        // --------------------------------------------------------

        public List<DoctorRequestedTestViewModel> Tests { get; set; }
            = new();


        // --------------------------------------------------------
        // SAMPLES
        // --------------------------------------------------------

        public List<DoctorRequestSampleViewModel> Samples { get; set; }
            = new();

        // --------------------------------------------------------
        // CANCELLATION
        // --------------------------------------------------------

        public string? CancelReason { get; set; }

        public DateTime? DateCancelled { get; set; }


        // Doctor may only cancel Submitted or SamplesReceived.
        public bool CanCancel =>
            Status == TestRequestStatus.Submitted ||
            Status == TestRequestStatus.SamplesReceived;

    }


    // ============================================================
    // REQUESTED TEST
    // ============================================================

    public class DoctorRequestedTestViewModel
    {
        public int TestRequestDetailId { get; set; }

        public int TestTypeId { get; set; }

        public string TestName { get; set; }

        public string CategoryName { get; set; }

        public string SampleTypeName { get; set; }

        public int TurnAroundTime { get; set; }

        public TestRequestDetailStatus Status { get; set; }

        public bool? IsAbnormal { get; set; }
    }


    // ============================================================
    // REQUEST SAMPLE
    // ============================================================

    public class DoctorRequestSampleViewModel
    {
        public int SampleId { get; set; }

        public string TestName { get; set; } = string.Empty;

        public string SampleTypeName { get; set; }

        public string SampleBarcode { get; set; }

        public DateTime? DateReceived { get; set; }

        public bool IsReceived =>
            DateReceived.HasValue;
    }



    // ============================================================
    // DOCTOR - CANCEL TEST REQUEST
    // ============================================================

    public class DoctorCancelTestRequestViewModel
    {
        // --------------------------------------------------------
        // REQUEST ID
        // --------------------------------------------------------

        public int TestRequestId { get; set; }


        // --------------------------------------------------------
        // DISPLAY-ONLY VALUES
        // These are loaded from the database and are not expected
        // to be posted back by the form.
        // --------------------------------------------------------

        [ValidateNever]
        public string RequestNumber { get; set; }
            = string.Empty;


        [ValidateNever]
        public string PatientName { get; set; }
            = string.Empty;


        // --------------------------------------------------------
        // CANCELLATION REASON
        // --------------------------------------------------------

        [Required(
            ErrorMessage =
                "Please provide a reason for cancelling this test request.")]
        [StringLength(
            500,
            ErrorMessage =
                "Cancellation reason cannot exceed 500 characters.")]
        [Display(Name = "Cancellation Reason")]
        public string CancelReason { get; set; }
            = string.Empty;
    }
}
