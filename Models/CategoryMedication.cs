using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class CategoryMedication
    {
        public int CategoryMedicationId { get; set; }

        [Required, MaxLength(50)]
        [Display(Name = "Category Name")]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Category names must contain letters; numbers and common punctuation are allowed. The first letter must be uppercase.")]
        public string CategoryName { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [NMHL.Validation.AdminField("text", ErrorMessage = "Description must contain letters and its first letter must be uppercase.")]
        [MaxLength(200)]
        [Display(Name = "Description")]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string Description { get; set; } = string.Empty;

        [Display(Name = "Is Active")]
        public bool IsActive { get; set; } = true;

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }

        // Navigation
        public ICollection<Medication> Medications { get; set; }
    }
}