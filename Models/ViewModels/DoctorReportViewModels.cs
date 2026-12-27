using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================================
    // REQUIREMENT 6
    // DOCTOR REPORT FILTER / PREVIEW
    // ============================================================

    public class DoctorReportViewModel
    {
        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "From Date")]
        public DateTime FromDate { get; set; }


        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "To Date")]
        public DateTime ToDate { get; set; }


        // --------------------------------------------------------
        // Preview records shown on screen.
        // --------------------------------------------------------

        public List<DoctorReportRequestViewModel> Requests { get; set; }
            = new();


        // --------------------------------------------------------
        // Summary information.
        // --------------------------------------------------------

        public int TotalRequests =>
            Requests.Count;


        public int TotalTests =>
            Requests.Sum(r =>
                r.TestCount);


        public int SubmittedRequests =>
            Requests.Count(r =>
                r.Status ==
                    TestRequestStatus.Submitted);


        public int InProgressRequests =>
            Requests.Count(r =>
                r.Status ==
                    TestRequestStatus.SamplesReceived ||
                r.Status ==
                    TestRequestStatus.InProgress);


        public int CompletedRequests =>
            Requests.Count(r =>
                r.Status ==
                    TestRequestStatus.Completed);


        public int ReleasedRequests =>
            Requests.Count(r =>
                r.Status ==
                    TestRequestStatus.ReleasedbyDoctor);


        public int CancelledRequests =>
            Requests.Count(r =>
                r.Status ==
                    TestRequestStatus.Cancelled);
    }


    // ============================================================
    // ONE TEST REQUEST IN REPORT
    // ============================================================

    public class DoctorReportRequestViewModel
    {
        public int TestRequestId { get; set; }


        // Business identifier - appropriate for report use.
        public string RequestNumber { get; set; }
            = string.Empty;


        public DateTime RequestDate { get; set; }


        public string PatientName { get; set; }
            = string.Empty;


        public TestRequestUrgency Urgency { get; set; }


        public TestRequestStatus Status { get; set; }


        public int TestCount { get; set; }


        public int SampleCount { get; set; }


        public string RequestedTests { get; set; }
            = string.Empty;
    }
}