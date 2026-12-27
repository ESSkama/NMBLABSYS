using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class PatientAllergy
    {
        public int PatientAllergyId { get; set; }

        public int PatientId { get; set; }
        public Patient Patient { get; set; }

        public int AllergyId { get; set; }
        public Allergy Allergy { get; set; }

        public AllergySeverity Severity { get; set; }
        public string? ReactionDescription { get; set; }

        [DataType(DataType.Date)]
        public DateTime? FirstReactionDate { get; set; }

        public string? DiagnosedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Soft Delete Properties
        public DateTime? DeactivatedDate { get; set; }
        public string? DeactivatedReason { get; set; }

        // Tracking Properties
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string? CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
    }
}