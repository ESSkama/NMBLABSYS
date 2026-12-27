using System;
using System.Linq;
using NMHL.Models.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NMHL.Services;

// Shared by the Admin report, patient period report and individual-result download.
public static class LaboratoryReportPdf
{
    private const string Ink = "#383237";
    private const string Rose = "#F5E9ED";
    private const string Crimson = "#B52B49";
    private const string Muted = "#675F65";
    private const string Paper = "#FAF7F8";
    private const string Organisation = "Nelson Mandela Bay Haematology Diagnostic Laboratories";

    private const string Address = "18 Marrow Lane, Summerstrand";
    private const string Location = "Gqeberha, Eastern Cape, 6001, South Africa";
    private const string Contact = "041 000 0000 | support@hemalab.com";
    // Same vector blood-drop mark used on the HemaLab homepage.
    private const string LogoSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" width="40" height="48" viewBox="0 0 40 48">
          <path d="M20 3C16 11 5 21 5 30a15 15 0 0 0 30 0C35 21 24 11 20 3Z" fill="#B52B49"/>
          <path d="M12 30a8 8 0 0 0 8 8" fill="none" stroke="#fbf1ef" stroke-width="2" stroke-linecap="round"/>
          <circle cx="26" cy="25" r="3" fill="#e35d6c"/>
        </svg>
        """;

    public static byte[] Generate(LaboratoryReportViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.IsPatientReport) return PatientLaboratoryReportPdf.Generate(model);
        var title = model.IsPatientReport ? "Patient Laboratory Results Report" : "Medical Catalogue Report";
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(style => style.FontSize(9).FontColor("#383237"));
            page.Header().Column(header =>
            {
                header.Item().Background(Paper).Padding(12).Row(row =>
                {
                    row.ConstantItem(118).Column(identity =>
                    {
                        identity.Item().Width(28).Height(34).Svg(LogoSvg).FitArea();
                        identity.Item().PaddingTop(4).Text("HemaLab").FontSize(19).Bold().FontColor(Crimson);
                        identity.Item().Text("Science with care").FontSize(8).FontColor(Muted);
                    });
                    row.RelativeItem().PaddingLeft(12).Column(brand =>
                    {
                        brand.Spacing(4);
                        brand.Item().Text(Organisation).FontColor(Ink).FontSize(11).Bold();
                        brand.Item().Text(Address).FontColor(Muted).FontSize(8);
                        brand.Item().Text(Location).FontColor(Muted).FontSize(8);
                        brand.Item().Text(Contact).FontColor(Ink).FontSize(8);
                    });
                });
                header.Item().Background(Crimson).PaddingHorizontal(12).PaddingVertical(8)
                    .Text(title).FontColor(Colors.White).FontSize(15).Bold();
                header.Item().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem().Text("Generated: " + model.GeneratedAt.ToString("dd MMM yyyy HH:mm") + " (server local time)")
                        .FontSize(8).FontColor(Muted);
                    row.ConstantItem(95).AlignRight().Text(model.IsPatientReport ? "CONFIDENTIAL" : "ADMINISTRATION")
                        .FontSize(8).Bold().FontColor(Ink);
                });
            });
            page.Content().PaddingVertical(12).Column(content =>
            {
                content.Spacing(10);
                content.Item().Background(Paper).Padding(10).Column(criteria =>
                {
                    criteria.Spacing(4);
                    criteria.Item().Text(model.Subject).SemiBold().FontSize(10);
                    criteria.Item().Text((model.IsPatientReport ? "Result period: " : "Catalogue creation period: ") + model.Period);
                    if (!model.IsPatientReport)
                    {
                        criteria.Item().Text($"Catalogue: {model.Filter.Catalogue} | Entry status: {model.Filter.Status}");
                        criteria.Item().Text("Category: " + model.CategoryLabel);
                        criteria.Item().Text("Included: " + model.DownloadScope);
                    }
                    else
                        criteria.Item().Text("Result access: completed and released by the doctor");
                });
                content.Item().Text(model.Description).FontColor(Muted).FontSize(8);
                content.Item().Text(model.IsPatientReport
                    ? $"Summary: {model.Rows.Count} results | {model.CategoryCount} categories | {model.FlaggedCount} flagged results"
                    : $"Summary: {model.Rows.Count} entries | {model.CategoryCount} categories | {model.ActiveCount} active | {model.Rows.Count - model.ActiveCount} inactive")
                    .SemiBold();
                content.Item().Text(model.IsPatientReport
                    ? "Order: category, test name, then test date (oldest first). Recorded laboratory flags are shown without recalculation."
                    : "Order: catalogue section, category, then entry name. Patient counts are unique per entry and must not be added together.")
                    .FontSize(8).FontColor(Muted);
                if (model.Rows.Count == 0)
                    content.Item().Border(0.5f).BorderColor("#CCD4DD").Padding(16).Column(empty =>
                    {
                        empty.Item().Text("No records found").SemiBold().FontSize(11);
                        empty.Item().PaddingTop(5).Text(model.IsPatientReport
                            ? "No completed and doctor-released results match the selected date range."
                            : "No catalogue entries match the selected catalogue, status and creation-date range.");
                    });
                foreach (var sectionGroup in model.Rows.OrderBy(r => r.Section).ThenBy(r => r.Category)
                    .ThenBy(r => r.Name).ThenBy(r => r.Date).GroupBy(r => r.Section))
                {
                    foreach (var category in sectionGroup.GroupBy(r => new { r.CategoryId, r.Category }))
                    {
                        // Category context and column headings repeat together on continuation pages.
                        content.Item().EnsureSpace(110).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(2);
                                columns.RelativeColumn(3.5f);
                                columns.RelativeColumn(1.5f);
                            });
                            table.Header(header =>
                            {
                                header.Cell().ColumnSpan(3).Background(Rose).Padding(7)
                                    .Text($"{sectionGroup.Key} / {category.Key.Category} — {category.Count()} " +
                                        (model.IsPatientReport ? "results" : "entries"))
                                    .FontColor(Ink).SemiBold();
                                Heading(header.Cell(), model.IsPatientReport ? "Test / ordering doctor" : "Entry / status");
                                Heading(header.Cell(), model.IsPatientReport ? "Result / recorded reference / notes" : "Details / patient associations");
                                Heading(header.Cell(), model.IsPatientReport ? "Test date" : "Created date");
                            });
                            var index = 0;
                            foreach (var item in category)
                            {
                                var shade = index++ % 2 == 0 ? "#FFFFFF" : "#FCF9FA";
                                Cell(table.Cell(), shade).Column(name =>
                                {
                                    name.Item().Text(item.Name).SemiBold();
                                    name.Item().PaddingTop(4).Text(model.IsPatientReport
                                        ? "Doctor: " + Present(item.Doctor)
                                        : "Status: " + (item.IsActive == true ? "Active" : "Inactive")).FontSize(8);
                                    if (!model.IsPatientReport && !item.CategoryActive)
                                        name.Item().Text("Category inactive").FontSize(8);
                                });
                                Cell(table.Cell(), shade).Column(details =>
                                {
                                    details.Spacing(3);
                                    details.Item().Text(Present(item.Value + (string.IsNullOrWhiteSpace(item.Unit) ? "" : " " + item.Unit))).SemiBold();
                                    if (model.IsPatientReport)
                                    {
                                        details.Item().Text("Recorded reference: " + Present(item.ReferenceRange));
                                        details.Item().Text("Laboratory flag: " + Present(item.Flag)).SemiBold();
                                    }
                                    else details.Item().Text("Patients with active associations: " + item.PatientCount);
                                    if ((!model.IsPatientReport || item.ResultContext == null) && !string.IsNullOrWhiteSpace(item.Notes))
                                        details.Item().Text((model.IsPatientReport ? "Recorded notes: " : "Description: ") + item.Notes).FontSize(8);
                                });
                                Cell(table.Cell(), shade).Column(date =>
                                {
                                    date.Item().Text(item.Date.ToString("dd MMM yyyy"));
                                    if (item.UsesRequestDate)
                                        date.Item().PaddingTop(3).Text("Request date used*").FontSize(7.5f);
                                });
                                if (model.IsPatientReport && item.ResultContext != null)
                                {
                                    Cell(table.Cell().ColumnSpan(3), shade).Column(context =>
                                    {
                                        context.Spacing(4);
                                        context.Item().Text("Patient context and clinical notes — " + item.Name).SemiBold();
                                        foreach (var line in item.ResultContext.ReportLines())
                                            context.Item().Text(line).FontSize(8);
                                    });
                                }
                            }
                        });
                    }
                }
                if (model.Rows.Any(r => r.UsesRequestDate))
                    content.Item().Text("* Completion date was not recorded; the request date is shown instead.").FontSize(8);
                content.Item().BorderTop(0.5f).BorderColor("#CCD4DD").PaddingTop(10)
                    .AlignCenter().Text("End of report").FontSize(9).SemiBold().FontColor(Ink);
            });
            page.Footer().BorderTop(1).BorderColor(Crimson).PaddingTop(7).Row(row =>
            {
                row.RelativeItem().Column(footer =>
                {
                    footer.Item().Text("HemaLab | Science with care").SemiBold().FontSize(8).FontColor(Ink);
                    footer.Item().Text(Contact).FontSize(7).FontColor(Muted);
                });
                row.ConstantItem(85).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8));
                    text.Span("Page "); text.CurrentPageNumber(); text.Span(" of "); text.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static string Present(string? value) => string.IsNullOrWhiteSpace(value) ? "Not recorded" : value.Trim();
    // Ordinary rows are moved away from page bottoms; oversized notes may flow to the next page.
    private static IContainer Cell(IContainer container, string background) => container
        .EnsureSpace(55).Background(background).BorderBottom(0.5f).BorderColor("#D9DFE6").Padding(7);
    private static void Heading(IContainer container, string value) => container
        .Background(Paper).Padding(7).Text(value).SemiBold().FontSize(8);
}
