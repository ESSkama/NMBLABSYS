using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    public class ManageAllergiesViewModel
    {
        public List<CategoryAllergyWithCountViewModel> Categories { get; set; }
        public List<AllergyWithCategoryViewModel> AllAllergies { get; set; }
        public int? SelectedCategoryId { get; set; }
    }

    public class CategoryAllergyWithCountViewModel
    {
        public int CategoryAllergyId { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }
        public bool IsActive { get; set; }
        public int AllergyCount { get; set; }
    }

    public class AllergyWithCategoryViewModel
    {
        public int AllergyId { get; set; }
        public string AllergyName { get; set; }
        public string Description { get; set; }
        public string? CommonReactions { get; set; }
        public bool IsActive { get; set; }
        public int CategoryAllergyId { get; set; }
        public string CategoryName { get; set; }
        public int PatientCount { get; set; }
    }
}