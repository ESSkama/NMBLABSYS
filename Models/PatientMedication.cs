using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class PatientMedication
    {
        public int PatientMedicationId { get; set; }

        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        public int MedicationId { get; set; }
        public Medication Medication { get; set; }

        [Required, MaxLength(50)]
        public string Dosage { get; set; }

        [Required, MaxLength(50)]
        public string Frequency { get; set; }

        [MaxLength(100)]
        public string? Timing { get; set; }

        public DateTime StartDate { get; set; } = DateTime.Now;
        public DateTime? EndDate { get; set; }
        public string? Notes { get; set; }
        public string? PrescribedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Soft delete
        public DateTime? DiscontinuedDate { get; set; }
        public string? DiscontinuedReason { get; set; }

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string? CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
    }
}