using System;
using System.Linq;
using NMHL.Models.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NMHL.Services;

// Patient report only. Keeps medical history separate from released test results.
public static class HemaLabCombinedPatientPdf
{
    private const string Crimson = "#B52B49";
    private const string Soft = "#F8ECEF";
    private const string Text = "#253040";
    private const string Muted = "#586174";

    public static byte[] Generate(LaboratoryReportViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            page.DefaultTextStyle(t => t.FontSize(9).FontColor(Text));
            page.Header().Column(header =>
            {
                header.Item().Row(row =>
                {
                    row.RelativeItem().Text("HemaLab").Bold().FontSize(19).FontColor(Crimson);
                    row.ConstantItem(105).AlignRight().Text("CONFIDENTIAL").Bold().FontSize(8);
                });
                header.Item().PaddingTop(4).Text("Nelson Mandela Bay Haematology Diagnostic Laboratories").FontSize(9);
                header.Item().PaddingTop(9).Background(Crimson).Padding(9)
                    .Text("Patient Medical History & Laboratory Results").Bold().FontSize(13).FontColor(Colors.White);
            });
            page.Content().PaddingVertical(14).Column(body =>
            {
                body.Spacing(12);
                body.Item().Background(Soft).Padding(12).Column(info =>
                {
                    info.Spacing(4);
                    info.Item().Text("Patient: " + model.PatientName).SemiBold();
                    info.Item().Text("Date of birth: " + model.PatientDateOfBirth);
                    info.Item().Text("Generated: " + model.GeneratedAt.ToString("dd MMM yyyy HH:mm"));
                    info.Item().Text("Laboratory result period: " + model.Period);
                });

                body.Item().Text("Medical History Recorded by Doctors").Bold().FontSize(12).FontColor(Crimson);
                body.Item().Text("Recorded conditions, allergies and medications. This section is not restricted by the laboratory result date range.").FontSize(8).FontColor(Muted);
                if (model.MedicalHistory.Count == 0)
                    body.Item().Text("No doctor-entered medical history has been recorded.");
                else
                {
                    foreach (var group in model.MedicalHistory.GroupBy(e => e.RecordType).OrderBy(g => g.Key))
                    {
                        body.Item().Text(group.Key + (group.Count() == 1 ? "" : "s")).Bold().FontSize(10);
                        foreach (var entry in group)
                        {
                            body.Item().BorderBottom(0.5f).BorderColor("#E5E7EB").PaddingVertical(6).Column(c =>
                            {
                                c.Item().Row(row =>
                                {
                                    row.RelativeItem().Text(entry.Name).SemiBold();
                                    row.ConstantItem(70).AlignRight().Text(entry.IsActive ? "Active" : "Inactive").FontSize(8);
                                });
                                c.Item().Text(entry.DoctorName + "  |  Recorded " + entry.RecordedDate.ToString("dd MMM yyyy")).FontSize(8).FontColor(Muted);
                                if (!string.IsNullOrWhiteSpace(entry.Details))
                                    c.Item().Text("Notes: " + entry.Details).FontSize(8);
                            });
                        }
                    }
                }

                body.Item().PaddingTop(6).Text("Laboratory Results").Bold().FontSize(12).FontColor(Crimson);
                body.Item().Text($"{model.Rows.Count} released results  |  {model.CategoryCount} test categories  |  {model.FlaggedCount} flagged").FontSize(9);
                if (!model.Rows.Any())
                    body.Item().Text("No completed, verified and doctor-released results match the selected period.");
                else
                {
                    foreach (var group in model.Rows.GroupBy(r => r.Category).OrderBy(g => g.Key))
                    {
                        body.Item().Background(Soft).Padding(7).Text(group.Key).SemiBold().FontSize(10);
                        foreach (var result in group)
                        {
                            body.Item().BorderBottom(0.5f).BorderColor("#E5E7EB").PaddingVertical(7).Column(c =>
                            {
                                c.Spacing(3);
                                c.Item().Text(result.Name).Bold();
                                c.Item().Text("Result: " + result.Value + (string.IsNullOrWhiteSpace(result.Unit) ? "" : " " + result.Unit));
                                c.Item().Text("Reference range: " + result.ReferenceRange + "  |  Laboratory flag: " + result.Flag);
                                c.Item().Text("Test date: " + result.Date.ToString("dd MMM yyyy") + (result.UsesRequestDate ? " (request date used)" : "") + "  |  Doctor: " + result.Doctor).FontSize(8).FontColor(Muted);
                                if (!string.IsNullOrWhiteSpace(result.Notes)) c.Item().Text("Notes: " + result.Notes).FontSize(8);
                                if (result.ResultContext != null)
                                {
                                    c.Item().Text("Patient context and clinical notes").SemiBold().FontSize(8);
                                    foreach (var line in result.ResultContext.ReportLines())
                                        c.Item().Text(line).FontSize(8);
                                }
                            });
                        }
                    }
                }
                body.Item().PaddingTop(12).AlignCenter().Text("End of report").FontSize(9).FontColor(Muted);
            });
            page.Footer().BorderTop(1).BorderColor(Crimson).PaddingTop(6).Row(row =>
            {
                row.RelativeItem().Text("HemaLab | Confidential patient report").FontSize(8);
                row.ConstantItem(75).AlignRight().Text(t =>
                {
                    t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
                });
            });
        })).GeneratePdf();
    }
}
