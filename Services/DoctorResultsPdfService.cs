using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;

using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

using System.Globalization;

namespace NMHL.Services
{
    // ============================================================
    // GENERATED DOCTOR RESULT PDF
    // ============================================================

    public sealed record DoctorResultPdf(
        string FileName,
        byte[] PdfBytes);


    // ============================================================
    // DOCTOR RESULT PDF SERVICE
    // ============================================================

    public class DoctorResultsPdfService
    {
        private readonly ApplicationDbContext _context;


        public DoctorResultsPdfService(
            ApplicationDbContext context)
        {
            _context = context;
        }


        // ========================================================
        // GENERATE RESULT PDF
        // ========================================================

        public async Task<DoctorResultPdf> GenerateAsync(
            int testRequestId,
            int doctorId, bool releasedOnly = false)
        {
            // ----------------------------------------------------
            // Load request.
            // The requesting doctor may always access their own result PDF.
            // A different doctor may only access a result after it has been
            // released and either they created the patient account or the
            // patient granted active consent for this specific request.
            // ----------------------------------------------------

            var request =
                await _context.TestRequests
                    .AsNoTracking()
                    .Include(r => r.Patient)
                    .Include(r => r.Doctor)
                    .Include(r => r.TestRequestDetails)
                        .ThenInclude(d => d.TestType)
                            .ThenInclude(t => t.TestCategory)
                    .Include(r => r.TestRequestDetails)
                        .ThenInclude(d => d.Technician)
                    .Include(r => r.TestRequestDetails)
                        .ThenInclude(d => d.VerifiedByTechnician)
                    .FirstOrDefaultAsync(r =>
                        r.TestRequestId == testRequestId &&
                        (
                            r.DoctorId == doctorId ||
                            r.TestRequestDetails.Any(d =>
                                d.ReleasedToPatient &&
                                d.VerificationStatus == VerificationStatus.Verified &&
                                d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                                (r.Patient.CreatedByDoctorId == doctorId ||
                                 r.AccessGrants.Any(a =>
                                     a.DoctorId == doctorId &&
                                     a.Status == AccessStatus.Active &&
                                     a.TestRequestDetailId == d.TestRequestDetailId)))
                        ));


            if (request == null)
            {
                throw new InvalidOperationException(
                    "The test request could not be found.");
            }


            var isOwnRequest = request.DoctorId == doctorId;
            var isCreator = request.Patient.CreatedByDoctorId == doctorId;

            // ----------------------------------------------------
            // Results may be viewed as PDF when completed,
            // and remain available after doctor release.
            // ----------------------------------------------------

            if (!releasedOnly && isOwnRequest && request.Status !=
                    TestRequestStatus.Completed &&
                request.Status !=
                    TestRequestStatus.ReleasedbyDoctor)
            {
                throw new InvalidOperationException(
                    "Results are not yet available for this request.");
            }


            // The patient chooses individual tests, not entire requests.
            // Apply the same granularity when creating a downloadable PDF;
            // otherwise a partial grant would expose unshared results.
            var consentedDetailIds = new HashSet<int>();
            if (!isOwnRequest && !isCreator)
            {
                consentedDetailIds = (await _context.TestRequestAccesses.AsNoTracking()
                    .Where(a => a.TestRequestId == testRequestId &&
                        a.PatientId == request.PatientId && a.DoctorId == doctorId &&
                        a.Status == AccessStatus.Active && a.TestRequestDetailId != null)
                    .Select(a => a.TestRequestDetailId!.Value)
                    .ToListAsync()).ToHashSet();
            }

            var results =
                request.TestRequestDetails
                    .Where(d => (isOwnRequest ||
                        ((isCreator || consentedDetailIds.Contains(d.TestRequestDetailId)) &&
                         d.ReleasedToPatient &&
                         d.VerificationStatus == VerificationStatus.Verified &&
                         d.TestRequestDetailStatus == TestRequestDetailStatus.Completed)) &&
                        (!releasedOnly || (d.ReleasedToPatient &&
                         d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                         d.VerificationStatus == VerificationStatus.Verified)))
                    .OrderBy(d =>
                        d.TestType.TestCategory.CategoryName)
                    .ThenBy(d =>
                        d.TestType.TestName)
                    .ToList();


            if (!results.Any())
            {
                throw new InvalidOperationException(
                    "No test results were found.");
            }


            // ----------------------------------------------------
            // Every result must be verified before a doctor report
            // may be generated.
            // ----------------------------------------------------

            if (results.Any(d =>
                d.VerificationStatus !=
                    VerificationStatus.Verified))
            {
                throw new InvalidOperationException(
                    "All results must be verified before the PDF can be generated.");
            }


            var patientName =
                $"{request.Patient.FirstName} " +
                $"{request.Patient.LastName}";


            var doctorName =
                $"Dr. {request.Doctor.FirstName} " +
                $"{request.Doctor.LastName}";


            var generatedDate =
                DateTime.Now;


            // ----------------------------------------------------
            // QuestPDF licence
            // ----------------------------------------------------

            QuestPDF.Settings.License =
                LicenseType.Community;


            // ====================================================
            // CREATE PDF
            // ====================================================

            var document =
                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(
                            PageSizes.A4);

                        page.Margin(
                            35);

                        page.DefaultTextStyle(style =>
                            style
                                .FontFamily("Lato")
                                .FontSize(9));


                        // =========================================
                        // HEADER
                        // =========================================

                        page.Header()
                            .Column(header =>
                            {
                                header.Spacing(3);


                                header.Item()
                                    .Text(
                                        "Nelson Mandela Bay Haematology Laboratory")
                                    .FontSize(17)
                                    .Bold()
                                    .FontColor(
                                        Colors.Red.Darken3);


                                header.Item()
                                    .Text(
                                        "Laboratory Test Results")
                                    .FontSize(13)
                                    .Bold();


                                header.Item()
                                    .Text(
                                        $"Request: {request.RequestNumber}")
                                    .FontSize(9)
                                    .FontColor(
                                        Colors.Grey.Darken1);
                            });


                        // =========================================
                        // CONTENT
                        // =========================================

                        page.Content()
                            .PaddingVertical(15)
                            .Column(content =>
                            {
                                content.Spacing(10);


                                // =================================
                                // PATIENT / REQUEST INFORMATION
                                // =================================

                                content.Item()
                                    .Border(1)
                                    .BorderColor(
                                        Colors.Grey.Lighten2)
                                    .Padding(10)
                                    .Column(info =>
                                    {
                                        info.Spacing(5);


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "Patient: ")
                                                    .Bold();

                                                text.Span(
                                                    patientName);
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "SA ID: ")
                                                    .Bold();

                                                text.Span(
                                                    request.Patient
                                                        .IDNumber);
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "Date of Birth: ")
                                                    .Bold();

                                                text.Span(
                                                    request.Patient.DOB
                                                        .ToString(
                                                            "dd MMMM yyyy",
                                                            CultureInfo
                                                                .InvariantCulture));
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "Request Date: ")
                                                    .Bold();

                                                text.Span(
                                                    request.RequestDate
                                                        .ToString(
                                                            "dd MMMM yyyy HH:mm",
                                                            CultureInfo
                                                                .InvariantCulture));
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "Urgency: ")
                                                    .Bold();

                                                text.Span(
                                                    request.Urgency
                                                        .ToString());
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "Requesting Doctor: ")
                                                    .Bold();

                                                text.Span(
                                                    doctorName);
                                            });


                                        info.Item()
                                            .Text(text =>
                                            {
                                                text.Span(
                                                    "HPCSA Number: ")
                                                    .Bold();

                                                text.Span(
                                                    request.Doctor
                                                        .HPCSANumber);
                                            });
                                    });


                                // =================================
                                // CLINICAL NOTES
                                // =================================

                                if ((isOwnRequest || isCreator) && !string.IsNullOrWhiteSpace(
                                    request.ClinicalNotes))
                                {
                                    content.Item()
                                        .PaddingTop(4)
                                        .Text(
                                            "Clinical Notes")
                                        .Bold()
                                        .FontSize(11);


                                    content.Item()
                                        .Text(
                                            request.ClinicalNotes);
                                }


                                // =================================
                                // RESULTS HEADING
                                // =================================

                                content.Item()
                                    .PaddingTop(5)
                                    .Text(
                                        "Test Results")
                                    .Bold()
                                    .FontSize(12);


                                // =================================
                                // RESULT TABLE
                                // =================================

                                content.Item()
                                    .Table(table =>
                                    {
                                        table.ColumnsDefinition(
                                            columns =>
                                            {
                                                columns.RelativeColumn(
                                                    2.2f);

                                                columns.RelativeColumn(
                                                    1.3f);

                                                columns.RelativeColumn(
                                                    1.1f);

                                                columns.RelativeColumn(
                                                    1.8f);

                                                columns.RelativeColumn(
                                                    1.1f);
                                            });


                                        // -------------------------
                                        // HEADER
                                        // -------------------------

                                        table.Header(header =>
                                        {
                                            header.Cell()
                                                .Element(HeaderCell)
                                                .Text("Test");

                                            header.Cell()
                                                .Element(HeaderCell)
                                                .Text("Result");

                                            header.Cell()
                                                .Element(HeaderCell)
                                                .Text("Units");

                                            header.Cell()
                                                .Element(HeaderCell)
                                                .Text("Reference");

                                            header.Cell()
                                                .Element(HeaderCell)
                                                .Text("Flag");
                                        });


                                        // -------------------------
                                        // RESULT ROWS
                                        // -------------------------

                                        foreach (var result
                                            in results)
                                        {
                                            var abnormal =
                                                result.IsAbnormal ==
                                                    true ||
                                                (
                                                    result.ResultFlag
                                                        .HasValue &&
                                                    result.ResultFlag
                                                        .Value !=
                                                        ResultFlag.Normal
                                                );


                                            var flag =
                                                result.ResultFlag
                                                    ?.ToString()
                                                ??
                                                (
                                                    result.IsAbnormal ==
                                                        true
                                                        ? "Abnormal"
                                                        : "Normal"
                                                );


                                            table.Cell()
                                                .Element(BodyCell)
                                                .Text(
                                                    result.TestType
                                                        .TestName);


                                            table.Cell()
                                                .Element(BodyCell)
                                                .Text(
                                                    result.ResultValue
                                                        ?? "—")
                                                .Bold()
                                                .FontColor(
                                                    abnormal
                                                        ? Colors.Red
                                                            .Darken2
                                                        : Colors.Black);


                                            table.Cell()
                                                .Element(BodyCell)
                                                .Text(
                                                    result.TestType
                                                        .UnitsOfMeasurement
                                                    ?? "");


                                            table.Cell()
                                                .Element(BodyCell)
                                                .Text(
                                                    GetReferenceRange(
                                                        result));


                                            table.Cell()
                                                .Element(BodyCell)
                                                .Text(
                                                    flag)
                                                .Bold()
                                                .FontColor(
                                                    abnormal
                                                        ? Colors.Red
                                                            .Darken2
                                                        : Colors.Green
                                                            .Darken2);
                                        }
                                    });


                                // =================================
                                // RESULT NOTES
                                // =================================

                                foreach (var result in results)
                                {
                                    if (string.IsNullOrWhiteSpace(
                                        result.ResultNotes))
                                    {
                                        continue;
                                    }


                                    content.Item()
                                        .PaddingTop(5)
                                        .Text(text =>
                                        {
                                            text.Span(
                                                $"{result.TestType.TestName}: ")
                                                .Bold();

                                            text.Span(
                                                result.ResultNotes);
                                        });
                                }


                                // =================================
                                // DOCTOR RELEASE NOTE
                                // =================================

                                if ((isOwnRequest || isCreator) && !string.IsNullOrWhiteSpace(
                                    request.ReleaseNote))
                                {
                                    content.Item()
                                        .PaddingTop(8)
                                        .BorderTop(1)
                                        .BorderColor(
                                            Colors.Grey.Lighten2)
                                        .PaddingTop(8)
                                        .Column(note =>
                                        {
                                            note.Spacing(4);


                                            note.Item()
                                                .Text(
                                                    "Doctor's Note")
                                                .Bold()
                                                .FontSize(11);


                                            note.Item()
                                                .Text(
                                                    request.ReleaseNote);


                                            if (request.DateReleased
                                                .HasValue)
                                            {
                                                note.Item()
                                                    .Text(
                                                        $"Released: " +
                                                        $"{request.DateReleased.Value:dd MMMM yyyy HH:mm}")
                                                    .FontSize(8)
                                                    .FontColor(
                                                        Colors.Grey
                                                            .Darken1);
                                            }
                                        });
                                }


                                // =================================
                                // VERIFICATION MESSAGE
                                // =================================

                                content.Item()
                                    .PaddingTop(10)
                                    .Text(
                                        "All results contained in this report " +
                                        "have been verified by an authorised " +
                                        "laboratory technician.")
                                    .FontSize(8)
                                    .Italic()
                                    .FontColor(
                                        Colors.Grey.Darken1);


                                content.Item()
                                    .Text(
                                        $"Report generated: " +
                                        $"{generatedDate:dd MMMM yyyy HH:mm}")
                                    .FontSize(8)
                                    .FontColor(
                                        Colors.Grey.Darken1);
                            });


                        // =========================================
                        // FOOTER
                        // =========================================

                        page.Footer()
                            .AlignCenter()
                            .Text(text =>
                            {
                                text.DefaultTextStyle(
                                    style =>
                                        style
                                            .FontSize(8)
                                            .FontColor(
                                                Colors.Grey
                                                    .Darken1));


                                text.Span(
                                    $"NMB-HLabSys | " +
                                    $"{request.RequestNumber} | Page ");


                                text.CurrentPageNumber();

                                text.Span(" of ");

                                text.TotalPages();
                            });
                    });
                });


            var pdfBytes =
                document.GeneratePdf();


            if (pdfBytes == null ||
                pdfBytes.Length == 0)
            {
                throw new InvalidOperationException(
                    "PDF generation failed.");
            }


            // ----------------------------------------------------
            // Use request number in filename.
            // ----------------------------------------------------

            var safeRequestNumber =
                request.RequestNumber
                    .Replace("/", "-")
                    .Replace("\\", "-");


            return new DoctorResultPdf(
                $"Lab-Results-{safeRequestNumber}.pdf",
                pdfBytes);
        }


        // ========================================================
        // PDF TABLE HEADER
        // ========================================================

        private static IContainer HeaderCell(
            IContainer container)
        {
            return container
                .Background(
                    Colors.Grey.Lighten3)
                .BorderBottom(1)
                .BorderColor(
                    Colors.Grey.Lighten1)
                .Padding(6);
        }


        // ========================================================
        // PDF TABLE BODY
        // ========================================================

        private static IContainer BodyCell(
            IContainer container)
        {
            return container
                .BorderBottom(1)
                .BorderColor(
                    Colors.Grey.Lighten2)
                .Padding(6);
        }


        // ========================================================
        // GET RESULT REFERENCE RANGE
        // ========================================================

        private static string GetReferenceRange(
            TestRequestDetail result)
        {
            // Use the saved reference range first.
            if (!string.IsNullOrWhiteSpace(
                result.ReferenceRange))
            {
                return result.ReferenceRange;
            }


            // Qualitative result.
            if (!string.IsNullOrWhiteSpace(
                result.TestType.NormalQualitativeValue))
            {
                return result.TestType
                    .NormalQualitativeValue;
            }


            // Numeric result.
            return
                result.TestType.NormalRangeMin
                    .ToString(
                        "0.####",
                        CultureInfo.InvariantCulture)
                +
                " - "
                +
                result.TestType.NormalRangeMax
                    .ToString(
                        "0.####",
                        CultureInfo.InvariantCulture);
        }
    }
}