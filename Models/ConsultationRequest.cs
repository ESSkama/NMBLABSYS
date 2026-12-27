using System.ComponentModel.DataAnnotations;
namespace NMHL.Models;
public enum ConsultationStatus { Pending, Confirmed, Cancelled }
public class ConsultationRequest
{
    public int ConsultationRequestId { get; set; }
    public int TestRequestId { get; set; }
    public TestRequest TestRequest { get; set; } = null!;
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public ConsultationStatus Status { get; set; }
    [MaxLength(300)] public string PatientMessage { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime? ConfirmedStartUtc { get; set; }
    public int? SelectedOptionId { get; set; }
    public DateTime? RespondedUtc { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<ConsultationOption> Options { get; set; } = new();
}
public class ConsultationOption
{
    public int ConsultationOptionId { get; set; }
    public int ConsultationRequestId { get; set; }
    public ConsultationRequest ConsultationRequest { get; set; } = null!;
    public DateTime StartUtc { get; set; }
}
