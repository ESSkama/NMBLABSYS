using System;
using System.Linq;
using NMHL.Models.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace NMHL.Services;

// Add this to the existing PatientLaboratoryReportPdf content ColumnDescriptor.
// It DOES NOT replace the original page header, footer, result tables or branding.
public static class PatientMedicalHistoryPdfSection
{
    public static void AddTo(ColumnDescriptor content, LaboratoryReportViewModel model)
    {
        content.Item().PaddingTop(12).Background("#F5E9ED").Padding(9)
            .Text("Medical History").Bold().FontSize(12).FontColor("#B52B49");
        if (model.MedicalHistory.Count == 0)
        {
            content.Item().PaddingTop(6).Text("No medical history recorded.").FontSize(9);
            return;
        }
        foreach (var group in model.MedicalHistory.GroupBy(x => x.RecordType).OrderBy(x => x.Key))
        {
            content.Item().PaddingTop(9).Text(group.Key + "s").SemiBold().FontSize(10);
            foreach (var item in group.OrderByDescending(x => x.RecordedDate))
            {
                content.Item().BorderBottom(0.5f).BorderColor("#E5E7EB")
                    .PaddingVertical(6).Column(row =>
                    {
                        row.Item().Text(item.Name).Bold().FontSize(9);
                        row.Item().Text(item.Source + " | " + item.DoctorName +
                            " | " + item.RecordedDate.ToString("dd MMM yyyy") +
                            " | " + (item.IsActive ? "Active" : "Inactive"))
                            .FontSize(8).FontColor("#675F65");
                        if (!string.IsNullOrWhiteSpace(item.Details))
                            row.Item().Text(item.Details).FontSize(8);
                    });
            }
        }
    }
}
