using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestRequestDetail
    {
        //PK
        public int TestRequestDetailId { get; set; }

        //FK(s)
        public int TestTypeId { get; set; }
        public TestType TestType { get; set; }
        public int TestRequestId { get; set; }
        public TestRequest TestRequest { get; set; }
        public int? TechnicianId { get; set; }
        public Technician? Technician { get; set; }
        public int? VerifiedByTechnicianId { get; set; }
        public Technician? VerifiedByTechnician { get; set; }

        public bool ReleasedToPatient { get; set; }
        public DateTime? PatientReleaseDate { get; set; }
        [MaxLength(1000)]
        public string? PatientReleaseNote { get; set; }

        //Properties
        public TestRequestDetailStatus TestRequestDetailStatus { get; set; }
        public VerificationStatus VerificationStatus { get; set; }

        public string? ResultNotes { get; set; }
        public string? ResultValue { get; set; }
        public bool? IsAbnormal { get; set; }
        public ResultFlag? ResultFlag { get; set; }
        public string? ReviewNotes { get; set; }
        public string? ReferenceRange { get; set; }  // e.g., "4.0-6.0 mmol/L"

        // When the owning doctor first opened this abnormal result (dashboard alert count).
        public DateTime? DoctorAlertViewedUtc { get; set; }

        /* Dates */
        public DateTime? TestStartDate { get; set; }
        public DateTime? TestCompletionDate { get; set; }
        public DateTime? VerificationDateTime { get; set; }

        // Navigation
        public ICollection<TestReview> TestReviews { get; set; }

        // One sample is collected for each requested test in new requests.
        public Sample? Sample { get; set; }


        // ============================================
        // DOCTOR RESULT RELEASE
        // Release is tracked per individual test result.
        // ============================================

        public bool IsReleasedToPatient { get; set; }
            = false;

        public DateTime? DateReleasedToPatient { get; set; }

        public string? DoctorReleaseNote { get; set; }

    }
}