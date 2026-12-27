using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace NMHL.Models.ViewModels;

public enum CatalogueReportType { All, Conditions, Allergies, Medications }
public enum CatalogueReportStatus { All, Active, Inactive }

public class LaboratoryReportFilter : IValidatableObject
{
    [DataType(DataType.Date), Display(Name = "From date")]
    public DateTime? FromDate { get; set; }
    [DataType(DataType.Date), Display(Name = "To date")]
    public DateTime? ToDate { get; set; }
    [EnumDataType(typeof(CatalogueReportType))]
    public CatalogueReportType Catalogue { get; set; }
    [EnumDataType(typeof(CatalogueReportStatus))]
    public CatalogueReportStatus Status { get; set; }
    [StringLength(100), Display(Name = "Category")]
    public string? CategoryKey { get; set; }

    // Patient report selection: All by default, or only selected released test details.
    public string SelectionMode { get; set; } = "All";
    public List<int> SelectedDetailIds { get; set; } = new();
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (FromDate.HasValue != ToDate.HasValue)
            yield return new ValidationResult("Enter both dates, or leave both blank.", new[] { nameof(FromDate), nameof(ToDate) });
        if (FromDate?.Date > ToDate?.Date)
            yield return new ValidationResult("The from date must be on or before the to date.", new[] { nameof(FromDate), nameof(ToDate) });
        if (FromDate?.Date > DateTime.Today || ToDate?.Date > DateTime.Today)
            yield return new ValidationResult("Report dates cannot be in the future.", new[] { nameof(FromDate), nameof(ToDate) });
    }
}

public class PatientReportMedicalEntry
{
    public string RecordType { get; set; } = "";
    public string Source { get; set; } = "";
    public string Name { get; set; } = "";
    public string DoctorName { get; set; } = "";
    public DateTime RecordedDate { get; set; }
    public bool IsActive { get; set; }
    public string Details { get; set; } = "";
}

public class LaboratoryReportViewModel
{
    public LaboratoryReportFilter Filter { get; set; } = new();
    public bool IsPatientReport { get; set; }
    public string PatientName { get; set; } = "";
    public string PatientIdNumber { get; set; } = "";
    public string PatientDateOfBirth { get; set; } = "";
    public string Title => IsPatientReport ? "Laboratory results" : "Medical reference catalogue";
    public string Subject { get; set; } = "Medical reference catalogue";
    public string Description { get; set; } = "";
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public List<LaboratoryReportRow> Rows { get; set; } = new();
    public List<PatientReportSelectableTest> AvailableTests { get; set; } = new();
    public List<PatientReportMedicalEntry> MedicalHistory { get; set; } = new();
    public List<SelectListItem> CategoryOptions { get; set; } = new();
    public string CategoryLabel { get; set; } = "All categories";
    public string DownloadScope { get; set; } = "All filtered entries";
    public string Period => Filter.FromDate.HasValue && Filter.ToDate.HasValue
        ? $"{Filter.FromDate:dd MMM yyyy} to {Filter.ToDate:dd MMM yyyy}" : "All dates";
    public int CategoryCount => Rows.Select(r => (r.Section, r.CategoryId)).Distinct().Count();
    public int FlaggedCount => Rows.Count(r => r.Flag is "Low" or "High" or "Abnormal");
    public int ActiveCount => Rows.Count(r => r.IsActive == true);
}

public class LaboratoryReportRow
{
    public PatientResultContextViewModel? ResultContext { get; set; }
    public int EntryId { get; set; }
    public string EntryKey => Section + ":" + EntryId;
    public string CategoryKey => Section + ":" + CategoryId;
    public int PatientCount { get; set; }
    public string Section { get; set; } = "";
    public int CategoryId { get; set; }
    public string Category { get; set; } = "";
    public bool CategoryActive { get; set; } = true;
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Unit { get; set; } = "";
    public string ReferenceRange { get; set; } = "Not recorded";
    public string Flag { get; set; } = "Not recorded";
    public DateTime Date { get; set; }
    public bool UsesRequestDate { get; set; }
    public int? RequestId { get; set; }
    public string Doctor { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool? IsActive { get; set; }
}

public class PatientReportSelectableTest
{
    public int DetailId { get; set; }
    public int RequestId { get; set; }
    public string RequestNumber { get; set; } = "";
    public string TestName { get; set; } = "";
    public DateTime TestDate { get; set; }
}
