using System;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // Edits a clinician-recorded entry from the Patient Medical History subsystem.
    public class PatientDoctorClinicalEditViewModel
    {
        public long Id { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Select a category.")]
        public int CategoryId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Select a medical entry.")]
        public int CatalogueItemId { get; set; }
        public System.Collections.Generic.List<ClinicalCategoryOption> AvailableCategories { get; set; } = new();
        public System.Collections.Generic.List<ClinicalCatalogueOption> AvailableItems { get; set; } = new();
        public string RecordType { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public DateTime RecordedUtc { get; set; }

        [Required]
        [DataType(DataType.Date)]
        public DateTime EffectiveDate { get; set; }

        public bool IsActive { get; set; }

        [StringLength(2000)]
        public string? Notes { get; set; }
        public string? Severity { get; set; }

        [StringLength(500)]
        public string? ReactionDescription { get; set; }

        [StringLength(100)]
        public string? Dosage { get; set; }

        [StringLength(100)]
        public string? Frequency { get; set; }

        [StringLength(100)]
        public string? Timing { get; set; }

        [DataType(DataType.Date)]
        public DateTime? StartDate { get; set; }

        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }
    }
    public class ClinicalCategoryOption
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }
    public class ClinicalCatalogueOption
    {
        public int Id { get; set; }
        public int CategoryId { get; set; }
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
    }
}
