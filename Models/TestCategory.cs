using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestCategory
    {
        public int TestCategoryId { get; set; }

        [Required(ErrorMessage = "Category name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "Category name must be between 2 and 50 characters.")]
        public string CategoryName { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(250, MinimumLength = 2,
            ErrorMessage = "Description must be between 2 and 250 characters.")]
        public string Description { get; set; }

        public bool IsActive { get; set; } = true;

        // Navigation Properties
        public ICollection<TestType> TestTypes { get; set; }
    }
}