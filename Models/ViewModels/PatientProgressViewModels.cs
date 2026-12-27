namespace NMHL.Models.ViewModels;
public class PatientRequestProgressViewModel
{
    public int RequestId { get; set; }
    public string RequestNumber { get; set; } = "";
    public TestRequestStatus Status { get; set; }
    public string? CancelReason { get; set; }
    public DateTime? DateCancelled { get; set; }
    public List<PatientTestProgressViewModel> Tests { get; set; } = new();
    public List<ConsultationRequest> Appointments { get; set; } = new();
    public static string RequestLabel(TestRequestStatus status) => status switch
    {
        TestRequestStatus.SamplesReceived => "Samples Received",
        TestRequestStatus.InProgress => "In Progress",
        TestRequestStatus.ReleasedbyDoctor => "Released by Doctor",
        _ => status.ToString()
    };
}
public class PatientTestProgressViewModel
{
    public int DetailId { get; set; }
    public string TestName { get; set; } = "";
    public TestRequestDetailStatus Status { get; set; }
    public VerificationStatus Verification { get; set; }
    public bool CanView { get; set; }
    public string ProgressLabel => CanView ? "Released by Doctor" :
        Status == TestRequestDetailStatus.InProgress ? "In Progress" : Status.ToString();

}
public class PatientInterpretationViewModel
{
    public string PatientFirstName { get; set; } = "";
    public string PatientLastName { get; set; } = "";
    public string PatientIdNumber { get; set; } = "";
    public PatientResultContextViewModel? ResultContext { get; set; }
    public int RequestId { get; set; }
    public string TestName { get; set; } = "";
    public string? Result { get; set; }
    public string? Units { get; set; }
    public string? ReferenceRange { get; set; }
    public string? TechnicianNotes { get; set; }
    public string? VerificationNotes { get; set; }
    public string? DoctorNote { get; set; }
    public string? TechnicianName { get; set; }
}
