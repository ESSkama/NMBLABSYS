namespace NMHL.Models.ViewModels;

// Rendering-only model for one unified clinical-history category.
// Access control and filtering remain in DoctorController.PatientDetails.
public sealed class DoctorClinicalEntryRowsViewModel
{
    public DoctorPatientDetailsViewModel Page { get; set; } = null!;
    public string RecordType { get; set; } = string.Empty;
}
