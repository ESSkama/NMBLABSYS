using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
namespace NMHL.Models.ViewModels;
public class OfferConsultationViewModel
{
    [Range(1, int.MaxValue)] public int TestRequestId { get; set; }
    [Required, StringLength(300)]
    [Display(Name = "Message to patient")]
    public string PatientMessage { get; set; } = "Please choose an appointment to discuss your tests.";
    public List<DateTime?> ProposedDates { get; set; } = new() { null, null, null };
    [ValidateNever] public string PatientName { get; set; } = "";
    [ValidateNever] public string RequestNumber { get; set; } = "";
}
public static class ConsultationTime
{
    public static string Display(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        .AddHours(2).ToString("dd MMM yyyy HH:mm") + " SAST";
    public static DateTime ToUtc(DateTime local) => new DateTimeOffset(
        DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeSpan.FromHours(2)).UtcDateTime;
}
