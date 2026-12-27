using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestRequest
    {
        //PK
        public int TestRequestId { get; set; }

        //FK(s)
        public int DoctorId { get; set; }
        public Doctor Doctor { get; set; }
        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        //Properties
        [Required, MaxLength(50)]
        public string RequestNumber { get; set; }
        public DateTime RequestDate { get; set; } = DateTime.Now;
        public string? ClinicalNotes { get; set; }
        public string? CancelReason { get; set; }
        public string? ReleaseNote { get; set; }
        public DateTime? DateReleased { get; set; }
        public DateTime? DateCancelled { get; set; }
        public TestRequestStatus Status { get; set; }
        public TestRequestUrgency Urgency { get; set; }

        //Navigation Properties
        public ICollection<Sample> Samples { get; set; }
        public ICollection<TestRequestDetail> TestRequestDetails { get; set; }
        public ICollection<TestRequestAccess> AccessGrants { get; set; }
        // consent audit history for this request
        public ICollection<ConsentLog> ConsentLogs { get; set; }
        public ICollection<Notification> Notifications { get; set; }
    }
}
