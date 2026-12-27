
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models;

// One row per treatment episode. Earlier rows are never overwritten on restart.
public class PatientMedicationCourse
{
    public long PatientMedicationCourseId { get; set; }
    public int PatientId { get; set; }
    public int MedicationId { get; set; }
    [Required, MaxLength(50)] public string Dosage { get; set; } = "";
    [Required, MaxLength(50)] public string Frequency { get; set; } = "";
    [MaxLength(100)] public string? Timing { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? DoctorNote { get; set; }
    public int? PrescribedByDoctorId { get; set; }
    [MaxLength(160)] public string PrescribedByName { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public bool IsCurrent { get; set; } = true;
    public bool IsDiscontinued { get; set; }
    public DateTime? DiscontinuedUtc { get; set; }
    public int? DiscontinuedByDoctorId { get; set; }
    [MaxLength(1000)] public string? DiscontinuedReason { get; set; }
}
