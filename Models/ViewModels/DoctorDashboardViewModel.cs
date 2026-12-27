namespace NMHL.Models.ViewModels
{
    // ============================================================
    // DOCTOR DASHBOARD
    // ============================================================

    public class DoctorDashboardViewModel
    {
        // --------------------------------------------------------
        // Doctor
        // --------------------------------------------------------

        public string DoctorName { get; set; }
            = string.Empty;

        public string HPCSANumber { get; set; }
            = string.Empty;


        // --------------------------------------------------------
        // Summary counts
        // --------------------------------------------------------

        public int ActiveRequests { get; set; }

        public int ReadyForReview { get; set; }

        public int AbnormalAlerts { get; set; }

        public int TotalPatients { get; set; }


        // --------------------------------------------------------
        // Recent requests
        // --------------------------------------------------------

        public List<DoctorDashboardRequestViewModel>
            RecentRequests
        { get; set; }
            = new();


        // --------------------------------------------------------
        // Recent abnormal alerts
        // --------------------------------------------------------

        public List<DoctorDashboardAlertViewModel>
            RecentAlerts
        { get; set; }
            = new();
    }


    // ============================================================
    // RECENT REQUEST
    // ============================================================

    public class DoctorDashboardRequestViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; }
            = string.Empty;

        public string PatientName { get; set; }
            = string.Empty;

        public DateTime RequestDate { get; set; }

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }
    }


    // ============================================================
    // DASHBOARD ALERT
    // ============================================================

    public class DoctorDashboardAlertViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; }
            = string.Empty;

        public string PatientName { get; set; }
            = string.Empty;

        public string TestName { get; set; }
            = string.Empty;

        public string? ResultValue { get; set; }

        public string UnitsOfMeasurement { get; set; }
            = string.Empty;

        public ResultFlag? ResultFlag { get; set; }

        public DateTime VerificationDate { get; set; }
    }
}