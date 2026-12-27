using System.ComponentModel.DataAnnotations;
using NMHL.Models;

namespace NMHL.Models.ViewModels;

public class DoctorClinicalEventViewModel
{
    public string EventType { get; set; } = "";
    public string ActorName { get; set; } = "";
    public DateTime OccurredUtc { get; set; }
    public DateTime? EffectiveDate { get; set; }
    public string? Reason { get; set; }
    public string? Details { get; set; }
}
public class DoctorMedicationCourseViewModel
{
    public string PrescribedByName { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string Dosage { get; set; } = "";
    public string Frequency { get; set; } = "";
    public string? Timing { get; set; }
    public string? DoctorNote { get; set; }
    public bool IsCurrent { get; set; }
    public bool IsDiscontinued { get; set; }
    public DateTime? DiscontinuedUtc { get; set; }
    public string? DiscontinuedReason { get; set; }
}
public class DoctorEditConditionViewModel
{
    public int PatientId { get; set; }
    public int ConditionId { get; set; }
    public string ConditionName { get; set; } = "";
    [Required, DataType(DataType.Date)] public DateTime DiagnosisDate { get; set; }
    [MaxLength(1000)] public string? Notes { get; set; }
}
public class DoctorEditAllergyViewModel
{
    public int PatientId { get; set; }
    public int AllergyId { get; set; }
    public string AllergyName { get; set; } = "";
    [Required] public AllergySeverity Severity { get; set; }
    [MaxLength(500)] public string? ReactionDescription { get; set; }
    [DataType(DataType.Date)] public DateTime? FirstReactionDate { get; set; }
}
public class DoctorEditMedicationViewModel
{
    public int PatientId { get; set; }
    public int MedicationId { get; set; }
    public string MedicationName { get; set; } = "";
    [Required, MaxLength(50)] public string Dosage { get; set; } = "";
    [Required, MaxLength(50)] public string Frequency { get; set; } = "";
    [Required, MaxLength(100)] public string Timing { get; set; } = "";
    [Required, DataType(DataType.Date)] public DateTime StartDate { get; set; }
    [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
}
public class DoctorReactivateConditionViewModel
{
    public int PatientId { get; set; }
    public int ConditionId { get; set; }
    public string ConditionName { get; set; } = "";
    [Required, DataType(DataType.Date), Display(Name = "New confirmation date")]
    public DateTime EffectiveDate { get; set; } = DateTime.Today;
    [Required, MaxLength(1000), Display(Name = "Reason for reactivation")]
    public string Reason { get; set; } = "";
}
public class DoctorReactivateAllergyViewModel
{
    public int PatientId { get; set; }
    public int AllergyId { get; set; }
    public string AllergyName { get; set; } = "";
    [Required, DataType(DataType.Date)] public DateTime EffectiveDate { get; set; } = DateTime.Today;
    [Required] public AllergySeverity Severity { get; set; }
    [MaxLength(500)] public string? NewReactionDescription { get; set; }
    [Required, MaxLength(1000)] public string Reason { get; set; } = "";
}
public class DoctorRestartMedicationViewModel
{
    public int PatientId { get; set; }
    public int MedicationId { get; set; }
    public string MedicationName { get; set; } = "";
    public string Dosage { get; set; } = "";
    public string Frequency { get; set; } = "";
    public string? Timing { get; set; }
    [Required, DataType(DataType.Date)] public DateTime StartDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
    [Required, MaxLength(2000), Display(Name = "Doctor's restart note")]
    public string DoctorNote { get; set; } = "";
}
public class DoctorClinicalUpdateViewModel
{
    public int PatientId { get; set; }
    public int CatalogueItemId { get; set; }
    public string RecordType { get; set; } = "";
    public string RecordName { get; set; } = "";
    [Required, DataType(DataType.Date)] public DateTime EffectiveDate { get; set; } = DateTime.Today;
    [Required, MaxLength(1000), Display(Name = "Clinical update")]
    public string Note { get; set; } = "";
}
