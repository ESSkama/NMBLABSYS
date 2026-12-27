using System;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class PatientClinicalEntryAudit
    {
        [Key]
        public long PatientClinicalEntryAuditId { get; set; }
        public long DoctorClinicalEntryId { get; set; }
        public int PatientId { get; set; }
        [Required, StringLength(50)]
        public string Action { get; set; } = "";
        public DateTime ChangedAtUtc { get; set; }
        [Required, StringLength(450)]
        public string ChangedByIdentityUserId { get; set; } = "";
        [Required]
        public string BeforeJson { get; set; } = "";
        [Required]
        public string AfterJson { get; set; } = "";
    }
}
