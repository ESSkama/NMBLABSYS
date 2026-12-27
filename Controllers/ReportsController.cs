using NMHL.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using System.Security.Claims;

namespace NMHL.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[TypeFilter(typeof(NMHL.Filters.PatientFirstLoginFilter))]
public class ReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<ReportsController> _logger;
    public ReportsController(ApplicationDbContext context, ILogger<ReportsController> logger)
    { _context = context; _logger = logger; }

    [HttpGet, Authorize(Roles = "Patient")]
    public async Task<IActionResult> Patient([FromQuery] LaboratoryReportFilter filter)
    {
        var model = await BuildPatientReport(filter);
        return model == null ? NotFound("No patient profile is linked to this account.")
            : View("Index", model);
    }

    [HttpGet, Authorize(Roles = "Patient")]
    public async Task<IActionResult> PatientPdf([FromQuery] LaboratoryReportFilter filter, bool preview = false)
    {
        var model = await BuildPatientReport(filter);
        return model == null ? NotFound("No patient profile is linked to this account.")
            : await Download(model, preview);
    }

    [HttpGet, Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Admin([FromQuery] LaboratoryReportFilter filter)
        => View("Index", await BuildAdminReport(filter));

    [HttpGet, Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> AdminPdf([FromQuery] LaboratoryReportFilter filter, bool preview = false)
        => await Download(await BuildAdminReport(filter), preview);

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> AdminSelectionPdf(
        [FromForm] LaboratoryReportFilter filter,
        [FromForm] string[] selectedKeys,
        [FromForm] string scope,
        [FromQuery] bool preview = false)
    {
        // Rebuild from the database; never trust posted row names, counts or values.
        var model = await BuildAdminReport(filter);
        if (!ModelState.IsValid) return preview ? BadRequest("Please check the report filters and select between 1 and 500 valid entries.") : View("Index", model);
        if (scope != "selected" && scope != "all")
        {
            ModelState.AddModelError("", "Choose Download selected or Download all filtered.");
            return preview ? BadRequest("Please check the report filters and select between 1 and 500 valid entries.") : View("Index", model);
        }
        if (scope == "selected")
        {
            var keys = (selectedKeys ?? Array.Empty<string>()).ToHashSet(StringComparer.Ordinal);
            if (keys.Count == 0)
                ModelState.AddModelError("", "Select at least one entry to download.");
            else if (keys.Count > 500)
                ModelState.AddModelError("", "Select at most 500 entries, or use Download all filtered.");
            else if (keys.Any(key => !model.Rows.Any(row => row.EntryKey == key)))
                ModelState.AddModelError("", "Some selected entries no longer match these filters. Preview the report again and reselect your entries.");
            if (!ModelState.IsValid) return preview ? BadRequest("Please check the report filters and select between 1 and 500 valid entries.") : View("Index", model);
            model.Rows = model.Rows.Where(row => keys.Contains(row.EntryKey)).ToList();
            model.DownloadScope = $"Selected entries only ({model.Rows.Count})";
        }
        return await Download(model, preview);
    }

    private async Task<LaboratoryReportViewModel?> BuildPatientReport(LaboratoryReportFilter filter)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return null;
        var patient = await _context.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.IdentityUserId == userId);
        if (patient == null) return null;

        // Defaults apply only on the first visit, not after invalid input.
        if (!Request.Query.ContainsKey("FromDate") && !Request.Query.ContainsKey("ToDate")
            && !Request.Query.ContainsKey("Filter.FromDate") && !Request.Query.ContainsKey("Filter.ToDate"))
        {
            filter.FromDate = DateTime.Today.AddMonths(-6);
            filter.ToDate = DateTime.Today;
        }
        if (!filter.FromDate.HasValue || !filter.ToDate.HasValue)
            ModelState.AddModelError("", "Choose a from date and a to date for your results.");

        var model = new LaboratoryReportViewModel
        {
            Filter = filter,
            IsPatientReport = true,
            PatientName = patient.FirstName + " " + patient.LastName,
            PatientIdNumber = patient.IDNumber,
            PatientDateOfBirth = patient.DOB.ToString("dd MMM yyyy"),
            Subject = $"{patient.FullName} | Date of birth: {patient.DOB:dd MMM yyyy}",
            Description = "Results released by your doctor, grouped by test category. " +
                "Dates are test completion dates; a missing completion date uses the request date, marked below."
        };
        // Medical history is a current snapshot; the date filter applies only to lab results.
        var clinical = await _context.DoctorClinicalEntries.AsNoTracking()
            .Where(e => e.PatientId == patient.PatientId &&
                (e.RecordType == "Condition" || e.RecordType == "Allergy" || e.RecordType == "Medication"))
            .Include(e => e.Doctor)
            .OrderByDescending(e => e.RecordedUtc)
            .ToListAsync();

        var conditionIds = clinical.Where(e => e.RecordType == "Condition")
            .Select(e => e.CatalogueItemId).Distinct().ToList();
        var allergyIds = clinical.Where(e => e.RecordType == "Allergy")
            .Select(e => e.CatalogueItemId).Distinct().ToList();
        var medicationIds = clinical.Where(e => e.RecordType == "Medication")
            .Select(e => e.CatalogueItemId).Distinct().ToList();
        var conditions = await _context.Conditions.AsNoTracking()
            .Where(c => conditionIds.Contains(c.ConditionId))
            .ToDictionaryAsync(c => c.ConditionId, c => c.ConditionName);
        var allergies = await _context.Allergies.AsNoTracking()
            .Where(a => allergyIds.Contains(a.AllergyId))
            .ToDictionaryAsync(a => a.AllergyId, a => a.AllergyName);
        var medications = await _context.Medications.AsNoTracking()
            .Where(m => medicationIds.Contains(m.MedicationId))
            .ToDictionaryAsync(m => m.MedicationId, m => m.MedicationName);

        model.MedicalHistory = clinical.Select(e => new PatientReportMedicalEntry
        {
            RecordType = e.RecordType,
            Source = "Doctor-recorded",
            Name = e.RecordType switch
            {
                "Condition" => conditions.GetValueOrDefault(e.CatalogueItemId, "Condition"),
                "Allergy" => allergies.GetValueOrDefault(e.CatalogueItemId, "Allergy"),
                _ => medications.GetValueOrDefault(e.CatalogueItemId, "Medication")
            },
            DoctorName = e.Doctor == null ? "Doctor not recorded"
                : "Dr. " + e.Doctor.FirstName + " " + e.Doctor.LastName,
            RecordedDate = e.RecordedUtc.ToLocalTime(),
            IsActive = e.IsActive,
            Details = e.Notes ?? ""
        }).ToList();

        // Only valid, released results can be selected. Do not trust posted/query IDs.
        // Include patient-managed history too; doctor-authored entries remain separate.
        var ownConditions = await _context.PatientConditions.AsNoTracking()
            .Where(e => e.PatientId == patient.PatientId)
            .Include(e => e.Condition).ToListAsync();
        model.MedicalHistory.AddRange(ownConditions.Select(e => new PatientReportMedicalEntry
        {
            RecordType = "Condition",
            Source = "Patient record",
            Name = e.Condition.ConditionName,
            DoctorName = string.IsNullOrWhiteSpace(e.DiagnosedBy) ? "Not recorded" : e.DiagnosedBy,
            RecordedDate = e.DiagnosisDate,
            IsActive = e.IsActive
        }));
        var ownAllergies = await _context.PatientAllergies.AsNoTracking()
            .Where(e => e.PatientId == patient.PatientId)
            .Include(e => e.Allergy).ToListAsync();
        model.MedicalHistory.AddRange(ownAllergies.Select(e => new PatientReportMedicalEntry
        {
            RecordType = "Allergy",
            Source = "Patient record",
            Name = e.Allergy.AllergyName,
            DoctorName = string.IsNullOrWhiteSpace(e.DiagnosedBy) ? "Not recorded" : e.DiagnosedBy,
            RecordedDate = e.FirstReactionDate ?? e.CreatedDate,
            IsActive = e.IsActive,
            Details = e.ReactionDescription ?? ""
        }));
        var ownMedications = await _context.PatientMedications.AsNoTracking()
            .Where(e => e.PatientId == patient.PatientId)
            .Include(e => e.Medication).ToListAsync();
        model.MedicalHistory.AddRange(ownMedications.Select(e => new PatientReportMedicalEntry
        {
            RecordType = "Medication",
            Source = "Patient record",
            Name = e.Medication.MedicationName,
            DoctorName = string.IsNullOrWhiteSpace(e.PrescribedBy) ? "Not recorded" : e.PrescribedBy,
            RecordedDate = e.StartDate,
            IsActive = e.IsActive,
            Details = string.Join(" · ", new[] { e.Dosage, e.Frequency }.Where(s => !string.IsNullOrWhiteSpace(s)))
        }));
        model.MedicalHistory = model.MedicalHistory
            .OrderBy(e => e.RecordType).ThenBy(e => e.Name).ThenByDescending(e => e.RecordedDate)
            .ToList();

        if (filter.SelectionMode != "All" && filter.SelectionMode != "Selected")
            ModelState.AddModelError(nameof(filter.SelectionMode), "Choose all results or selected results.");
        filter.SelectedDetailIds ??= new List<int>();
        if (filter.SelectionMode == "Selected" && filter.SelectedDetailIds.Distinct().Count() > 500)
            ModelState.AddModelError(nameof(filter.SelectedDetailIds), "Select no more than 500 tests.");
        if (filter.SelectionMode == "Selected" && filter.SelectedDetailIds.Count == 0)
            ModelState.AddModelError(nameof(filter.SelectedDetailIds), "Select at least one released test.");
        if (!ModelState.IsValid) return model;

        var from = filter.FromDate!.Value.Date;
        var until = filter.ToDate!.Value.Date.AddDays(1);
        var details = await _context.TestRequestDetails.AsNoTracking()
            .Where(d => d.TestRequest.PatientId == patient.PatientId
                && d.ReleasedToPatient
                && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed
                && d.VerificationStatus == VerificationStatus.Verified
                && d.ResultValue != null && d.ResultValue.Trim() != ""
                && (d.TestCompletionDate ?? d.TestRequest.RequestDate) >= from
                && (d.TestCompletionDate ?? d.TestRequest.RequestDate) < until)
            .Include(d => d.TestType).ThenInclude(t => t.TestCategory)
            .Include(d => d.TestRequest).ThenInclude(r => r.Doctor)
            .OrderBy(d => d.TestType.TestCategory.CategoryName)
            .ThenBy(d => d.TestType.TestName)
            .ThenBy(d => d.TestCompletionDate ?? d.TestRequest.RequestDate)
            .ThenBy(d => d.TestRequestDetailId)
            .ToListAsync();

        model.AvailableTests = details.Select(d => new PatientReportSelectableTest
        {
            DetailId = d.TestRequestDetailId,
            RequestId = d.TestRequestId,
            RequestNumber = d.TestRequest.RequestNumber,
            TestName = d.TestType.TestName,
            TestDate = d.TestCompletionDate ?? d.TestRequest.RequestDate
        }).ToList();

        // Security boundary: only the verified, completed, individually released
        // test details belonging to the signed-in patient and chosen period are eligible.
        // When a doctor releases a whole request, each releasable detail must receive
        // ReleasedToPatient = true in the doctor's release action.
        // A request-level status by itself never unlocks individual results.
        if (filter.SelectionMode == "Selected")
        {
            var chosen = filter.SelectedDetailIds.ToHashSet();
            var eligible = details.Select(d => d.TestRequestDetailId).ToHashSet();
            if (!chosen.IsSubsetOf(eligible))
            {
                ModelState.AddModelError(nameof(filter.SelectedDetailIds),
                    "Some selected tests are not available. Refresh the report and choose again.");
                return model;
            }
            details = details.Where(d => chosen.Contains(d.TestRequestDetailId)).ToList();
        }

        var contexts = await PatientResultContextBuilder.BuildAsync(_context, patient.PatientId,
            details.Select(d => d.TestRequestDetailId));
        model.Rows = details.Select(d => new LaboratoryReportRow
        {
            EntryId = d.TestRequestDetailId,
            ResultContext = contexts.GetValueOrDefault(d.TestRequestDetailId),
            Section = "Test results",
            CategoryId = d.TestType.TestCategoryId,
            Category = d.TestType.TestCategory.CategoryName,
            Name = d.TestType.TestName,
            Value = d.ResultValue,
            Unit = d.TestType.UnitsOfMeasurement,
            ReferenceRange = string.IsNullOrWhiteSpace(d.ReferenceRange) ? "Not recorded" : d.ReferenceRange,
            Flag = d.ResultFlag?.ToString() ?? (d.IsAbnormal == true ? "Abnormal"
                : d.IsAbnormal == false ? "Normal" : "Not recorded"),
            Date = d.TestCompletionDate ?? d.TestRequest.RequestDate,
            UsesRequestDate = !d.TestCompletionDate.HasValue,
            RequestId = d.TestRequestId,
            Doctor = $"{d.TestRequest.Doctor.FirstName} {d.TestRequest.Doctor.LastName}",
            Notes = d.PatientReleaseNote ?? ""
        }).ToList();
        return model;
    }

    // IdentityUser does not contain FirstName/LastName by default.
    // Read the administrator's full name from authenticated claims when supplied
    // by the login/profile subsystem; never substitute the email as a full name.
    private string GetCurrentAdminFullName()
    {
        var first = User.FindFirst(ClaimTypes.GivenName)?.Value
            ?? User.FindFirst("FirstName")?.Value
            ?? User.FindFirst("given_name")?.Value;
        var last = User.FindFirst(ClaimTypes.Surname)?.Value
            ?? User.FindFirst("LastName")?.Value
            ?? User.FindFirst("family_name")?.Value;
        var full = string.Join(" ", new[] { first, last }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim()));
        return string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(last)
            ? "Administrator (full name unavailable)"
            : full;
    }

    private async Task<LaboratoryReportViewModel> BuildAdminReport(LaboratoryReportFilter filter)
    {
        var model = new LaboratoryReportViewModel
        {
            Filter = filter,
            Subject = "Medical reference catalogue | Generated by: " + GetCurrentAdminFullName(),
            Description = "Conditions, allergies and medications, organised by category. Patient counts include active records added by patients and doctors."
        };
        if (!ModelState.IsValid) return model;

        // Separate queries run sequentially because they share one DbContext.
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Conditions)
            model.Rows.AddRange(await FilterCatalogue(_context.Conditions.AsNoTracking()
                .Select(c => new LaboratoryReportRow
                {
                    Section = "Conditions",
                    EntryId = c.ConditionId,
                    CategoryId = c.CategoryConditionId,
                    Category = c.CategoryCondition.CategoryName,
                    CategoryActive = c.CategoryCondition.IsActive,
                    Name = c.ConditionName,
                    PatientCount = _context.PatientConditions.Where(p => p.ConditionId == c.ConditionId && p.IsActive)
                        .Select(p => p.PatientId).Distinct().Count(),
                    Value = c.IsChronic ? "Chronic condition" : "Non-chronic condition",
                    Notes = c.Description ?? "",
                    IsActive = c.IsActive,
                    Date = c.CreatedDate
                }), filter).ToListAsync());
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Allergies)
            model.Rows.AddRange(await FilterCatalogue(_context.Allergies.AsNoTracking()
                .Select(a => new LaboratoryReportRow
                {
                    Section = "Allergies",
                    EntryId = a.AllergyId,
                    CategoryId = a.CategoryAllergyId,
                    Category = a.CategoryAllergy.CategoryName,
                    CategoryActive = a.CategoryAllergy.IsActive,
                    Name = a.AllergyName,
                    PatientCount = _context.PatientAllergies.Where(p => p.AllergyId == a.AllergyId && p.IsActive)
                        .Select(p => p.PatientId).Distinct().Count(),
                    Value = a.CommonReactions ?? "No common reactions recorded",
                    Notes = a.Description ?? "",
                    IsActive = a.IsActive,
                    Date = a.CreatedDate
                }), filter).ToListAsync());
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Medications)
            model.Rows.AddRange(await FilterCatalogue(_context.Medications.AsNoTracking()
                .Select(m => new LaboratoryReportRow
                {
                    Section = "Medications",
                    EntryId = m.MedicationId,
                    CategoryId = m.CategoryMedicationId,
                    Category = m.CategoryMedication.CategoryName,
                    CategoryActive = m.CategoryMedication.IsActive,
                    Name = m.MedicationName,
                    PatientCount = _context.PatientMedications.Where(p => p.MedicationId == m.MedicationId && p.IsActive)
                        .Select(p => p.PatientId).Distinct().Count(),
                    Value = (m.Strength ?? "") + " " + (m.DosageForm ?? ""),
                    Notes = m.Description ?? "",
                    IsActive = m.IsActive,
                    Date = m.CreatedDate
                }), filter).ToListAsync());

        model.Rows = model.Rows.OrderBy(r => r.Section).ThenBy(r => r.Category)
            .ThenBy(r => r.Name).ThenBy(r => r.EntryId).ToList();
        // Category choices are independent of entry dates/status, so an empty
        // category report remains a valid, downloadable no-records report.
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Conditions)
        {
            var categories = await _context.CategoryConditions.AsNoTracking().ToListAsync();
            model.CategoryOptions.AddRange(categories.Select(c => new SelectListItem(
                "Conditions — " + c.CategoryName, "Conditions:" + c.CategoryConditionId)));
        }
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Allergies)
        {
            var categories = await _context.CategoryAllergies.AsNoTracking().ToListAsync();
            model.CategoryOptions.AddRange(categories.Select(c => new SelectListItem(
                "Allergies — " + c.CategoryName, "Allergies:" + c.CategoryAllergyId)));
        }
        if (filter.Catalogue is CatalogueReportType.All or CatalogueReportType.Medications)
        {
            var categories = await _context.CategoryMedications.AsNoTracking().ToListAsync();
            model.CategoryOptions.AddRange(categories.Select(c => new SelectListItem(
                "Medications — " + c.CategoryName, "Medications:" + c.CategoryMedicationId)));
        }
        model.CategoryOptions = model.CategoryOptions.OrderBy(option => option.Text).ToList();
        if (!string.IsNullOrWhiteSpace(filter.CategoryKey))
        {
            var category = model.CategoryOptions.FirstOrDefault(option => option.Value == filter.CategoryKey);
            if (category == null)
            {
                ModelState.AddModelError("Filter.CategoryKey",
                    "Choose a category belonging to the selected catalogue, or choose All categories.");
                model.Rows.Clear();
                return model;
            }
            model.CategoryLabel = category.Text;
            model.Rows = model.Rows.Where(row => row.CategoryKey == filter.CategoryKey).ToList();
        }
        // Include active doctor-authored clinical records in the patient-association
        // totals. Count each patient only once per catalogue entry, even when the
        // patient and a doctor both recorded the same item.
        await UpdateCataloguePatientCountsAsync(model);
        return model;
    }

    private async Task UpdateCataloguePatientCountsAsync(LaboratoryReportViewModel model)
    {
        foreach (var section in new[] { "Conditions", "Allergies", "Medications" })
        {
            var rows = model.Rows.Where(r => r.Section == section).ToList();
            if (rows.Count == 0) continue;

            var ids = rows.Select(r => r.EntryId).Distinct().ToList();
            var associations = new List<(int ItemId, int PatientId)>();

            if (section == "Conditions")
            {
                var patientRows = await _context.PatientConditions.AsNoTracking()
                    .Where(p => p.IsActive && ids.Contains(p.ConditionId))
                    .Select(p => new { ItemId = p.ConditionId, p.PatientId })
                    .ToListAsync();
                associations.AddRange(patientRows.Select(p => (p.ItemId, p.PatientId)));
            }
            else if (section == "Allergies")
            {
                var patientRows = await _context.PatientAllergies.AsNoTracking()
                    .Where(p => p.IsActive && ids.Contains(p.AllergyId))
                    .Select(p => new { ItemId = p.AllergyId, p.PatientId })
                    .ToListAsync();
                associations.AddRange(patientRows.Select(p => (p.ItemId, p.PatientId)));
            }
            else
            {
                var patientRows = await _context.PatientMedications.AsNoTracking()
                    .Where(p => p.IsActive && ids.Contains(p.MedicationId))
                    .Select(p => new { ItemId = p.MedicationId, p.PatientId })
                    .ToListAsync();
                associations.AddRange(patientRows.Select(p => (p.ItemId, p.PatientId)));
            }

            var recordType = section switch
            {
                "Conditions" => "Condition",
                "Allergies" => "Allergy",
                _ => "Medication"
            };
            var doctorRows = await _context.DoctorClinicalEntries.AsNoTracking()
                .Where(e => e.RecordType == recordType && e.IsActive && ids.Contains(e.CatalogueItemId))
                .Select(e => new { ItemId = e.CatalogueItemId, e.PatientId })
                .ToListAsync();
            associations.AddRange(doctorRows.Select(e => (e.ItemId, e.PatientId)));

            var patientCounts = associations.GroupBy(a => a.ItemId)
                .ToDictionary(g => g.Key, g => g.Select(a => a.PatientId).Distinct().Count());

            foreach (var row in rows)
                row.PatientCount = patientCounts.GetValueOrDefault(row.EntryId);
        }
    }

    private static IQueryable<LaboratoryReportRow> FilterCatalogue(
        IQueryable<LaboratoryReportRow> query, LaboratoryReportFilter filter)
    {
        if (filter.FromDate.HasValue && filter.ToDate.HasValue)
        {
            var from = filter.FromDate.Value.Date;
            var until = filter.ToDate.Value.Date.AddDays(1);
            query = query.Where(r => r.Date >= from && r.Date < until);
        }
        if (filter.Status != CatalogueReportStatus.All)
        {
            var active = filter.Status == CatalogueReportStatus.Active;
            query = query.Where(r => r.IsActive == active);
        }
        return query;
    }

    private async Task<IActionResult> Download(LaboratoryReportViewModel model, bool inline = false)
    {
        if (!ModelState.IsValid)
            return inline ? BadRequest("Choose a valid date range to preview this report.") : View("Index", model);
        try
        {
            var pdf = LaboratoryReportPdf.Generate(model);
            if (inline) return File(pdf, "application/pdf");
            var name = model.IsPatientReport ? "Patient-results" : "Admin-catalogue";
            return File(pdf, "application/pdf", $"HemaLab-{name}-{model.GeneratedAt:yyyyMMdd-HHmmss}.pdf");
        }
        catch (Exception exception)
        {
            var reference = HttpContext.TraceIdentifier;
            _logger.LogError(exception, "PDF generation failed. Reference {PdfErrorReference}; exception {PdfExceptionType}; inline {Inline}.",
                reference, exception.GetType().FullName, inline);
            var message = $"The PDF could not be generated. Error reference: {reference}. Please provide this reference to support.";
            // Keep the complete exception in server logs, not in the patient's browser.
            if (inline) return StatusCode(500, message);
            ModelState.AddModelError("", message);
            return View("Index", model);
        }
    }
}
