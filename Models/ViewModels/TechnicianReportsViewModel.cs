using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NMHL.Models.ViewModels
{
    public class TechnicianReportsViewModel : IValidatableObject
    {
        // Dates selected by the technician.
        [Required(ErrorMessage = "Please select a start date.")]
        [DataType(DataType.Date)]
        [Display(Name = "From date")]
        public DateTime? FromDate { get; set; }

        [Required(ErrorMessage = "Please select an end date.")]
        [DataType(DataType.Date)]
        [Display(Name = "To date")]
        public DateTime? ToDate { get; set; }

        // The controller supplies the report data.
        // Report data cannot be submitted through the form.
        [BindNever]
        [ValidateNever]
        public TechnicianReportData? Report { get; set; }

        // Ensure the selected date range is valid.
        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (FromDate.HasValue &&
                ToDate.HasValue &&
                FromDate.Value.Date > ToDate.Value.Date)
            {
                yield return new ValidationResult(
                    "The end date must be on or after the start date.",
                    new[] { nameof(ToDate) });
            }
        }
    }

    // Information displayed in the preview and PDF.
    public class TechnicianReportData
    {
        public string TechnicianName { get; set; } = string.Empty;

        public string EmployeeNumber { get; set; } = string.Empty;

        public DateTime FromDate { get; set; }

        public DateTime ToDate { get; set; }

        public DateTime GeneratedAt { get; set; }

        public List<TechnicianReportCategory> Categories { get; set; }
            = new();

        public int TotalTests =>
            Categories.Sum(category => category.Tests.Count);

        public int TotalCategories => Categories.Count;
    }

    // One category containing its completed tests.
    public class TechnicianReportCategory
    {
        public int TestCategoryId { get; set; }

        public string CategoryName { get; set; } = string.Empty;

        public List<TechnicianReportTest> Tests { get; set; }
            = new();

        public int TotalTests => Tests.Count;
    }

    // One completed test.
    // No patient information is included.
    // One completed test.
    public class TechnicianReportTest
    {
        public int TestRequestDetailId { get; set; }

        public int TestRequestId { get; set; }

        public int TestCategoryId { get; set; }

        public string CategoryName { get; set; } = string.Empty;

        public string TestName { get; set; } = string.Empty;

        public DateTime CompletedAt { get; set; }

        public bool IsVerified { get; set; }

        // NEW — used by the PDF only
        public string RequestNumber { get; set; } = string.Empty;
        public ResultFlag? ResultFlag { get; set; }
        public bool? IsAbnormal { get; set; }

        public string VerificationLabel =>
            IsVerified
                ? "Verified"
                : "Awaiting verification";
    }
}