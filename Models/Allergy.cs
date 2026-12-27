using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Allergy
    {
        public int AllergyId { get; set; }

        [Required, MaxLength(100)]
        [Display(Name = "Allergy Name")]
        public string AllergyName { get; set; }

        // Foreign key to CategoryAllergy
        [Required(ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryAllergyId { get; set; }
        public CategoryAllergy CategoryAllergy { get; set; }

        [MaxLength(500)]
        [Display(Name = "Description")]
        public string Description { get; set; }

        // Reference data: what this allergen typically causes
        [MaxLength(500)]
        [Display(Name = "Common Reactions")]
        public string? CommonReactions { get; set; }

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<PatientAllergy> PatientAllergies { get; set; }
    }
}