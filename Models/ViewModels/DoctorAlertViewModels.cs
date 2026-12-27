namespace NMHL.Models.ViewModels
{
    // ============================================================
    // REQUIREMENT 5
    // DOCTOR ABNORMAL RESULT ALERT
    // ============================================================

    public class DoctorAlertViewModel
    {
        public int TestRequestId { get; set; }

        public int TestRequestDetailId { get; set; }


        // --------------------------------------------------------
        // REQUEST
        // --------------------------------------------------------

        public string RequestNumber { get; set; }
            = string.Empty;

        public DateTime RequestDate { get; set; }

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus RequestStatus { get; set; }


        // --------------------------------------------------------
        // PATIENT
        // --------------------------------------------------------

        public int PatientId { get; set; }

        public string PatientName { get; set; }
            = string.Empty;

        public string PatientIDNumber { get; set; }
            = string.Empty;


        // --------------------------------------------------------
        // TEST
        // --------------------------------------------------------

        public string TestName { get; set; }
            = string.Empty;

        public string CategoryName { get; set; }
            = string.Empty;


        // --------------------------------------------------------
        // RESULT
        // --------------------------------------------------------

        public string? ResultValue { get; set; }

        public string UnitsOfMeasurement { get; set; }
            = string.Empty;

        public string ReferenceRange { get; set; }
            = string.Empty;

        public ResultFlag? ResultFlag { get; set; }

        public bool IsAbnormal { get; set; }

        public string? ResultNotes { get; set; }


        // --------------------------------------------------------
        // VERIFICATION
        // --------------------------------------------------------

        public VerificationStatus VerificationStatus { get; set; }

        public DateTime? VerificationDate { get; set; }

        public DateTime? CompletionDate { get; set; }


        // --------------------------------------------------------
        // ALERT DATE
        // Prefer verification date because the result becomes
        // clinically reliable once verified.
        // --------------------------------------------------------

        public DateTime AlertDate =>
            VerificationDate
            ?? CompletionDate
            ?? RequestDate;
    }
}