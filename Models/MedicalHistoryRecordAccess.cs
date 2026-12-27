using System;
using System.ComponentModel.DataAnnotations;
namespace NMHL.Models;

public class MedicalHistoryRecordAccess
{
    public long MedicalHistoryRecordAccessId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    [MaxLength(30)] public string RecordType { get; set; } = "";
    public long RecordId { get; set; }
    public bool IsGranted { get; set; }
    public DateTime ChangedUtc { get; set; }
    [MaxLength(256)] public string ChangedBy { get; set; } = "";
}
public class MedicalHistoryRecordAccessEvent
{
    public long MedicalHistoryRecordAccessEventId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    [MaxLength(30)] public string RecordType { get; set; } = "";
    public long RecordId { get; set; }
    [MaxLength(30)] public string Action { get; set; } = "";
    [MaxLength(200)] public string RecordName { get; set; } = "";
    public DateTime ChangedUtc { get; set; }
    [MaxLength(256)] public string ChangedBy { get; set; } = "";
}
