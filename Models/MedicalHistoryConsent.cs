using System;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models;

// Independent of selective access to released laboratory test results.
public class MedicalHistoryConsent
{
    public long MedicalHistoryConsentId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    [Required, MaxLength(20)] public string Status { get; set; } = "Pending";
    public DateTime RequestedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedUtc { get; set; }
    public DateTime? RevokedUtc { get; set; }
    public Patient Patient { get; set; } = null!;
    public Doctor Doctor { get; set; } = null!;
}
