using System;
using System.ComponentModel.DataAnnotations;
using NMHL.Models;

namespace NMHL.Models.ViewModels;

// Existing Add Condition/Allergy/Medication forms are not changed.
// This model is only used for correcting a clinician's own saved episode.
public class DoctorClinicalEntryEditViewModel
{
    public long EntryId { get; set; }
    public int PatientId { get; set; }
    public string RecordType { get; set; } = "";
    public string ItemName { get; set; } = "";
    [DataType(DataType.Date)] public DateTime EffectiveDate { get; set; }
    [MaxLength(1000)] public string? Notes { get; set; }
    public AllergySeverity? Severity { get; set; }
    [MaxLength(500)] public string? ReactionDescription { get; set; }
    [DataType(DataType.Date)] public DateTime? FirstReactionDate { get; set; }
    [MaxLength(50)] public string? Dosage { get; set; }
    [MaxLength(50)] public string? Frequency { get; set; }
    [MaxLength(100)] public string? Timing { get; set; }
    [DataType(DataType.Date)] public DateTime? StartDate { get; set; }
    [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
}
