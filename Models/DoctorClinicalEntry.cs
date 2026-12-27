using System;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models;

// A clinician's independently captured episode. This does not replace or mutate
// another clinician's PatientCondition/PatientAllergy/PatientMedication rows.
public class DoctorClinicalEntry
{
    public long DoctorClinicalEntryId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    [Required, MaxLength(20)] public string RecordType { get; set; } = "";
    public int CatalogueItemId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime EffectiveDate { get; set; }
    public DateTime RecordedUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(1000)] public string? Notes { get; set; }
    public AllergySeverity? Severity { get; set; }
    [MaxLength(500)] public string? ReactionDescription { get; set; }
    public DateTime? FirstReactionDate { get; set; }
    [MaxLength(50)] public string? Dosage { get; set; }
    [MaxLength(50)] public string? Frequency { get; set; }
    [MaxLength(100)] public string? Timing { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public DateTime? DeactivatedUtc { get; set; }
    [MaxLength(1000)] public string? DeactivationReason { get; set; }
    public Patient Patient { get; set; } = null!;
    public Doctor Doctor { get; set; } = null!;
}

// A separate append-only audit for clinician-owned episodes, keyed to the episode
// so different doctors' same-catalogue-item entries never get mixed up.
public class DoctorClinicalEntryEvent
{
    public long DoctorClinicalEntryEventId { get; set; }
    public long DoctorClinicalEntryId { get; set; }
    public int ActorDoctorId { get; set; }
    [Required, MaxLength(30)] public string Action { get; set; } = "";
    public DateTime OccurredUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(1000)] public string? Reason { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DoctorClinicalEntry Entry { get; set; } = null!;
}
