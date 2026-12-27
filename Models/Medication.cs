using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Medication
    {
        public int MedicationId { get; set; }

        [Required, MaxLength(100)]
        [Display(Name = "Medication Name")]
        public string MedicationName { get; set; }

        [Required(ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryMedicationId { get; set; }
        public CategoryMedication CategoryMedication { get; set; }

        [MaxLength(500)]
        [Display(Name = "Description")]
        public string Description { get; set; }

        [MaxLength(50)]
        [Display(Name = "Dosage Form")]
        public string DosageForm { get; set; }

        [MaxLength(50)]
        [Display(Name = "Strength")]
        public string Strength { get; set; }

        [MaxLength(50)]
        [Display(Name = "Frequency")]
        public string Frequency { get; set; }

        [MaxLength(100)]
        [Display(Name = "Timing")]
        public string Timing { get; set; }

        // Reference data: known side effects of this drug
        [MaxLength(500)]
        [Display(Name = "Common Side Effects")]
        public string? CommonSideEffects { get; set; }

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<PatientMedication> PatientMedications { get; set; }
    }
}