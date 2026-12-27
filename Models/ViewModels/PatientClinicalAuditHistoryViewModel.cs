using System;
using System.Collections.Generic;
using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    public class PatientClinicalAuditHistoryViewModel
    {
        public Dictionary<int, string> CatalogueNames { get; set; } = new();
        public long EntryId { get; set; }
        public string RecordType { get; set; } = "";
        public string ItemName { get; set; } = "";
        public string DoctorName { get; set; } = "";
        public DateTime RecordedUtc { get; set; }
        public string CurrentJson { get; set; } = "";
        public List<PatientClinicalEntryAudit> Changes { get; set; } = new();
    }
}
