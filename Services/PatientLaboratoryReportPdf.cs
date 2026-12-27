using System;
using System.Linq;
using NMHL.Models.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NMHL.Services;

// Presentation only: the controllers supply owned, completed and doctor-released results.
// Kept separate so the approved Admin catalogue layout is unaffected.
public static class PatientLaboratoryReportPdf
{
    private const string Ink = "#393438";
    private const string Muted = "#696168";
    private const string Accent = "#B93655";
    private const string Line = "#E7DFE3";
    private const string Soft = "#FCF5F7";
    private const string Logo = """
        <svg xmlns="http://www.w3.org/2000/svg" width="40" height="48" viewBox="0 0 40 48">
          <path d="M20 3C16 11 5 21 5 30a15 15 0 0 0 30 0C35 21 24 11 20 3Z" fill="#B93655"/>
          <path d="M12 30a8 8 0 0 0 8 8" fill="none" stroke="#fff3f6" stroke-width="2" stroke-linecap="round"/>
          <circle cx="26" cy="25" r="3" fill="#e35d6c"/>
        </svg>
        """;

    public static byte[] Generate(LaboratoryReportViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var rows = model.Rows.OrderBy(r => r.Category).ThenBy(r => r.Name).ThenBy(r => r.Date).ThenBy(r => r.EntryId).ToList();
        // Report-local numbering links notes to table rows without exposing database keys.
        var reportNumbers = rows.Select((row, index) => new { row, Number = index + 1 }).ToDictionary(x => x.row, x => x.Number);
        var history = rows.Select(r => r.ResultContext).FirstOrDefault(c => c != null);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(34);
            page.DefaultTextStyle(s => s.FontSize(9).FontColor(Ink));
            page.Header().PaddingBottom(14).Column(header =>
            {
                header.Item().Row(row =>
                {
                    row.ConstantItem(28).Height(34).Svg(Logo).FitArea();
                    row.RelativeItem().PaddingLeft(10).Column(brand =>
                    {
                        brand.Item().Text("HemaLab").FontSize(22).Bold().FontColor(Accent);
                        brand.Item().Text("Science with care").FontSize(8).FontColor(Muted);
                    });
                    row.ConstantItem(235).AlignRight().Column(contact =>
                    {
                        contact.Item().Text("Nelson Mandela Bay Haematology Diagnostic Laboratories").FontSize(8).SemiBold();
                        contact.Item().Text("18 Marrow Lane, Summerstrand").FontSize(8).FontColor(Muted);
                        contact.Item().Text("Gqeberha, Eastern Cape, 6001, South Africa").FontSize(8).FontColor(Muted);
                        contact.Item().Text("041 000 0000  |  support@hemalab.com").FontSize(8).FontColor(Muted);
                    });
                });
                header.Item().PaddingTop(12).BorderTop(1.5f).BorderColor(Accent).PaddingTop(10).Row(row =>
                {
                    row.RelativeItem().Text("Laboratory results report").FontSize(17).SemiBold();
                    row.ConstantItem(100).AlignRight().PaddingTop(5).Text("CONFIDENTIAL").FontSize(8).FontColor(Muted);
                });
                header.Item().PaddingTop(5)
     .Text(Present(model.PatientName) + "  |  Generated " +
           model.GeneratedAt.ToString("dd MMM yyyy HH:mm"))
     .FontSize(8).FontColor(Muted);
            });
            page.Content().Column(content =>
            {
                content.Spacing(14);
                content.Item().Background(Soft).Padding(12).Column(patient =>
                {
                    patient.Spacing(7);
                    patient.Item().Text("PATIENT DETAILS").FontSize(8).SemiBold().FontColor(Accent);
                    patient.Item().Row(row =>
                    {
                        row.RelativeItem(2).Column(c => Field(c, "Name and surname", model.PatientName));
                        row.RelativeItem().Column(c => Field(c, "ID number", model.PatientIdNumber));
                    });
                    patient.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c => Field(c, "Date of birth", model.PatientDateOfBirth));
                        row.RelativeItem().Column(c => Field(c, "Age", history?.Age));
                        row.RelativeItem().Column(c => Field(c, "Result period", model.Period));
                    });
                });
                content.Item().Column(summary =>
                {
                    summary.Spacing(4);
                    summary.Item().Text(model.Description).FontSize(9);
                    summary.Item().Text($"{rows.Count} released results  •  {model.CategoryCount} categories  •  {model.FlaggedCount} flagged results").FontSize(8).FontColor(Muted);
                });
                // Current patient- and doctor-recorded conditions, allergies and medications.
                // Use report model data rather than ResultContext, which may be empty
                // even when a doctor has recorded medical history.
                PatientMedicalHistoryPdfSection.AddTo(content, model);
                if (rows.Count == 0)
                    content.Item().Border(0.5f).BorderColor(Line).Padding(14).Text("No doctor-released results match the selected period.");
                foreach (var category in rows.GroupBy(r => new { r.CategoryId, r.Category }))
                {
                    content.Item().EnsureSpace(100).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.4f); c.RelativeColumn(1.4f); c.RelativeColumn(1.5f); c.RelativeColumn(1); c.RelativeColumn(1.2f);
                        });
                        table.Header(h =>
                        {
                            h.Cell().ColumnSpan(5).PaddingBottom(8).Text(category.Key.Category).FontSize(12).SemiBold().FontColor(Accent);
                            foreach (var title in new[] { "Test / report item", "Result", "Reference range", "Lab flag", "Test date" })
                                h.Cell().Background(Soft).Padding(7).Text(title).FontSize(8).SemiBold();
                        });
                        foreach (var result in category)
                        {
                            Cell(table.Cell()).Column(c =>
                            {
                                c.Item().Text(result.Name).SemiBold();
                                c.Item().PaddingTop(3).Text("Report item " + reportNumbers[result]).FontSize(7).FontColor(Muted);
                            });
                            Cell(table.Cell()).Column(c =>
                            {
                                c.Item().Text(Present(result.Value)).SemiBold();
                                if (!string.IsNullOrWhiteSpace(result.Unit)) c.Item().Text(result.Unit).FontSize(8).FontColor(Muted);
                            });
                            Cell(table.Cell()).Text(Present(result.ReferenceRange)).FontSize(8);
                            Cell(table.Cell()).Text(Present(result.Flag)).FontSize(8);
                            Cell(table.Cell()).Text(result.Date.ToString("dd MMM yyyy") + (result.UsesRequestDate ? " *" : "")).FontSize(8);
                        }
                    });
                }
                if (rows.Any(r => r.UsesRequestDate))
                    content.Item().Text("* Completion date was not recorded; the request date is shown instead.").FontSize(8).FontColor(Muted);
                if (rows.Count > 0)
                {
                    content.Item().EnsureSpace(80).Column(intro =>
                    {
                        intro.Item().Text("Clinical notes").FontSize(13).SemiBold();
                        intro.Item().PaddingTop(4).Text("Report item numbers link these notes to the results above and apply only to this document.").FontSize(8).FontColor(Muted);
                    });
                    foreach (var result in rows)
                    {
                        // No fixed height or ShowEntire: lengthy notes can continue onto another page.
                        content.Item().EnsureSpace(90).Column(notes =>
                        {
                            notes.Spacing(6);
                            notes.Item().Background(Soft).Padding(8).Column(title =>
                            {
                                title.Item().Text(result.Name + "  |  Report item " + reportNumbers[result]).SemiBold();
                                title.Item().PaddingTop(3).Text(result.Date.ToString("dd MMM yyyy") + (result.UsesRequestDate ? " (request date)" : "")).FontSize(8).FontColor(Muted);
                            });
                            notes.Item().Text("Ordering doctor: " + Present(result.Doctor)).FontSize(8);
                            if (result.ResultContext != null && result.ResultContext.Notes.Any())
                            {
                                foreach (var group in result.ResultContext.Notes.GroupBy(n => n.Heading))
                                {
                                    notes.Item().EnsureSpace(40).Text(group.Key).FontSize(9).SemiBold();
                                    foreach (var author in group.GroupBy(n => n.Author))
                                    {
                                        notes.Item().Text(Present(author.Key)).FontSize(8).SemiBold().FontColor(Muted);
                                        foreach (var note in author.Select(n => n.Text).Distinct())
                                            notes.Item().Text(Present(note)).FontSize(9);
                                    }
                                }
                            }
                            else notes.Item().Text(string.IsNullOrWhiteSpace(result.Notes) ? "No clinical notes recorded for this result." : result.Notes).FontSize(9);
                        });
                    }
                }
                content.Item().BorderTop(0.5f).BorderColor(Line).PaddingTop(10).Column(end =>
                {
                    end.Item().Text("End of report").SemiBold().FontSize(8);
                });
            });
            page.Footer().PaddingTop(12).BorderTop(0.5f).BorderColor(Line).PaddingTop(7).Row(row =>
            {
                row.RelativeItem().Text("HemaLab  •  Confidential patient report").FontSize(8).FontColor(Muted);
                row.ConstantItem(90).AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(8).FontColor(Muted));
                    t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages();
                });
            });
        })).GeneratePdf();
    }
    private static string Present(string? value) => string.IsNullOrWhiteSpace(value) ? "Not recorded" : value.Trim();
    private static IContainer Cell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Line).PaddingVertical(9).PaddingHorizontal(7);
    private static void Field(ColumnDescriptor c, string label, string? value)
    {
        c.Item().Text(label).FontSize(8).FontColor(Muted);
        c.Item().PaddingTop(3).Text(Present(value)).SemiBold();
    }
    private static void History(ColumnDescriptor c, string label, string value)
    {
        c.Item().Row(row =>
        {
            row.ConstantItem(78).Text(label).FontSize(8).SemiBold();
            row.RelativeItem().Text(value).FontSize(8);
        });
    }
}
