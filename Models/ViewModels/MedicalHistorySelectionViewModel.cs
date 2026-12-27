using System.Collections.Generic;
namespace NMHL.Models.ViewModels;

public class MedicalHistorySelectableRecordViewModel
{
    public string Key { get; set; } = "";
    public string RecordType { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsGranted { get; set; }
}
public class MedicalHistorySelectionViewModel
{
    public int DoctorId { get; set; }
    public string DoctorName { get; set; } = "";
    public List<string> SelectedKeys { get; set; } = new();
    public List<MedicalHistorySelectableRecordViewModel> Records { get; set; } = new();
    public bool SelectAllRecords { get; set; }
    public bool RevokeAllRecords { get; set; }
    public bool HasLegacyFullAccess { get; set; }
}
