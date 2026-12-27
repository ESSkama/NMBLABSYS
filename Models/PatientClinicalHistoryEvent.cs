using System.ComponentModel.DataAnnotations;

namespace NMHL.Models;

// Append-only record of a clinical change. The existing patient medical-history
// tables remain the current-state projection; events preserve earlier facts.
public class PatientClinicalHistoryEvent
{
    public long PatientClinicalHistoryEventId { get; set; }
    public int PatientId { get; set; }
    [Required, MaxLength(20)] public string RecordType { get; set; } = ""; // Condition, Allergy, Medication
    public int CatalogueItemId { get; set; }
    [Required, MaxLength(32)] public string EventType { get; set; } = "";
    public int? DoctorId { get; set; }
    [MaxLength(160)] public string ActorName { get; set; } = "";
    public DateTime OccurredUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveDate { get; set; }
    [MaxLength(1000)] public string? Reason { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}
