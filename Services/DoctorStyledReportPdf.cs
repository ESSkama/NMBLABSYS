using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NMHL.Services;

// Independent report renderer. It does not alter existing report data/services,
// and intentionally excludes result values and other clinical information.
public sealed record DoctorStyledReportFile(byte[] PdfBytes, string FileName);

public static class DoctorStyledReportPdf
{
    private const string Crimson = "#A51F32";
    private const string DeepCrimson = "#851826";
    private const string Ink = "#243044";
    private const string Muted = "#687992";
    private const string Rule = "#D5DFE9";
    private const string Soft = "#F4F5F7";

    private sealed class RequestRow
    {
        public string RequestNumber { get; init; } = "";
        public DateTime Submitted { get; init; }
        public string PatientName { get; init; } = "";
        public TestRequestUrgency Urgency { get; init; }
        public TestRequestStatus Status { get; init; }
        public List<string> TestNames { get; init; } = new();
        public int TestCount => TestNames.Count;
    }

    public static async Task<DoctorStyledReportFile> GenerateAsync(
        ApplicationDbContext context,
        Doctor doctor,
        DateTime fromDate,
        DateTime toDate)
    {
        if (doctor == null) throw new ArgumentNullException(nameof(doctor));
        fromDate = fromDate.Date;
        toDate = toDate.Date;
        if (fromDate > toDate)
            throw new ArgumentException("From date cannot be later than To date.");

        // The upper bound is exclusive to include requests at any time on To Date.
        var upperExclusive = toDate.AddDays(1);
        var requests = await context.TestRequests
            .AsNoTracking()
            .Where(r => r.DoctorId == doctor.DoctorId &&
                        r.RequestDate >= fromDate && r.RequestDate < upperExclusive)
            .Include(r => r.Patient)
            .Include(r => r.TestRequestDetails)
                .ThenInclude(d => d.TestType)
            .AsSplitQuery()
            .OrderBy(r => r.RequestDate)
            .ThenBy(r => r.TestRequestId)
            .ToListAsync();

        var rows = requests.Select(r => new RequestRow
        {
            RequestNumber = r.RequestNumber ?? $"#{r.TestRequestId}",
            Submitted = r.RequestDate,
            PatientName = $"{r.Patient?.FirstName} {r.Patient?.LastName}".Trim(),
            Urgency = r.Urgency,
            Status = r.Status,
            TestNames = r.TestRequestDetails
                .Select(d => d.TestType?.TestName ?? "Unspecified test")
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList()
        }).ToList();

        var generatedAt = DateTime.Now;
        var doctorName = $"Dr. {doctor.FirstName} {doctor.LastName}";
        var totalTests = rows.Sum(r => r.TestCount);
        var completed = rows.Count(r => r.Status == TestRequestStatus.Completed);
        var released = rows.Count(r => r.Status == TestRequestStatus.ReleasedbyDoctor);
        var cancelled = rows.Count(r => r.Status == TestRequestStatus.Cancelled);

        QuestPDF.Settings.License = LicenseType.Community;

        var document = Document.Create(root =>
        {
            root.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.MarginHorizontal(30);
                page.MarginVertical(25);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(8.3f).FontColor(Ink));

                page.Header().Column(header =>
                {
                    header.Spacing(0);
                    header.Item().Row(brand =>
                    {
                        brand.ConstantItem(148).Row(logo =>
                        {
                            logo.ConstantItem(28).Height(30).Svg("""
                                <svg xmlns="http://www.w3.org/2000/svg" width="30" height="33" viewBox="0 0 24 24">
                                  <path fill="#A51F32" d="M12 2.69l5.66 5.66a8 8 0 1 1-11.31 0z" />
                                  <circle cx="10" cy="15" r="3" fill="#fff" opacity=".8" />
                                </svg>
                                """);
                            logo.RelativeItem().PaddingLeft(4).Column(label =>
                            {
                                label.Item().Text("HemaLab").FontSize(18).Bold().FontColor(Crimson);
                                label.Item().Text("Science with care").FontSize(7.6f).FontColor(Muted);
                            });
                        });
                        brand.RelativeItem().PaddingLeft(15).Column(address =>
                        {
                            address.Item().Text("Nelson Mandela Bay Haematology Diagnostic Laboratories")
                                .Bold().FontSize(10).FontColor(Ink);
                            address.Item().Text("18 Marrow Lane, Summerstrand · Gqeberha, Eastern Cape, 6001")
                                .FontSize(8).FontColor(Muted);
                            address.Item().Text("041 000 0000 | support@hemalab.com")
                                .FontSize(8).FontColor(Muted);
                        });
                    });

                    header.Item().PaddingTop(11).Background(Crimson).PaddingVertical(9).PaddingHorizontal(13)
                        .Text("Doctor Test Requests Report").Bold().FontSize(17).FontColor(Colors.White);

                    header.Item().BorderBottom(1).BorderColor(Rule).PaddingVertical(7).Row(meta =>
                    {
                        meta.RelativeItem().Text(t =>
                        {
                            t.Span("Prepared for: ").Bold();
                            t.Span(doctorName);
                            t.Span("     |     HPCSA: ").Bold();
                            t.Span(doctor.HPCSANumber ?? "Not provided");
                        });
                        meta.RelativeItem().AlignRight().Text(t =>
                        {
                            t.Span("Generated: ").Bold();
                            t.Span(generatedAt.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture) + " (server local time)");
                        });
                    });
                });

                page.Content().PaddingTop(12).Column(content =>
                {
                    content.Spacing(11);
                    content.Item().Row(r =>
                    {
                        r.RelativeItem().Text("REPORT SUMMARY").Bold().FontSize(10).FontColor(DeepCrimson);
                        r.RelativeItem().AlignRight().Text(
                            $"Reporting period: {FormatDate(fromDate)} – {FormatDate(toDate)}")
                            .FontSize(8).FontColor(Muted);
                    });

                    content.Item().Row(stats =>
                    {
                        stats.Spacing(9);
                        AddStat(stats, "TOTAL REQUESTS", rows.Count.ToString(CultureInfo.InvariantCulture));
                        AddStat(stats, "REQUESTED TESTS", totalTests.ToString(CultureInfo.InvariantCulture));
                        AddStat(stats, "COMPLETED", completed.ToString(CultureInfo.InvariantCulture));
                        AddStat(stats, "RELEASED", released.ToString(CultureInfo.InvariantCulture));
                        AddStat(stats, "CANCELLED", cancelled.ToString(CultureInfo.InvariantCulture));
                    });

                    content.Item().PaddingTop(2).Text("SUBMITTED TEST REQUESTS")
                        .Bold().FontSize(10.5f).FontColor(DeepCrimson);
                    content.Item().Text("Listed chronologically by submission date. Includes cancelled requests; requested test counts represent tests ordered, not necessarily performed.")
                        .FontSize(7.8f).FontColor(Muted);

                    if (rows.Count == 0)
                    {
                        content.Item().Border(1).BorderColor(Rule).Padding(22).Column(empty =>
                        {
                            empty.Item().Text("No records found").Bold().FontSize(12);
                            empty.Item().PaddingTop(4).Text("No test requests were submitted for the selected date range.")
                                .FontColor(Muted);
                        });
                    }
                    else
                    {
                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(119);
                                columns.ConstantColumn(88);
                                columns.ConstantColumn(92);
                                columns.ConstantColumn(55);
                                columns.ConstantColumn(88);
                                columns.ConstantColumn(34);
                                columns.RelativeColumn();
                            });

                            // QuestPDF repeats table headers on successive pages.
                            table.Header(headers =>
                            {
                                foreach (var label in new[] { "REQUEST NUMBER", "SUBMITTED", "PATIENT", "URGENCY", "STATUS", "TESTS", "REQUESTED TESTS" })
                                {
                                    headers.Cell().Element(TableHeader).Text(label).Bold().FontSize(7.1f).FontColor(DeepCrimson);
                                }
                            });

                            for (var i = 0; i < rows.Count; i++)
                            {
                                var row = rows[i];
                                var index = i;
                                table.Cell().Element(c => TableBody(c, index)).Text(row.RequestNumber).Bold().FontColor(DeepCrimson);
                                table.Cell().Element(c => TableBody(c, index)).Text(row.Submitted.ToString("dd MMM yyyy\nHH:mm", CultureInfo.InvariantCulture));
                                table.Cell().Element(c => TableBody(c, index)).Text(row.PatientName);
                                table.Cell().Element(c => TableBody(c, index)).Text(row.Urgency == TestRequestUrgency.Stat ? "STAT" : row.Urgency.ToString());
                                table.Cell().Element(c => TableBody(c, index)).Text(StatusLabel(row.Status));
                                table.Cell().Element(c => TableBody(c, index)).AlignCenter().Text(row.TestCount.ToString(CultureInfo.InvariantCulture));
                                table.Cell().Element(c => TableBody(c, index)).Text(string.Join(", ", row.TestNames));
                            }
                        });
                        content.Item().AlignRight().PaddingTop(4)
                            .Text($"TOTAL TEST REQUESTS: {rows.Count}").Bold().FontColor(DeepCrimson);
                    }
                });

                page.Footer().BorderTop(1).BorderColor(Rule).PaddingTop(6).Row(footer =>
                {
                    footer.RelativeItem().Column(left =>
                    {
                        left.Item().Text("NMB Haematology Laboratory").Bold().FontSize(8);
                        left.Item().Text("HemaLab · Science with care").FontSize(7).FontColor(Muted);
                    });
                    footer.RelativeItem().AlignCenter().Text(generatedAt.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture))
                        .FontSize(7).FontColor(Muted);
                    footer.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Muted));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
                });
            });
        });

        var pdfBytes = document.GeneratePdf();
        var fileName = $"Doctor-Test-Requests-{fromDate:yyyyMMdd}-{toDate:yyyyMMdd}.pdf";
        return new DoctorStyledReportFile(pdfBytes, fileName);
    }

    private static string FormatDate(DateTime date) =>
        date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

    private static string StatusLabel(TestRequestStatus status) => status switch
    {
        TestRequestStatus.SamplesReceived => "Samples Received",
        TestRequestStatus.InProgress => "In Progress",
        TestRequestStatus.ReleasedbyDoctor => "Released by Doctor",
        _ => status.ToString()
    };

    private static void AddStat(RowDescriptor row, string label, string number)
    {
        row.RelativeItem().Border(1).BorderColor(Rule).Padding(9).Column(stat =>
        {
            stat.Item().Text(label).Bold().FontSize(7).FontColor(Crimson);
            stat.Item().PaddingTop(2).Text(number).Bold().FontSize(15).FontColor(Ink);
        });
    }

    private static IContainer TableHeader(IContainer container) =>
        container.Background("#EEEEEF").BorderBottom(1).BorderColor(Crimson)
            .PaddingVertical(8).PaddingHorizontal(5);

    private static IContainer TableBody(IContainer container, int index) =>
        container.Background(index % 2 == 0 ? Colors.White : "#FAFBFC")
            .BorderBottom(0.6f).BorderColor(Rule)
            .PaddingVertical(7).PaddingHorizontal(5);
}
