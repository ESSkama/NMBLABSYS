using System;
using System.ComponentModel.DataAnnotations;
namespace NMHL.Models.ViewModels
{
    public class PatientClinicalDeleteViewModel
    {
        public long Id { get; set; }
        public string RecordType { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public DateTime RecordedUtc { get; set; }
        public bool IsActive { get; set; }
        public bool Confirmed { get; set; }
    }
}
