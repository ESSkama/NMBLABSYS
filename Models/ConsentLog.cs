using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class ConsentLog
    {
        public int ConsentLogId { get; set; }

        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        public int DoctorId { get; set; }
        public Doctor Doctor { get; set; }

        public int? TestRequestId { get; set; }
        public TestRequest? TestRequest { get; set; }

        public string Action { get; set; }  // "Granted", "Revoked", "Updated"
        public string Details { get; set; }  // Additional details about the action
        public DateTime ActionDate { get; set; } = DateTime.Now;
        public string PerformedBy { get; set; }  // Patient name or email

        // Which test results were shared (comma-separated IDs or names)
        public string SharedTestDetails { get; set; }
    }
}