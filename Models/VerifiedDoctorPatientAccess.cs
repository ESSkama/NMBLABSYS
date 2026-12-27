using System;

namespace NMHL.Models;

// Proof of doctor/patient identity verification; not consent to read history.
public class VerifiedDoctorPatientAccess
{
    public long VerifiedDoctorPatientAccessId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public DateTime VerifiedUtc { get; set; }
}
