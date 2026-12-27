using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class PatientCondition
    {
        public int PatientConditionId { get; set; }

        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        public int ConditionId { get; set; }
        public Condition Condition { get; set; }

        public DateTime DiagnosisDate { get; set; } = DateTime.Now;
        public bool IsActive { get; set; } = true;
        public string? DiagnosedBy { get; set; }

        // Optional, patient-specific clinical information about this diagnosis.
        [MaxLength(1000)]
        public string? Notes { get; set; }

        // Soft Delete
        public DateTime? DiscontinuedDate { get; set; }
        public string? DiscontinuedReason { get; set; }

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string? CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
    }
}