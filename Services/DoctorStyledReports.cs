using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;

using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NMHL.Services
{
    // ============================================================
    // GENERATED DOCTOR REPORT
    // ============================================================

    public sealed record GeneratedDoctorReport(
        string FileName,
        byte[] PdfBytes);


    // ============================================================
    // REQUIREMENT 6
    // DOCTOR TEST REQUEST REPORT PDF SERVICE
    // ============================================================

    public class DoctorRequestsReportPdfService
    {
        private readonly ApplicationDbContext _context;


        public DoctorRequestsReportPdfService(
            ApplicationDbContext context)
        {
            _context = context;
        }


        // ========================================================
        // LOAD REPORT DATA
        // ========================================================

        public async Task<List<DoctorReportRequestViewModel>>
            GetReportDataAsync(
                int doctorId,
                DateTime fromDate,
                DateTime toDate)
        {
            var startDate =
                fromDate.Date;

            var endExclusive =
                toDate.Date.AddDays(1);


            // ----------------------------------------------------
            // Sort chronologically to make the report easier
            // to interpret.
            // ----------------------------------------------------

            var requests =
                await _context.TestRequests
                    .AsNoTracking()
                    .Where(r =>
                        r.DoctorId ==
                            doctorId &&
                        r.RequestDate >=
                            startDate &&
                        r.RequestDate <
                            endExclusive)
                    .OrderBy(r =>
                        r.RequestDate)
                    .ThenBy(r =>
                        r.RequestNumber)
                    .Select(r =>
                        new DoctorReportRequestViewModel
                        {
                            TestRequestId =
                                r.TestRequestId,

                            RequestNumber =
                                r.RequestNumber,

                            RequestDate =
                                r.RequestDate,

                            PatientName =
                                r.Patient.FirstName +
                                " " +
                                r.Patient.LastName,

                            Urgency =
                                r.Urgency,

                            Status =
                                r.Status,

                            TestCount =
                                r.TestRequestDetails.Count,

                            SampleCount =
                                r.Samples.Count,

                            RequestedTests =
                                string.Join(
                                    ", ",
                                    r.TestRequestDetails
                                        .OrderBy(d =>
                                            d.TestType.TestName)
                                        .Select(d =>
                                            d.TestType.TestName))
                        })
                    .ToListAsync();


            return requests;
        }


        // ========================================================
        // GENERATE PROFESSIONAL PDF
        // ========================================================

        public async Task<GeneratedDoctorReport> GenerateAsync(
            Doctor doctor,
            DateTime fromDate,
            DateTime toDate)
        {
            fromDate =
                fromDate.Date;

            toDate =
                toDate.Date;


            if (fromDate > toDate)
            {
                throw new ArgumentException(
                    "From date cannot be later than To date.");
            }


            var requests =
                await GetReportDataAsync(
                    doctor.DoctorId,
                    fromDate,
                    toDate);


            var generatedAt =
                DateTime.Now;


            var doctorName =
                $"Dr. {doctor.FirstName} {doctor.LastName}";


            QuestPDF.Settings.License =
                LicenseType.Community;


            // ====================================================
            // GENERATE DOCUMENT
            // ====================================================

            var document =
                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        // Landscape provides sufficient width for
                        // a professional multi-column report.
                        page.Size(
                            PageSizes.A4.Landscape());

                        page.Margin(
                            28);

                        page.DefaultTextStyle(style =>
                            style
                                .FontSize(8.5f));


                        // =========================================
                        // HEADER
                        // Appears on every page.
                        // =========================================

                        page.Header()
                            .Column(header =>
                            {
                                header.Spacing(2);


                                header.Item()
                                    .Text(
                                        "NELSON MANDELA BAY " +
                                        "HAEMATOLOGY LABORATORY")
                                    .FontSize(9)
                                    .SemiBold()
                                    .FontColor(
                                        Colors.Grey.Darken1);


                                header.Item()
                                    .Text(
                                        "Doctor Test Requests Report")
                                    .FontSize(17)
                                    .Bold()
                                    .FontColor(
                                        Colors.Red.Darken3);


                                header.Item()
                                    .PaddingBottom(4)
                                    .LineHorizontal(1)
                                    .LineColor(
                                        Colors.Grey.Lighten1);
                            });


                        // =========================================
                        // REPORT CONTENT
                        // =========================================

                        page.Content()
                            .PaddingVertical(12)
                            .Column(content =>
                            {
                                content.Spacing(12);


                                // =================================
                                // REPORT INFORMATION
                                // =================================

                                content.Item()
                                    .ShowEntire()
                                    .Border(1)
                                    .BorderColor(
                                        Colors.Grey.Lighten2)
                                    .Padding(10)
                                    .Row(row =>
                                    {
                                        row.RelativeItem()
                                            .Column(left =>
                                            {
                                                left.Spacing(4);


                                                left.Item()
                                                    .Text(text =>
                                                    {
                                                        text.Span(
                                                            "Prepared for: ")
                                                            .SemiBold();

                                                        text.Span(
                                                            doctorName);
                                                    });


                                                left.Item()
                                                    .Text(text =>
                                                    {
                                                        text.Span(
                                                            "HPCSA Number: ")
                                                            .SemiBold();

                                                        text.Span(
                                                            doctor.HPCSANumber);
                                                    });
                                            });


                                        row.RelativeItem()
                                            .Column(right =>
                                            {
                                                right.Spacing(4);


                                                right.Item()
                                                    .Text(text =>
                                                    {
                                                        text.Span(
                                                            "Reporting Period: ")
                                                            .SemiBold();

                                                        text.Span(
                                                            $"{fromDate:dd MMMM yyyy} " +
                                                            $"– {toDate:dd MMMM yyyy}");
                                                    });


                                                right.Item()
                                                    .Text(text =>
                                                    {
                                                        text.Span(
                                                            "Generated: ")
                                                            .SemiBold();

                                                        text.Span(
                                                            generatedAt
                                                                .ToString(
                                                                    "dd MMMM yyyy HH:mm"));
                                                    });
                                            });
                                    });


                                // =================================
                                // REPORT SUMMARY
                                // =================================

                                content.Item()
                                    .Text(
                                        "Report Summary")
                                    .FontSize(12)
                                    .Bold();


                                content.Item()
                                    .ShowEntire()
                                    .Row(row =>
                                    {
                                        row.Spacing(6);


                                        row.RelativeItem()
                                            .Element(SummaryBox)
                                            .Column(box =>
                                            {
                                                box.Item()
                                                    .Text(
                                                        requests.Count
                                                            .ToString())
                                                    .FontSize(15)
                                                    .Bold();

                                                box.Item()
                                                    .Text(
                                                        "Total Requests")
                                                    .FontSize(7.5f);
                                            });


                                        row.RelativeItem()
                                            .Element(SummaryBox)
                                            .Column(box =>
                                            {
                                                box.Item()
                                                    .Text(
                                                        requests.Sum(r =>
                                                            r.TestCount)
                                                            .ToString())
                                                    .FontSize(15)
                                                    .Bold();

                                                box.Item()
                                                    .Text(
                                                        "Requested Tests")
                                                    .FontSize(7.5f);
                                            });


                                        row.RelativeItem()
                                            .Element(SummaryBox)
                                            .Column(box =>
                                            {
                                                box.Item()
                                                    .Text(
                                                        requests.Count(r =>
                                                            r.Status ==
                                                            TestRequestStatus.Completed)
                                                            .ToString())
                                                    .FontSize(15)
                                                    .Bold();

                                                box.Item()
                                                    .Text(
                                                        "Completed")
                                                    .FontSize(7.5f);
                                            });


                                        row.RelativeItem()
                                            .Element(SummaryBox)
                                            .Column(box =>
                                            {
                                                box.Item()
                                                    .Text(
                                                        requests.Count(r =>
                                                            r.Status ==
                                                            TestRequestStatus.ReleasedbyDoctor)
                                                            .ToString())
                                                    .FontSize(15)
                                                    .Bold();

                                                box.Item()
                                                    .Text(
                                                        "Released")
                                                    .FontSize(7.5f);
                                            });


                                        row.RelativeItem()
                                            .Element(SummaryBox)
                                            .Column(box =>
                                            {
                                                box.Item()
                                                    .Text(
                                                        requests.Count(r =>
                                                            r.Status ==
                                                            TestRequestStatus.Cancelled)
                                                            .ToString())
                                                    .FontSize(15)
                                                    .Bold();

                                                box.Item()
                                                    .Text(
                                                        "Cancelled")
                                                    .FontSize(7.5f);
                                            });
                                    });


                                // =================================
                                // REQUEST DETAILS
                                // =================================

                                content.Item()
                                    .PaddingTop(3)
                                    .Text(
                                        "Submitted Test Requests")
                                    .FontSize(12)
                                    .Bold();


                                content.Item()
                                    .Text(
                                        "Requests are listed chronologically " +
                                        "by submission date.")
                                    .FontSize(7.5f)
                                    .FontColor(
                                        Colors.Grey.Darken1);


                                // =================================
                                // EMPTY REPORT
                                // =================================

                                if (!requests.Any())
                                {
                                    content.Item()
                                        .ShowEntire()
                                        .Border(1)
                                        .BorderColor(
                                            Colors.Grey.Lighten2)
                                        .Padding(25)
                                        .AlignCenter()
                                        .Column(empty =>
                                        {
                                            empty.Spacing(6);


                                            empty.Item()
                                                .AlignCenter()
                                                .Text(
                                                    "No records found")
                                                .FontSize(12)
                                                .Bold();


                                            empty.Item()
                                                .AlignCenter()
                                                .Text(
                                                    "No test requests were submitted " +
                                                    "during the selected reporting period.")
                                                .FontColor(
                                                    Colors.Grey.Darken1);
                                        });
                                }

                                // =================================
                                // TABLE
                                // =================================

                                else
                                {
                                    content.Item()
                                        .Table(table =>
                                        {
                                            table.ColumnsDefinition(
                                                columns =>
                                                {
                                                    columns.RelativeColumn(
                                                        1.25f);

                                                    columns.RelativeColumn(
                                                        1.25f);

                                                    columns.RelativeColumn(
                                                        1.7f);

                                                    columns.RelativeColumn(
                                                        0.8f);

                                                    columns.RelativeColumn(
                                                        1.2f);

                                                    columns.RelativeColumn(
                                                        0.65f);

                                                    columns.RelativeColumn(
                                                        3.1f);
                                                });


                                            // =====================
                                            // REPEATED TABLE HEADER
                                            // =====================

                                            table.Header(header =>
                                            {
                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Request Number");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Submitted");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Patient");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Urgency");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Status");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .AlignCenter()
                                                    .Text(
                                                        "Tests");

                                                header.Cell()
                                                    .Element(
                                                        TableHeader)
                                                    .Text(
                                                        "Requested Tests");
                                            });


                                            // =====================
                                            // REPORT ROWS
                                            // =====================

                                            foreach (var request
                                                in requests)
                                            {
                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        request
                                                            .RequestNumber)
                                                    .SemiBold();


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        request
                                                            .RequestDate
                                                            .ToString(
                                                                "dd MMM yyyy\nHH:mm"));


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        request
                                                            .PatientName);


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        GetUrgencyDisplay(
                                                            request.Urgency));


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        GetStatusDisplay(
                                                            request.Status));


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .AlignCenter()
                                                    .Text(
                                                        request.TestCount
                                                            .ToString());


                                                table.Cell()
                                                    .Element(
                                                        TableCell)
                                                    .Text(
                                                        request
                                                            .RequestedTests);
                                            }
                                        });


                                    // =================================
                                    // TOTAL
                                    // =================================

                                    content.Item()
                                        .ShowEntire()
                                        .AlignRight()
                                        .Text(
                                            $"Total test requests: " +
                                            $"{requests.Count}")
                                        .SemiBold();
                                }
                            });


                        // =========================================
                        // FOOTER
                        // Appears on every page.
                        // =========================================

                        page.Footer()
                            .Column(footer =>
                            {
                                footer.Item()
                                    .LineHorizontal(1)
                                    .LineColor(
                                        Colors.Grey.Lighten2);


                                footer.Item()
                                    .PaddingTop(4)
                                    .Row(row =>
                                    {
                                        row.RelativeItem()
                                            .Text(
                                                "NMB-HLabSys")
                                            .FontSize(7)
                                            .FontColor(
                                                Colors.Grey.Darken1);


                                        row.RelativeItem()
                                            .AlignCenter()
                                            .Text(
                                                generatedAt.ToString(
                                                    "dd MMM yyyy HH:mm"))
                                            .FontSize(7)
                                            .FontColor(
                                                Colors.Grey.Darken1);


                                        row.RelativeItem()
                                            .AlignRight()
                                            .Text(text =>
                                            {
                                                text.DefaultTextStyle(
                                                    style =>
                                                        style
                                                            .FontSize(7)
                                                            .FontColor(
                                                                Colors.Grey
                                                                    .Darken1));


                                                text.Span(
                                                    "Page ");

                                                text.CurrentPageNumber();

                                                text.Span(
                                                    " of ");

                                                text.TotalPages();
                                            });
                                    });
                            });
                    });
                });


            var pdfBytes =
                document.GeneratePdf();


            var fileName =
                $"Doctor-Test-Requests-" +
                $"{fromDate:yyyyMMdd}-" +
                $"{toDate:yyyyMMdd}.pdf";


            return new GeneratedDoctorReport(
                fileName,
                pdfBytes);
        }


        // ========================================================
        // REPORT STYLING
        // ========================================================

        private static IContainer SummaryBox(
            IContainer container)
        {
            return container
                .Border(1)
                .BorderColor(
                    Colors.Grey.Lighten2)
                .Background(
                    Colors.Grey.Lighten4)
                .Padding(9)
                .AlignCenter();
        }


        private static IContainer TableHeader(
            IContainer container)
        {
            return container
                .Background(
                    Colors.Grey.Lighten3)
                .BorderBottom(1)
                .BorderColor(
                    Colors.Grey.Darken1)
                .PaddingVertical(6)
                .PaddingHorizontal(5)
                .DefaultTextStyle(style =>
                    style
                        .FontSize(7.5f)
                        .SemiBold());
        }


        private static IContainer TableCell(
            IContainer container)
        {
            return container
                .BorderBottom(1)
                .BorderColor(
                    Colors.Grey.Lighten2)
                .PaddingVertical(6)
                .PaddingHorizontal(5)
                .DefaultTextStyle(style =>
                    style.FontSize(7.5f));
        }


        // ========================================================
        // DISPLAY HELPERS
        // ========================================================

        private static string GetStatusDisplay(
            TestRequestStatus status)
        {
            return status switch
            {
                TestRequestStatus.Submitted =>
                    "Submitted",

                TestRequestStatus.SamplesReceived =>
                    "Samples Received",

                TestRequestStatus.InProgress =>
                    "In Progress",

                TestRequestStatus.Completed =>
                    "Completed",

                TestRequestStatus.ReleasedbyDoctor =>
                    "Released by Doctor",

                TestRequestStatus.Cancelled =>
                    "Cancelled",

                _ =>
                    status.ToString()
            };
        }


        private static string GetUrgencyDisplay(
            TestRequestUrgency urgency)
        {
            return urgency switch
            {
                TestRequestUrgency.Stat =>
                    "STAT",

                TestRequestUrgency.Urgent =>
                    "Urgent",

                _ =>
                    "Routine"
            };
        }
    }
}