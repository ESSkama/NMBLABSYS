using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;
using System.Net;

namespace NMHL.Controllers;

[Authorize(Roles = "Patient")]
[TypeFilter(typeof(NMHL.Filters.PatientFirstLoginFilter))]
public partial class ConsentController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _users;
    private readonly ConsentEmailQueue _emailQueue;
    private readonly ILogger<ConsentController> _logger;

    public ConsentController(ApplicationDbContext context, UserManager<IdentityUser> users, ConsentEmailQueue emailQueue, ILogger<ConsentController> logger)
    {
        _context = context;
        _users = users;
        _emailQueue = emailQueue;
        _logger = logger;
    }

    private async Task<Patient?> PatientAsync() =>
        await _context.Patients.FirstOrDefaultAsync(p => p.IdentityUserId == _users.GetUserId(User));

    private IQueryable<TestRequestAccess> Accesses(int patientId) =>
        _context.TestRequestAccesses
            .Where(a => a.PatientId == patientId && a.TestRequestDetailId != null)
            .Include(a => a.Doctor)
            .Include(a => a.TestRequestDetail!).ThenInclude(d => d.TestType)
            .Include(a => a.TestRequest);

    /* ---- AJAX helper: true when the request came from consent-reference.js ---- */
    private bool IsAjax() =>
        string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

    /* ================================================================
       INDEX
       ================================================================ */
    public async Task<IActionResult> Index()
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        var model = await Accesses(p.PatientId)
            .AsNoTracking()
            .OrderByDescending(a => a.GrantedDate)
            .ToListAsync();

        // Set of TestRequestDetailIds that are eligible to be shared
        // (completed, verified, released). Used by the view to compute
        // "Full Access" vs "X/Y tests" status.
        ViewBag.EligibleConsentTestIds = await EligibleTestIds(p.PatientId);
        // Medical-history access is independent of released-test consent.
        ViewBag.MedicalHistoryConsents = await _context.MedicalHistoryConsents
            .AsNoTracking().Include(x => x.Doctor)
            .Where(x => x.PatientId == p.PatientId)
            .OrderByDescending(x => x.RequestedUtc).ToListAsync();

        return View(model);
    }

    private Task<List<int>> EligibleTestIds(int patientId) =>
        _context.TestRequestDetails
            .AsNoTracking()
            .Where(d => d.TestRequest.PatientId == patientId
                        && d.ReleasedToPatient
                        && d.VerificationStatus == VerificationStatus.Verified
                        && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed)
            .Select(d => d.TestRequestDetailId)
            .ToListAsync();

    /* ================================================================
       SHARED POPULATION
       ================================================================ */
    private async Task Populate(GranularGrantViewModel m, int patientId)
    {
        m.Doctors = await _context.Doctors.AsNoTracking()
            .Where(d => d.IsActive)
            .OrderBy(d => d.LastName)
            .ToListAsync();

        m.Tests = await _context.TestRequestDetails.AsNoTracking()
            .Include(d => d.TestType)
            .Include(d => d.TestRequest)
            .Where(d => d.TestRequest.PatientId == patientId
                        && d.ReleasedToPatient
                        && d.VerificationStatus == VerificationStatus.Verified
                        && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed)
            .OrderBy(d => d.TestType.TestName)
            .ThenBy(d => d.TestCompletionDate)
            .ToListAsync();
    }

    private async Task PopulateManage(ManageConsentViewModel model, int patientId)
    {
        var source = new GranularGrantViewModel();
        await Populate(source, patientId);
        model.Doctors = source.Doctors;
        model.Tests = source.Tests;
    }

    /* ================================================================
       GRANT ACCESS
       ================================================================ */
    [HttpGet]
    public async Task<IActionResult> GrantAccess()
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        var m = new GranularGrantViewModel();
        await Populate(m, p.PatientId);

        return IsAjax() ? PartialView(m) : View(m);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantAccess(GranularGrantViewModel m)
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        await Populate(m, p.PatientId);

        var ids = (m.SelectedDetailIds ?? new List<int>()).Distinct().ToList();
        var selected = m.Tests.Where(d => ids.Contains(d.TestRequestDetailId)).ToList();

        if (!m.Doctors.Any(d => d.DoctorId == m.DoctorId))
            ModelState.AddModelError("DoctorId", "Select an active doctor.");
        if (ids.Count == 0 || selected.Count != ids.Count)
            ModelState.AddModelError("SelectedDetailIds", "Select only your released tests.");

        if (!ModelState.IsValid)
            return IsAjax() ? PartialView(m) : View(m);

        // Fetch all existing permissions once, rather than once per selected test.
        var existingAccess = await _context.TestRequestAccesses
            .Where(a => a.DoctorId == m.DoctorId && a.TestRequestDetailId.HasValue
                && ids.Contains(a.TestRequestDetailId.Value)).ToListAsync();
        if (existingAccess.Any(a => a.PatientId != p.PatientId)) return Forbid();
        var accessByDetail = existingAccess.ToDictionary(a => a.TestRequestDetailId!.Value);
        var changed = new List<string>();
        foreach (var d in selected)
        {
            accessByDetail.TryGetValue(d.TestRequestDetailId, out var a);

            if (a != null && a.PatientId != p.PatientId) return Forbid();
            if (a?.Status == AccessStatus.Active) continue;

            if (a == null)
            {
                a = new TestRequestAccess
                {
                    PatientId = p.PatientId,
                    DoctorId = m.DoctorId,
                    TestRequestId = d.TestRequestId,
                    TestRequestDetailId = d.TestRequestDetailId
                };
                _context.Add(a);
            }

            a.Status = AccessStatus.Active;
            a.GrantedDate = DateTime.Now;
            a.GrantedBy = User.Identity?.Name ?? "Patient";
            a.RevokedDate = null;
            a.RevokedReason = null;
            a.RevokedBy = null;
            a.UpdatedDate = DateTime.Now;

            Log(a, "Granted", d.TestType.TestName, "Patient granted this specific test.");
            changed.Add(d.TestType.TestName);
        }

        await _context.SaveChangesAsync();
        if (changed.Count > 0)
            await Notify(m.Doctors.First(d => d.DoctorId == m.DoctorId), p, "granted", changed);

        TempData["SuccessMessage"] = "Selected test access granted.";
        return IsAjax() ? Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) })
            : RedirectToAction(nameof(Index));
    }

    /* ================================================================
       MANAGE ACCESS
       ================================================================ */
    [HttpGet]
    public async Task<IActionResult> ManageAccess(int doctorId)
    {
        var patient = await PatientAsync();
        if (patient == null) return Forbid();

        var model = new ManageConsentViewModel { DoctorId = doctorId };
        await PopulateManage(model, patient.PatientId);

        if (!model.Doctors.Any(d => d.DoctorId == doctorId)) return NotFound();

        model.SelectedDetailIds = await Accesses(patient.PatientId)
            .Where(a => a.DoctorId == doctorId && a.Status == AccessStatus.Active)
            .Select(a => a.TestRequestDetailId!.Value)
            .ToListAsync();

        // Recent access history for this doctor/patient — rendered inside the modal
        var historyRows = await _context.ConsentLogs
            .Where(l => l.PatientId == patient.PatientId && l.DoctorId == doctorId)
            .OrderByDescending(l => l.ActionDate)
            .Take(8)
            .Select(l => new { l.ActionDate, l.Action, l.Details, l.SharedTestDetails })
            .ToListAsync();

        if (historyRows.Any())
        {
            var html = string.Join("<br />", historyRows.Select(l =>
                $"&bull; {l.ActionDate:yyyy-MM-dd}: {WebUtility.HtmlEncode(l.Action)} &mdash; {WebUtility.HtmlEncode(l.Details ?? l.SharedTestDetails ?? "—")}"));
            ViewBag.AccessHistory = html;
        }

        return IsAjax() ? PartialView(model) : View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ManageAccess(ManageConsentViewModel model)
    {
        var patient = await PatientAsync();
        if (patient == null) return Forbid();

        await PopulateManage(model, patient.PatientId);

        var doctor = model.Doctors.FirstOrDefault(d => d.DoctorId == model.DoctorId);
        if (doctor == null) ModelState.AddModelError("DoctorId", "Select an active doctor.");

        var ids = (model.SelectedDetailIds ?? new List<int>()).Distinct().ToList();
        if (model.Tests.Count(t => ids.Contains(t.TestRequestDetailId)) != ids.Count)
            ModelState.AddModelError("SelectedDetailIds", "Select only your tests released by your doctor.");

        if (!ModelState.IsValid)
        {
            // Rebuild the history so validation-failed view still shows it
            var historyRows = await _context.ConsentLogs
                .Where(l => l.PatientId == patient.PatientId && l.DoctorId == model.DoctorId)
                .OrderByDescending(l => l.ActionDate)
                .Take(8)
                .Select(l => new { l.ActionDate, l.Action, l.Details, l.SharedTestDetails })
                .ToListAsync();

            if (historyRows.Any())
            {
                ViewBag.AccessHistory = string.Join("<br />", historyRows.Select(l =>
                    $"&bull; {l.ActionDate:yyyy-MM-dd}: {WebUtility.HtmlEncode(l.Action)} &mdash; {WebUtility.HtmlEncode(l.Details ?? l.SharedTestDetails ?? "—")}"));
            }

            return IsAjax() ? PartialView(model) : View(model);
        }

        var existing = await Accesses(patient.PatientId).Where(a => a.DoctorId == model.DoctorId).ToListAsync();
        var granted = new List<string>();
        var revoked = new List<string>();

        // Revoke anything previously active but not in the new selection
        foreach (var access in existing.Where(a => a.Status == AccessStatus.Active && !ids.Contains(a.TestRequestDetailId!.Value)))
        {
            access.Status = AccessStatus.Revoked;
            access.RevokedDate = DateTime.Now;
            access.RevokedBy = User.Identity?.Name ?? "Patient";
            access.RevokedReason = "Patient updated selected test permissions.";
            access.UpdatedDate = DateTime.Now;

            Log(access, "Revoked", access.TestRequestDetail!.TestType.TestName, access.RevokedReason);
            revoked.Add(access.TestRequestDetail.TestType.TestName);
        }

        // Grant or re-grant everything in the new selection
        foreach (var test in model.Tests.Where(t => ids.Contains(t.TestRequestDetailId)))
        {
            var access = existing.FirstOrDefault(a => a.TestRequestDetailId == test.TestRequestDetailId);
            if (access?.Status == AccessStatus.Active) continue;

            if (access == null)
            {
                access = new TestRequestAccess
                {
                    PatientId = patient.PatientId,
                    DoctorId = model.DoctorId,
                    TestRequestId = test.TestRequestId,
                    TestRequestDetailId = test.TestRequestDetailId
                };
                _context.TestRequestAccesses.Add(access);
            }

            access.Status = AccessStatus.Active;
            access.GrantedDate = DateTime.Now;
            access.GrantedBy = User.Identity?.Name ?? "Patient";
            access.RevokedDate = null;
            access.RevokedBy = null;
            access.RevokedReason = null;
            access.UpdatedDate = DateTime.Now;

            Log(access, "Granted", test.TestType.TestName, "Patient selected this specific released test.");
            granted.Add(test.TestType.TestName);
        }

        await _context.SaveChangesAsync();
        if (granted.Count > 0) await Notify(doctor!, patient, "granted", granted);
        if (revoked.Count > 0) await Notify(doctor!, patient, "revoked", revoked);

        TempData["SuccessMessage"] = "Selected test permissions saved.";
        return IsAjax() ? Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) })
            : RedirectToAction(nameof(Index));
    }

    /* ================================================================
       REVOKE (single + bulk)
       ================================================================ */
    private void Log(TestRequestAccess a, string action, string test, string details) =>
        _context.ConsentLogs.Add(new ConsentLog
        {
            PatientId = a.PatientId,
            DoctorId = a.DoctorId,
            TestRequestId = a.TestRequestId,
            Action = action,
            Details = details,
            SharedTestDetails = $"{test} (test result {a.TestRequestDetailId})",
            PerformedBy = User.Identity?.Name ?? "Patient",
            ActionDate = DateTime.Now
        });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeAccess(int id, string? reason)
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        if ((reason?.Length ?? 0) > 500) return BadRequest("Reason cannot exceed 500 characters.");

        var a = await Accesses(p.PatientId).FirstOrDefaultAsync(x => x.TestRequestAccessId == id);
        if (a == null) return NotFound();

        if (a.Status == AccessStatus.Active)
        {
            a.Status = AccessStatus.Revoked;
            a.RevokedDate = DateTime.Now;
            a.RevokedBy = User.Identity?.Name ?? "Patient";
            a.RevokedReason = string.IsNullOrWhiteSpace(reason) ? "Revoked by patient" : reason.Trim();
            a.UpdatedDate = DateTime.Now;

            Log(a, "Revoked", a.TestRequestDetail!.TestType.TestName, a.RevokedReason);
            await _context.SaveChangesAsync();
            await Notify(a.Doctor, p, "revoked", new List<string> { a.TestRequestDetail.TestType.TestName });
        }

        TempData["SuccessMessage"] = "Access to this test was revoked. Other test permissions remain unchanged.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkRevokeAccess(List<int> selectedAccessIds, string? reason)
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        if (!ModelState.IsValid || (reason?.Length ?? 0) > 500)
            return BadRequest("Invalid revoke request.");

        var ids = selectedAccessIds.Distinct().ToList();
        var rows = await Accesses(p.PatientId).Where(a => ids.Contains(a.TestRequestAccessId)).ToListAsync();

        if (ids.Count == 0 || rows.Count != ids.Count)
            return BadRequest("Select only your own access records.");

        foreach (var a in rows.Where(a => a.Status == AccessStatus.Active))
        {
            a.Status = AccessStatus.Revoked;
            a.RevokedDate = DateTime.Now;
            a.RevokedReason = string.IsNullOrWhiteSpace(reason) ? "Revoked by patient" : reason.Trim();
            a.RevokedBy = User.Identity?.Name ?? "Patient";
            a.UpdatedDate = DateTime.Now;

            Log(a, "Revoked", a.TestRequestDetail!.TestType.TestName, a.RevokedReason);
        }

        await _context.SaveChangesAsync();

        foreach (var group in rows.GroupBy(a => a.DoctorId))
            await Notify(group.First().Doctor, p, "revoked",
                group.Select(a => a.TestRequestDetail!.TestType.TestName).ToList());

        TempData["SuccessMessage"] = "All selected test access has been revoked.";
        return RedirectToAction(nameof(Index));
    }

    /* ================================================================
       HISTORY
       ================================================================ */
    public async Task<IActionResult> History(int? doctorId)
    {
        var p = await PatientAsync();
        if (p == null) return Forbid();

        var logs = _context.ConsentLogs.Where(l => l.PatientId == p.PatientId);
        if (doctorId.HasValue) logs = logs.Where(l => l.DoctorId == doctorId.Value);

        var m = await logs
            .OrderByDescending(l => l.ActionDate)
            .Select(l => new ConsentLogViewModel
            {
                ConsentLogId = l.ConsentLogId,
                Action = l.Action,
                DoctorName = l.Doctor.FirstName + " " + l.Doctor.LastName,
                TestRequestDetails = l.SharedTestDetails,
                Details = l.Details,
                ActionDate = l.ActionDate,
                PerformedBy = l.PerformedBy
            })
            .ToListAsync();

        ViewBag.Doctors = await _context.Doctors
            .Where(d => d.IsActive)
            .Select(d => new { d.DoctorId, Name = d.FirstName + " " + d.LastName })
            .ToListAsync();

        return View(m);
    }

    /* ================================================================
       EMAIL NOTIFICATION
       ================================================================ */
    private async Task Notify(Doctor doctor, Patient patient, string action, List<string> tests)
    {
        try
        {
            var names = string.Join(", ", tests.Select(WebUtility.HtmlEncode));
            await _emailQueue.EnqueueAsync(
                doctor.Email,
                "HemaLab test consent " + action,
                $"<p>{WebUtility.HtmlEncode(patient.FirstName)} {WebUtility.HtmlEncode(patient.LastName)} has {action} access to selected tests: {names}.</p><p>Sign in to view currently authorised results.</p>");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Consent notification could not be queued after access was saved");
            TempData["ErrorMessage"] = "Access changes were saved, but the doctor notification could not be queued. Please contact support.";
        }
    }

    // PATIENT-SIDE GRANULAR MEDICAL HISTORY PERMISSIONS
    private async Task<MedicalHistorySelectionViewModel?> BuildMedicalHistorySelectionAsync(int patientId, int doctorId)
    {
        var request = await _context.MedicalHistoryConsents.AsNoTracking()
            .Include(c => c.Doctor)
            .FirstOrDefaultAsync(c => c.PatientId == patientId && c.DoctorId == doctorId);
        if (request == null || !request.Doctor.IsActive) return null;
        var hasSavedPermissions = await _context.MedicalHistoryRecordAccesses.AsNoTracking()
            .AnyAsync(a => a.PatientId == patientId && a.DoctorId == doctorId);
        if (request.Status != "Pending" && request.Status != "Granular" &&
            request.Status != "Granted" && !hasSavedPermissions) return null;
        var model = new MedicalHistorySelectionViewModel
        {
            DoctorId = doctorId,
            DoctorName = $"Dr. {request.Doctor.FirstName} {request.Doctor.LastName}",
            HasLegacyFullAccess = request.Status == "Granted"
        };

        // Legacy records and doctor-created records use distinct, stable row identifiers.
        // Include inactive rows because access to old history should remain separately controlled.
        var conditions = await _context.PatientConditions.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .Select(x => new { x.PatientConditionId, Name = x.Condition.ConditionName }).ToListAsync();
        model.Records.AddRange(conditions.Select(x => new MedicalHistorySelectableRecordViewModel
        { Key = $"PatientCondition:{x.PatientConditionId}", RecordType = "Condition", Name = x.Name }));

        var allergies = await _context.PatientAllergies.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .Select(x => new { x.PatientAllergyId, Name = x.Allergy.AllergyName }).ToListAsync();
        model.Records.AddRange(allergies.Select(x => new MedicalHistorySelectableRecordViewModel
        { Key = $"PatientAllergy:{x.PatientAllergyId}", RecordType = "Allergy", Name = x.Name }));

        var medications = await _context.PatientMedications.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .Select(x => new { x.PatientMedicationId, Name = x.Medication.MedicationName }).ToListAsync();
        model.Records.AddRange(medications.Select(x => new MedicalHistorySelectableRecordViewModel
        { Key = $"PatientMedication:{x.PatientMedicationId}", RecordType = "Medication", Name = x.Name }));

        var doctorEntries = await _context.DoctorClinicalEntries.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .Select(x => new { x.DoctorClinicalEntryId, x.RecordType, x.CatalogueItemId }).ToListAsync();
        var conditionNames = await _context.Conditions.AsNoTracking().ToDictionaryAsync(x => x.ConditionId, x => x.ConditionName);
        var allergyNames = await _context.Allergies.AsNoTracking().ToDictionaryAsync(x => x.AllergyId, x => x.AllergyName);
        var medicationNames = await _context.Medications.AsNoTracking().ToDictionaryAsync(x => x.MedicationId, x => x.MedicationName);
        foreach (var e in doctorEntries)
        {
            var name = e.RecordType switch
            {
                "Condition" => conditionNames.GetValueOrDefault(e.CatalogueItemId),
                "Allergy" => allergyNames.GetValueOrDefault(e.CatalogueItemId),
                "Medication" => medicationNames.GetValueOrDefault(e.CatalogueItemId),
                _ => null
            };
            if (name == null) continue;
            model.Records.Add(new MedicalHistorySelectableRecordViewModel
            {
                Key = $"DoctorClinicalEntry:{e.DoctorClinicalEntryId}",
                RecordType = e.RecordType switch { "Condition" => "Condition", "Allergy" => "Allergy", _ => "Medication" },
                Name = name + " (doctor-recorded)"
            });
        }
        model.Records = model.Records.OrderBy(x => x.RecordType).ThenBy(x => x.Name).ToList();
        var granted = await _context.MedicalHistoryRecordAccesses.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.DoctorId == doctorId && a.IsGranted)
            .Select(a => new { a.RecordType, a.RecordId }).ToListAsync();
        var active = granted.Select(x => $"{x.RecordType switch { "Conditions" => "PatientCondition", "Allergies" => "PatientAllergy", "Medications" => "PatientMedication", _ => x.RecordType }}:{x.RecordId}")
            .ToHashSet(StringComparer.Ordinal);
        model.SelectedKeys = model.Records.Where(r => active.Contains(r.Key)).Select(r => r.Key).ToList();
        foreach (var record in model.Records) record.IsGranted = active.Contains(record.Key);
        return model;
    }

    [HttpGet]
    public async Task<IActionResult> ManageMedicalHistory(int doctorId)
    {
        var patient = await PatientAsync();
        if (patient == null) return Forbid();
        var model = await BuildMedicalHistorySelectionAsync(patient.PatientId, doctorId);
        return model == null ? NotFound() : View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ManageMedicalHistory(MedicalHistorySelectionViewModel submitted)
    {
        var patient = await PatientAsync();
        if (patient == null) return Forbid();
        var model = await BuildMedicalHistorySelectionAsync(patient.PatientId, submitted.DoctorId);
        if (model == null) return NotFound();
        var selected = (submitted.SelectedKeys ?? new List<string>()).ToHashSet(StringComparer.Ordinal);
        if (submitted.SelectAllRecords) selected = model.Records.Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        if (submitted.RevokeAllRecords) selected.Clear();
        var allowed = model.Records.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        if (!selected.IsSubsetOf(allowed))
        {
            ModelState.AddModelError("SelectedKeys", "One or more selected medical records are invalid.");
            model.SelectedKeys = submitted.SelectedKeys ?? new List<string>();
            return View(model);
        }
        // Only change the selected records belonging to this patient/doctor. Never trust posted patient IDs.
        await using var transaction = await _context.Database.BeginTransactionAsync();
        var existing = await _context.MedicalHistoryRecordAccesses
            .Where(a => a.PatientId == patient.PatientId && a.DoctorId == submitted.DoctorId)
            .ToListAsync();
        var byKey = existing.ToDictionary(x => $"{x.RecordType switch { "Conditions" => "PatientCondition", "Allergies" => "PatientAllergy", "Medications" => "PatientMedication", _ => x.RecordType }}:{x.RecordId}");
        var now = DateTime.UtcNow;
        var actor = _users.GetUserId(User) ?? "Patient";
        foreach (var item in model.Records)
        {
            var parts = item.Key.Split(':');
            var type = parts[0];
            var id = long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            var grant = selected.Contains(item.Key);
            byKey.TryGetValue(item.Key, out var row);
            if (row == null && !grant) continue; // no change needed
            if (row != null && row.IsGranted == grant) continue;
            if (row == null)
            {
                row = new MedicalHistoryRecordAccess
                {
                    PatientId = patient.PatientId,
                    DoctorId = submitted.DoctorId,
                    RecordType = type,
                    RecordId = id
                };
                _context.MedicalHistoryRecordAccesses.Add(row);
            }
            row.RecordType = type; // Normalise pre-existing consent keys.
            row.IsGranted = grant;
            row.ChangedUtc = now;
            row.ChangedBy = actor;
            _context.MedicalHistoryRecordAccessEvents.Add(new MedicalHistoryRecordAccessEvent
            {
                PatientId = patient.PatientId,
                DoctorId = submitted.DoctorId,
                RecordType = type,
                RecordId = id,
                RecordName = item.Name,
                Action = grant ? "Granted" : "Revoked",
                ChangedUtc = now,
                ChangedBy = actor
            });
        }
        // Also revoke permissions for medical records which were removed after consent was granted.
        // They are no longer selectable in the current form but must not stay authorised.
        foreach (var old in existing.Where(a => a.IsGranted && !allowed.Contains($"{a.RecordType}:{a.RecordId}")))
        {
            old.IsGranted = false;
            old.ChangedUtc = now;
            old.ChangedBy = actor;
            _context.MedicalHistoryRecordAccessEvents.Add(new MedicalHistoryRecordAccessEvent
            {
                PatientId = patient.PatientId,
                DoctorId = submitted.DoctorId,
                RecordType = old.RecordType,
                RecordId = old.RecordId,
                RecordName = "Removed medical-history record",
                Action = "Revoked",
                ChangedUtc = now,
                ChangedBy = actor
            });
        }
        // CRITICAL: the unmodified DoctorController treats Status == "Granted" as blanket access.
        // Prevent that bypass: until the Doctor developer implements per-record filtering,
        // granular selections remain stored but do NOT unlock medical history.
        var request = await _context.MedicalHistoryConsents
            .FirstAsync(c => c.PatientId == patient.PatientId && c.DoctorId == submitted.DoctorId);
        request.Status = selected.Count > 0 ? "Granular" : "Revoked";
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["SuccessMessage"] = selected.Count > 0
            ? "Medical history selections saved. Doctor access awaits record-level enforcement by the Doctor subsystem."
            : "Medical history access revoked.";
        return RedirectToAction(nameof(Index));
    }
}
