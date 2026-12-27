using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestRequestAccess
    {
        public int TestRequestAccessId { get; set; }

        // Patient who is granting access
        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        // Doctor who is getting access
        public int DoctorId { get; set; }
        public Doctor Doctor { get; set; }

        // The specific test request being shared
        public int TestRequestId { get; set; }
        public TestRequest TestRequest { get; set; }

        // Null identifies legacy request-level records; new authorisation requires a detail ID.
        public int? TestRequestDetailId { get; set; }
        public TestRequestDetail? TestRequestDetail { get; set; }

        // Access status
        public AccessStatus Status { get; set; } = AccessStatus.Active;

        // Tracking
        public DateTime GrantedDate { get; set; } = DateTime.Now;
        public DateTime? RevokedDate { get; set; }
        public string? RevokedReason { get; set; }

        // Audit trail
        public string GrantedBy { get; set; }  // Patient name or email
        public string? RevokedBy { get; set; }   // Patient name or email

        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public DateTime? UpdatedDate { get; set; }
    }

    public enum AccessStatus
    {
        Active,      // Doctor currently has access
        Revoked,     // Doctor's access has been revoked
        Expired      // Access expired (optional)
    }
}