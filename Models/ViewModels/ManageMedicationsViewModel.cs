using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    public class ManageMedicationsViewModel
    {
        public List<CategoryMedicationWithCountViewModel> Categories { get; set; }
        public List<MedicationWithCategoryViewModel> AllMedications { get; set; }
        public int? SelectedCategoryId { get; set; }
    }

    public class CategoryMedicationWithCountViewModel
    {
        public int CategoryMedicationId { get; set; }
        public string CategoryName { get; set; }
        public string Description { get; set; }
        public bool IsActive { get; set; }
        public int MedicationCount { get; set; }
    }

    public class MedicationWithCategoryViewModel
    {
        public int MedicationId { get; set; }
        public string MedicationName { get; set; }
        public string Description { get; set; }
        public string DosageForm { get; set; }
        public string Strength { get; set; }
        public string Frequency { get; set; }
        public string Timing { get; set; }
        public string? CommonSideEffects { get; set; }
        public bool IsActive { get; set; }
        public int CategoryMedicationId { get; set; }
        public string CategoryName { get; set; }
        public int PatientCount { get; set; }
    }
}