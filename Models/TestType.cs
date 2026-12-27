using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestType
    {
        //PK 
        public int TestTypeId { get; set; }

        //FK(s)
        public int TestCategoryId { get; set; }
        public TestCategory TestCategory { get; set; }
        public int SampleTypeId { get; set; }
        public SampleType SampleType { get; set; }

        //Properties
        [Required(ErrorMessage = "Test name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "Test name must be between 2 and 50 characters.")]
        [Display(Name = "Test Name")]
        public string TestName { get; set; }

        [Required(ErrorMessage = "Units of measurement is required.")]
        [StringLength(50, ErrorMessage = "Units cannot exceed 50 characters.")]
        [Display(Name = "Units of Measurement")]
        public string UnitsOfMeasurement { get; set; }

        [Required(ErrorMessage = "Normal range minimum is required.")]
        [Range(0, 999999.9999,
            ErrorMessage = "Normal range minimum must be between 0 and 999999.9999.")]
        [Precision(18, 4)]
        [Display(Name = "Normal Range Min")]
        public decimal NormalRangeMin { get; set; }

        [Required(ErrorMessage = "Normal range maximum is required.")]
        [Range(0, 999999.9999,
            ErrorMessage = "Normal range maximum must be between 0 and 999999.9999.")]
        [Precision(18, 4)]
        [Display(Name = "Normal Range Max")]
        public decimal NormalRangeMax { get; set; }

        [Required(ErrorMessage = "Turnaround time is required.")]
        [Range(1, 1440,
            ErrorMessage = "Turnaround time must be a whole number between 1 and 1440 minutes (24 hours).")]
        [Display(Name = "Turnaround Time (min)")]
        public int TurnAroundTime { get; set; }

        // ✅ NEW — used for qualitative tests (e.g., "Negative", "Normal", "Non-reactive")
        // If null, the test is treated as numeric (range-based).
        [StringLength(50, ErrorMessage = "Qualitative value cannot exceed 50 characters.")]
        [Display(Name = "Normal Qualitative Value")]
        public string? NormalQualitativeValue { get; set; }

        public bool IsActive { get; set; } = true;

        //Navigation Properties
        public ICollection<TestRequestDetail> TestRequestDetails { get; set; }
        public ICollection<TestTypeConsumable> TestTypeConsumables { get; set; }
        public ICollection<TechnicianTestType> TechnicianTestTypes { get; set; }
    }
}