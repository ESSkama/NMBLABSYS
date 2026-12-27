using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;

namespace NMHL.Services
{
    public sealed record VerifiedResultsPdf(
        string DoctorEmail,
        string DoctorName,
        string FileName,
        byte[] PdfBytes);

    public class TechnicianResultsPdfService
    {
        private readonly ApplicationDbContext _context;

        private const string Ink = "#383237";
        private const string Rose = "#F5E9ED";
        private const string Crimson = "#B52B49";
        private const string Muted = "#675F65";
        private const string Paper = "#FAF7F8";
        private const string Border = "#D9DFE6";

        private const string Organisation =
            "Nelson Mandela Bay Haematology Diagnostic Laboratories";

        private const string Address =
            "18 Marrow Lane, Summerstrand";

        private const string Location =
            "Gqeberha, Eastern Cape, 6001, South Africa";

        private const string Contact =
            "041 000 0000 | support@hemalab.com";

        private const string LogoSvg = """
            <svg xmlns="http://www.w3.org/2000/svg"
                 width="40" height="48" viewBox="0 0 40 48">
              <path d="M20 3C16 11 5 21 5 30a15 15 0 0 0 30 0C35 21 24 11 20 3Z"
                    fill="#B52B49"/>
              <path d="M12 30a8 8 0 0 0 8 8"
                    fill="none" stroke="#fbf1ef"
                    stroke-width="2" stroke-linecap="round"/>
              <circle cx="26" cy="25" r="3" fill="#e35d6c"/>
            </svg>
            """;

        public TechnicianResultsPdfService(
            ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<VerifiedResultsPdf> GenerateAsync(
            int requestId)
        {
            var request = await _context.TestRequests
                .AsNoTracking()
                .Include(r => r.Doctor)
                .Include(r => r.Patient)
                .Include(r => r.TestRequestDetails)
                    .ThenInclude(d => d.TestType)
                        .ThenInclude(t => t.TestCategory)
                .Include(r => r.TestRequestDetails)
                    .ThenInclude(d => d.Technician)
                .Include(r => r.TestRequestDetails)
                    .ThenInclude(d => d.VerifiedByTechnician)
                .FirstOrDefaultAsync(r =>
                    r.TestRequestId == requestId);

            if (request == null)
                throw new InvalidOperationException(
                    "Request not found.");

            if (request.Status != TestRequestStatus.Completed)
            {
                throw new InvalidOperationException(
                    "The request must be Completed before generating results.");
            }

            var tests = request.TestRequestDetails
                .OrderBy(d => d.TestType.TestCategory.CategoryName)
                .ThenBy(d => d.TestType.TestName)
                .ToList();

            if (tests.Count == 0 || tests.Any(d =>
                d.TestRequestDetailStatus != TestRequestDetailStatus.Completed ||
                d.VerificationStatus != VerificationStatus.Verified))
            {
                throw new InvalidOperationException(
                    "Every test must be completed and verified.");
            }

            if (tests.Any(d =>
                string.IsNullOrWhiteSpace(d.ResultValue) ||
                !d.TechnicianId.HasValue ||
                !d.VerifiedByTechnicianId.HasValue ||
                d.TechnicianId == d.VerifiedByTechnicianId ||
                !d.TestCompletionDate.HasValue ||
                !d.VerificationDateTime.HasValue))
            {
                throw new InvalidOperationException(
                    "A test is missing its result, completion details, " +
                    "or independent verification details.");
            }

            if (request.Doctor == null ||
                string.IsNullOrWhiteSpace(request.Doctor.Email))
            {
                throw new InvalidOperationException(
                    "The requesting doctor's email is missing.");
            }

            if (request.Patient == null)
            {
                throw new InvalidOperationException(
                    "The request's patient record is missing.");
            }

            var doctorName =
                $"{request.Doctor.FirstName} {request.Doctor.LastName}";

            var patientName =
                $"{request.Patient.FirstName} {request.Patient.LastName}";

            var generatedOn = DateTime.Now;

            var requestNumber = string.IsNullOrWhiteSpace(request.RequestNumber)
                ? "Not recorded"
                : request.RequestNumber;

            QuestPDF.Settings.License = LicenseType.Community;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(28);

                    page.DefaultTextStyle(style =>
                        style.FontSize(9).FontColor(Ink));

                    // HemaLab branding
                    page.Header().Column(header =>
                    {
                        header.Item()
                            .Background(Paper)
                            .Padding(12)
                            .Row(row =>
                            {
                                row.ConstantItem(118).Column(identity =>
                                {
                                    identity.Item()
                                        .Width(28)
                                        .Height(34)
                                        .Svg(LogoSvg)
                                        .FitArea();

                                    identity.Item()
                                        .PaddingTop(4)
                                        .Text("HemaLab")
                                        .FontSize(19)
                                        .Bold()
                                        .FontColor(Crimson);

                                    identity.Item()
                                        .Text("Science with care")
                                        .FontSize(8)
                                        .FontColor(Muted);
                                });

                                row.RelativeItem()
                                    .PaddingLeft(12)
                                    .Column(brand =>
                                    {
                                        brand.Spacing(4);

                                        brand.Item()
                                            .Text(Organisation)
                                            .FontSize(11)
                                            .Bold()
                                            .FontColor(Ink);

                                        brand.Item()
                                            .Text(Address)
                                            .FontSize(8)
                                            .FontColor(Muted);

                                        brand.Item()
                                            .Text(Location)
                                            .FontSize(8)
                                            .FontColor(Muted);

                                        brand.Item()
                                            .Text(Contact)
                                            .FontSize(8)
                                            .FontColor(Ink);
                                    });
                            });

                        header.Item()
                            .Background(Crimson)
                            .PaddingHorizontal(12)
                            .PaddingVertical(8)
                            .Text("Verified Laboratory Results Report")
                            .FontSize(15)
                            .Bold()
                            .FontColor(Colors.White);

                        header.Item()
                            .PaddingTop(6)
                            .Row(row =>
                            {
                                row.RelativeItem()
                                    .Text(
                                        $"Generated: {FormatDate(generatedOn)}")
                                    .FontSize(8)
                                    .FontColor(Muted);

                                row.ConstantItem(95)
                                    .AlignRight()
                                    .Text("CONFIDENTIAL")
                                    .FontSize(8)
                                    .Bold()
                                    .FontColor(Ink);
                            });
                    });

                    page.Content()
                        .PaddingVertical(12)
                        .Column(content =>
                        {
                            content.Spacing(10);

                            // Request and patient information
                            content.Item()
                                .Background(Paper)
                                .Padding(10)
                                .Column(info =>
                                {
                                    info.Spacing(5);

                                    info.Item()
    .Text($"Request number: {requestNumber}")
    .FontSize(11)
    .Bold();

                                    info.Item().Text(
                                        $"Patient: {patientName}");

                                    info.Item().Text(
    "Date of birth: " +
    (request.Patient.DOB == default
        ? "Not recorded"
        : request.Patient.DOB.ToString(
            "dd MMM yyyy",
            CultureInfo.InvariantCulture)));

                                    info.Item().Text(
                                    $"Requesting doctor: {doctorName}");

                                    info.Item().Text(
                                    $"Request date: {FormatDate(request.RequestDate)}");

                                    info.Item().Text(
                                    $"Urgency: {request.Urgency}");

                                    info.Item().Text(
                                    $"Tests included: {tests.Count}");
                                });

                            content.Item()
                                .Text(
                                    "This report contains completed laboratory " +
                                    "results independently verified by another technician.")
                                .FontSize(8)
                                .FontColor(Muted);

                            content.Item()
                                .Text(
                                    $"Summary: {tests.Count} verified tests | " +
                                    $"{tests.Select(t => t.TestType.TestCategory?.CategoryName)
                                        .Distinct().Count()} categories")
                                .SemiBold();

                            // Group tests by category
                            // Group tests by category
                            foreach (var category in tests.GroupBy(
                                t => t.TestType.TestCategory?.CategoryName
                                     ?? "Uncategorised"))
                            {
                                content.Item()
                                    .EnsureSpace(120)
                                    .Column(section =>
                                    {
                                        section.Spacing(6);

                                        // Category heading — sits above the table so it is
                                        // not repeated on every page break (only the column
                                        // headings repeat via table.Header below).
                                        section.Item()
                                            .Background(Rose)
                                            .Padding(8)
                                            .Text(
                                                $"{category.Key} — " +
                                                $"{category.Count()} tests")
                                            .FontColor(Ink)
                                            .SemiBold()
                                            .FontSize(9);

                                        section.Item().Table(table =>
                                        {
                                            table.ColumnsDefinition(columns =>
                                            {
                                                columns.RelativeColumn(2.2f);   // Test
                                                columns.RelativeColumn(1.2f);   // Result
                                                columns.RelativeColumn(0.9f);   // Units
                                                columns.RelativeColumn(1.8f);   // Reference range
                                                columns.RelativeColumn(0.9f);   // Flag
                                            });

                                            table.Header(header =>
                                            {
                                                Heading(header.Cell(), "Test");
                                                Heading(header.Cell(), "Result");
                                                Heading(header.Cell(), "Units");
                                                Heading(header.Cell(), "Reference range");
                                                Heading(header.Cell(), "Flag");
                                            });

                                            var index = 0;

                                            foreach (var test in category)
                                            {
                                                var shade = index++ % 2 == 0
                                                    ? "#FFFFFF"
                                                    : "#FCF9FA";

                                                bool abnormal =
                                                    test.IsAbnormal == true ||
                                                    (test.ResultFlag.HasValue &&
                                                     test.ResultFlag.Value != ResultFlag.Normal);

                                                string flag =
                                                    test.ResultFlag?.ToString()
                                                    ?? (test.IsAbnormal.HasValue
                                                        ? (test.IsAbnormal.Value
                                                            ? "Abnormal"
                                                            : "Normal")
                                                        : "Not recorded");

                                                string performedBy =
                                                    test.Technician == null
                                                        ? "Not recorded"
                                                        : $"{test.Technician.FirstName} " +
                                                          $"{test.Technician.LastName}";

                                                string verifiedBy =
                                                    test.VerifiedByTechnician == null
                                                        ? "Not recorded"
                                                        : $"{test.VerifiedByTechnician.FirstName} " +
                                                          $"{test.VerifiedByTechnician.LastName}";

                                                string flagColor = abnormal
     ? Colors.Red.Darken2
     : Ink;

                                                // Row 1 — main data
                                                Cell(table.Cell(), shade)
                                                    .Text(test.TestType.TestName)
                                                    .SemiBold()
                                                    .FontColor(Crimson);

                                                Cell(table.Cell(), shade)
                                                    .Text(string.IsNullOrWhiteSpace(test.ResultValue)
                                                        ? "—"
                                                        : test.ResultValue)
                                                    .SemiBold()
                                                    .FontColor(flagColor);

                                                Cell(table.Cell(), shade)
                                                    .Text(test.TestType.UnitsOfMeasurement
                                                          ?? string.Empty);

                                                Cell(table.Cell(), shade)
                                                    .Text(GetReferenceRange(test));

                                                Cell(table.Cell(), shade)
                                                    .Text(flag)
                                                    .SemiBold()
                                                    .FontColor(flagColor);

                                                // Row 2 — audit details, same shade so the
                                                // zebra pattern reads as one block per test.
                                                Cell(table.Cell().ColumnSpan(5), shade)
                                                    .Column(details =>
                                                    {
                                                        details.Spacing(3);

                                                        details.Item()
                                                            .Text(
                                                                "Result notes: " +
                                                                (string.IsNullOrWhiteSpace(
                                                                    test.ResultNotes)
                                                                    ? "None recorded"
                                                                    : test.ResultNotes))
                                                            .FontSize(8)
                                                            .FontColor(Muted);

                                                        details.Item()
                                                            .Text(
                                                                $"Performed by: {performedBy} | " +
                                                                $"Completed: {FormatDate(test.TestCompletionDate)}")
                                                            .FontSize(7.5f)
                                                            .FontColor(Muted);

                                                        details.Item()
                                                            .Text(
                                                                $"Verified by: {verifiedBy} | " +
                                                                $"Verified: {FormatDate(test.VerificationDateTime)}")
                                                            .FontSize(7.5f)
                                                            .FontColor(Muted);
                                                    });
                                            }
                                        });
                                    });
                            }

                            content.Item()
                                .BorderTop(0.5f)
                                .BorderColor(Border)
                                .PaddingTop(8)
                                .Text(
                                    "End of report. Results and flags reflect " +
                                    "the laboratory records at the time of generation. " +
                                    "Please consult the requesting doctor regarding " +
                                    "clinical interpretation.")
                                .FontSize(8)
                                .FontColor(Muted);
                        });

                    // Consistent branded footer and page numbering
                    page.Footer()
                        .BorderTop(1)
                        .BorderColor(Crimson)
                        .PaddingTop(7)
                        .Row(row =>
                        {
                            row.RelativeItem().Column(footer =>
                            {
                                footer.Item()
                                    .Text("HemaLab | Science with care")
                                    .SemiBold()
                                    .FontSize(8)
                                    .FontColor(Ink);

                                footer.Item()
                                    .Text(Contact)
                                    .FontSize(7)
                                    .FontColor(Muted);
                            });

                            row.ConstantItem(85)
                                .AlignRight()
                                .Text(text =>
                                {
                                    text.DefaultTextStyle(style =>
                                    style.FontSize(8));

                                    text.Span("Page ");
                                    text.CurrentPageNumber();
                                    text.Span(" of ");
                                    text.TotalPages();
                                });
                        });
                });
            });

            byte[] pdfBytes = document.GeneratePdf();

            if (pdfBytes.Length == 0)
            {
                throw new InvalidOperationException(
                    "PDF generation returned an empty document.");
            }

            return new VerifiedResultsPdf(
                request.Doctor.Email,
                doctorName,
                $"Verified-Results-{requestId}.pdf",
                pdfBytes);
        }

        private static IContainer Cell(
            IContainer container,
            string background)
        {
            return container
                .EnsureSpace(35)
                .Background(background)
                .BorderBottom(0.5f)
                .BorderColor(Border)
                .Padding(7);
        }

        private static void Heading(
            IContainer container,
            string value)
        {
            container
                .Background(Paper)
                .Padding(7)
                .Text(value)
                .SemiBold()
                .FontSize(8)
                .FontColor(Ink);
        }

        private static string GetReferenceRange(
            TestRequestDetail test)
        {
            if (!string.IsNullOrWhiteSpace(test.ReferenceRange))
                return test.ReferenceRange;

            if (!string.IsNullOrWhiteSpace(
                test.TestType.NormalQualitativeValue))
            {
                return test.TestType.NormalQualitativeValue;
            }

            return
                test.TestType.NormalRangeMin.ToString(
                    "0.####",
                    CultureInfo.InvariantCulture) +
                " - " +
                test.TestType.NormalRangeMax.ToString(
                    "0.####",
                    CultureInfo.InvariantCulture);
        }

        private static string FormatDate(DateTime? value)
        {
            return value?.ToString(
                "dd MMM yyyy HH:mm",
                CultureInfo.InvariantCulture) ?? "Not recorded";
        }
    }
}