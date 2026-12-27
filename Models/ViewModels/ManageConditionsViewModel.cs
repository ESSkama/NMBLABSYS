using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    public class ManageConditionsViewModel
    {
        public List<CategoryWithCountViewModel> Categories { get; set; }
        public List<ConditionWithCategoryViewModel> AllConditions { get; set; }
        public int? SelectedCategoryId { get; set; }
        public string SelectedCategoryName { get; set; }
    }

    public class CategoryWithCountViewModel
    {
        public int CategoryConditionId { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }
        public bool IsActive { get; set; }
        public int ConditionCount { get; set; }
    }

    public class ConditionWithCategoryViewModel
    {
        public int ConditionId { get; set; }
        public string ConditionName { get; set; }
        public string Description { get; set; }
        public bool IsChronic { get; set; }
        public bool IsActive { get; set; }
        public int CategoryConditionId { get; set; }
        public string CategoryName { get; set; }
        public int PatientCount { get; set; }
    }
}