using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Condition
    {
        public int ConditionId { get; set; }

        [Required, MaxLength(100)]
        [Display(Name = "Condition Name")]
        public string ConditionName { get; set; }

        // ✅ Foreign key to CategoryCondition
        [Required(ErrorMessage = "Please select a category")]
        [Display(Name = "Category")]
        public int CategoryConditionId { get; set; }
        public CategoryCondition CategoryCondition { get; set; }

        [MaxLength(500)]
        [Display(Name = "Description")]
        public string Description { get; set; }

        [Display(Name = "Chronic Condition")]
        public bool IsChronic { get; set; }

        // Tracking
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<PatientCondition> PatientConditions { get; set; }
    }
}