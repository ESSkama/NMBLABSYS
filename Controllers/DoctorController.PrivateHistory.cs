using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using NMHL.Models;
using NMHL.Models.ViewModels;
using System.Text.Json;

namespace NMHL.Controllers;

public partial class DoctorController
{
    // Separate authorisation to see previous medical history. Selective test-result
    // grants do not unlock medical history and creating one's own test never does.
    private async Task<bool> CanViewPriorMedicalHistoryAsync(int patientId, int doctorId) =>
        await _context.MedicalHistoryConsents.AsNoTracking().AnyAsync(x =>
            x.PatientId == patientId && x.DoctorId == doctorId && x.Status == "Granted");

    private async Task<bool> CanManageHistoricalPatientAsync(int patientId, int doctorId) =>
        await CanRecordCareForPatientAsync(patientId, doctorId, null);

    // First contact requires exact SA ID, not a guessable PatientId. A prior
    // verified exact-ID consent request or the doctor's own care record then
    // establishes the ongoing link without granting old-history visibility.
    private async Task<bool> CanRecordCareForPatientAsync(int patientId, int doctorId, string? idNumber)
    {
        var patient = await _context.Patients.AsNoTracking()
            .Where(p => p.PatientId == patientId)
            .Select(p => new { p.IDNumber, p.CreatedByDoctorId })
            .FirstOrDefaultAsync();
        if (patient == null) return false;
        var doctorEmail = await _context.Doctors.AsNoTracking()
            .Where(d => d.DoctorId == doctorId).Select(d => d.Email).FirstOrDefaultAsync();
        if (patient.CreatedByDoctorId == doctorId ||
            (!string.IsNullOrWhiteSpace(idNumber) &&
             string.Equals(patient.IDNumber, idNumber.Trim(), StringComparison.Ordinal))) return true;
        return await _context.TestRequests.AsNoTracking().AnyAsync(r =>
                   r.PatientId == patientId && r.DoctorId == doctorId)
            || await _context.DoctorClinicalEntries.AsNoTracking().AnyAsync(e =>
                   e.PatientId == patientId && e.DoctorId == doctorId)
            || await _context.MedicalHistoryConsents.AsNoTracking().AnyAsync(c =>
                   c.PatientId == patientId && c.DoctorId == doctorId)
            || await _context.VerifiedDoctorPatientAccesses.AsNoTracking().AnyAsync(v =>
                   v.PatientId == patientId && v.DoctorId == doctorId)
            || await _context.PatientConditions.AsNoTracking().AnyAsync(x =>
                   x.PatientId == patientId && x.CreatedBy == doctorEmail)
            || await _context.PatientAllergies.AsNoTracking().AnyAsync(x =>
                   x.PatientId == patientId && x.CreatedBy == doctorEmail)
            || await _context.PatientMedications.AsNoTracking().AnyAsync(x =>
                   x.PatientId == patientId && x.CreatedBy == doctorEmail);
    }

    // Records from earlier consultations are visible only to their author, or
    // to a clinician with an active medical-history grant. The patient creator
    // is NOT privileged to see other clinicians' private records.
    private async Task RecordVerifiedDoctorPatientAsync(int patientId, int doctorId)
    {
        if (await _context.VerifiedDoctorPatientAccesses.AnyAsync(v =>
            v.PatientId == patientId && v.DoctorId == doctorId)) return;
        _context.VerifiedDoctorPatientAccesses.Add(new VerifiedDoctorPatientAccess
        {
            PatientId = patientId,
            DoctorId = doctorId,
            VerifiedUtc = DateTime.UtcNow
        });
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql &&
            (sql.Number == 2601 || sql.Number == 2627))
        { _context.ChangeTracker.Clear(); } // Another tab recorded verification first.
    }

    private Task<bool> OwnLegacyItemExistsAsync(int patientId, Doctor doctor, string type, int itemId) =>
        type switch
        {
            "Condition" => _context.PatientConditions.AsNoTracking().AnyAsync(x =>
                x.PatientId == patientId && x.ConditionId == itemId && x.CreatedBy == doctor.Email),
            "Allergy" => _context.PatientAllergies.AsNoTracking().AnyAsync(x =>
                x.PatientId == patientId && x.AllergyId == itemId && x.CreatedBy == doctor.Email),
            _ => _context.PatientMedications.AsNoTracking().AnyAsync(x =>
                x.PatientId == patientId && x.MedicationId == itemId && x.CreatedBy == doctor.Email)
        };

    private async Task<bool> CanViewLegacyItemAsync(int patientId, Doctor doctor, string type, int itemId)
    {
        if (await CanViewPriorMedicalHistoryAsync(patientId, doctor.DoctorId)) return true;
        return await OwnLegacyItemExistsAsync(patientId, doctor, type, itemId);
    }

    // Duplicate checking must be doctor-scoped when historical consent is absent.
    private Task<bool> OwnActiveEntryExistsAsync(int patientId, int doctorId, string type, int itemId) =>
        _context.DoctorClinicalEntries.AsNoTracking().AnyAsync(e =>
            e.PatientId == patientId && e.DoctorId == doctorId &&
            e.RecordType == type && e.CatalogueItemId == itemId && e.IsActive &&
            (type != "Medication" || e.EndDate == null || e.EndDate >= DateTime.Today));

    // One clinical episode per entry; no patient-and-catalogue composite-key collision.
    private async Task<IActionResult> RecordOwnClinicalEntryAsync(DoctorClinicalEntry entry, Doctor doctor, string? verifiedIdNumber)
    {
        if (!await CanRecordCareForPatientAsync(entry.PatientId, doctor.DoctorId, verifiedIdNumber))
            return Forbid();
        // Ended courses have their own historical entries. Their SQL IsActive
        // flags are closed before inserting another current course, while
        // preserving the older snapshots and clinical event trail.
        if (entry.RecordType == "Medication")
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var completed = await _context.DoctorClinicalEntries.Where(e =>
                e.PatientId == entry.PatientId && e.DoctorId == doctor.DoctorId &&
                e.RecordType == "Medication" && e.CatalogueItemId == entry.CatalogueItemId &&
                e.IsActive && e.EndDate.HasValue && e.EndDate.Value.Date < DateTime.Today).ToListAsync();
            foreach (var old in completed)
            {
                old.IsActive = false;
                _context.DoctorClinicalEntryEvents.Add(new DoctorClinicalEntryEvent
                {
                    Entry = old,
                    ActorDoctorId = doctor.DoctorId,
                    Action = "Completed",
                    OccurredUtc = DateTime.UtcNow,
                    Reason = "Scheduled course end date has passed",
                    BeforeJson = JsonSerializer.Serialize(new { IsActive = true, old.EndDate }),
                    AfterJson = JsonSerializer.Serialize(new { IsActive = false, old.EndDate })
                });
            }
            if (completed.Count > 0) await _context.SaveChangesAsync();
            // Old courses have now been closed; the new one has its own row.
            await transaction.CommitAsync();
        }
        entry.DoctorId = doctor.DoctorId;
        entry.RecordedUtc = DateTime.UtcNow;
        entry.IsActive = !entry.EndDate.HasValue || entry.EndDate.Value.Date >= DateTime.Today;
        _context.DoctorClinicalEntries.Add(entry);
        // An audit snapshot is saved together with the new clinical episode.
        _context.DoctorClinicalEntryEvents.Add(new DoctorClinicalEntryEvent
        {
            Entry = entry,
            ActorDoctorId = doctor.DoctorId,
            Action = "Added",
            OccurredUtc = DateTime.UtcNow,
            AfterJson = JsonSerializer.Serialize(new
            {
                entry.RecordType,
                entry.CatalogueItemId,
                entry.EffectiveDate,
                entry.Notes,
                entry.Severity,
                entry.ReactionDescription,
                entry.FirstReactionDate,
                entry.Dosage,
                entry.Frequency,
                entry.Timing,
                entry.StartDate,
                entry.EndDate
            })
        });
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql &&
                (sql.Number == 2601 || sql.Number == 2627))
        {
            TempData["WarningMessage"] = "You already have an active entry for this item. Review your own consultation record.";
            return RedirectToAction(nameof(PatientDetails), new { id = entry.PatientId });
        }
        TempData["SuccessMessage"] = "Your new clinical record was saved. Previous doctors' records were not changed.";
        return RedirectToAction(nameof(PatientDetails), new { id = entry.PatientId });
    }

    private async Task<List<DoctorOwnClinicalEntryViewModel>> GetVisibleClinicalEntriesAsync(
        int patientId, int doctorId, bool canViewHistory)
    {
        var entries = await _context.DoctorClinicalEntries.AsNoTracking()
            .Where(x => x.PatientId == patientId && (canViewHistory || x.DoctorId == doctorId))
            .OrderByDescending(x => x.RecordedUtc).ToListAsync();
        if (entries.Count == 0) return new();
        var doctorIds = entries.Select(e => e.DoctorId).Distinct().ToList();
        var doctors = await _context.Doctors.AsNoTracking()
            .Where(x => doctorIds.Contains(x.DoctorId))
            .ToDictionaryAsync(x => x.DoctorId, x => "Dr. " + x.FirstName + " " + x.LastName);
        var conditionIds = entries.Where(e => e.RecordType == "Condition").Select(e => e.CatalogueItemId).Distinct().ToList();
        var allergyIds = entries.Where(e => e.RecordType == "Allergy").Select(e => e.CatalogueItemId).Distinct().ToList();
        var medicationIds = entries.Where(e => e.RecordType == "Medication").Select(e => e.CatalogueItemId).Distinct().ToList();
        var conditions = await _context.Conditions.AsNoTracking().Include(x => x.CategoryCondition)
            .Where(x => conditionIds.Contains(x.ConditionId))
            .ToDictionaryAsync(x => x.ConditionId);
        var allergies = await _context.Allergies.AsNoTracking().Include(x => x.CategoryAllergy)
            .Where(x => allergyIds.Contains(x.AllergyId))
            .ToDictionaryAsync(x => x.AllergyId);
        var medications = await _context.Medications.AsNoTracking().Include(x => x.CategoryMedication)
            .Where(x => medicationIds.Contains(x.MedicationId))
            .ToDictionaryAsync(x => x.MedicationId);
        return entries.Select(e =>
        {
            conditions.TryGetValue(e.CatalogueItemId, out var c);
            allergies.TryGetValue(e.CatalogueItemId, out var a);
            medications.TryGetValue(e.CatalogueItemId, out var m);
            return new DoctorOwnClinicalEntryViewModel
            {
                Id = e.DoctorClinicalEntryId,
                RecordType = e.RecordType,
                ItemName = e.RecordType == "Condition" ? c?.ConditionName ?? "Medical condition"
                    : e.RecordType == "Allergy" ? a?.AllergyName ?? "Allergy" : m?.MedicationName ?? "Medication",
                Category = e.RecordType == "Condition" ? c?.CategoryCondition?.CategoryName ?? ""
                    : e.RecordType == "Allergy" ? a?.CategoryAllergy?.CategoryName ?? ""
                    : m?.CategoryMedication?.CategoryName ?? "",
                CatalogueDescription = e.RecordType == "Condition" ? c?.Description
                    : e.RecordType == "Allergy" ? a?.Description : m?.Description,
                IsActive = e.IsActive,
                DoctorId = e.DoctorId,
                DoctorName = doctors.GetValueOrDefault(e.DoctorId, "Clinician"),
                IsOwnEntry = e.DoctorId == doctorId,
                EffectiveDate = e.EffectiveDate,
                Notes = e.Notes,
                Severity = e.Severity?.ToString(),
                ReactionDescription = e.ReactionDescription,
                FirstReactionDate = e.FirstReactionDate,
                Dosage = e.Dosage,
                Frequency = e.Frequency,
                Timing = e.Timing,
                StartDate = e.StartDate,
                EndDate = e.EndDate
            };
        }).ToList();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeOwnClinicalEntry(long entryId, string action, string reason)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        var entry = await _context.DoctorClinicalEntries.FirstOrDefaultAsync(e =>
            e.DoctorClinicalEntryId == entryId);
        if (entry == null) return NotFound();
        if (entry.DoctorId != doctor.DoctorId &&
            (!await CanViewPriorMedicalHistoryAsync(entry.PatientId, doctor.DoctorId) ||
             !await CanRecordCareForPatientAsync(entry.PatientId, doctor.DoctorId, null)))
            return NotFound();
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            return BadRequest("A clinical reason of no more than 1,000 characters is required.");
        var before = JsonSerializer.Serialize(new { entry.IsActive, entry.DeactivatedUtc, entry.DeactivationReason });
        if (action == "Deactivate" && entry.IsActive &&
            !(entry.RecordType == "Medication" && entry.EndDate.HasValue &&
              entry.EndDate.Value.Date < DateTime.Today))
        {
            // On medication this action is discontinuation, preserving the prior course.
            entry.IsActive = false;
            entry.DeactivatedUtc = DateTime.UtcNow;
            entry.DeactivationReason = reason.Trim();
        }
        else if (action == "Reactivate" && !entry.IsActive && entry.RecordType != "Medication")
        {
            if (await OwnActiveEntryExistsAsync(entry.PatientId, entry.DoctorId,
                    entry.RecordType, entry.CatalogueItemId)) return Conflict("An active entry already exists.");
            entry.IsActive = true;
            entry.DeactivatedUtc = null;
            entry.DeactivationReason = null;
        }
        else return BadRequest("This status change is not available.");
        _context.DoctorClinicalEntryEvents.Add(new DoctorClinicalEntryEvent
        {
            Entry = entry,
            ActorDoctorId = doctor.DoctorId,
            Action = action == "Deactivate" && entry.RecordType == "Medication" ? "Discontinued" : action,
            Reason = reason.Trim(),
            OccurredUtc = DateTime.UtcNow,
            BeforeJson = before,
            AfterJson = JsonSerializer.Serialize(new { entry.IsActive, entry.DeactivatedUtc, entry.DeactivationReason })
        });
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Clinical status updated and recorded in the audit trail.";
        return RedirectToAction(nameof(PatientDetails), new { id = entry.PatientId });
    }

    // Separate history is shown only to the entry's author or to an authorised
    // doctor with full medical-history consent.
    [HttpGet]
    public async Task<IActionResult> OwnClinicalEntryHistory(long entryId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        var entry = await _context.DoctorClinicalEntries.AsNoTracking()
            .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == entryId);
        if (entry == null) return NotFound();
        if (entry.DoctorId != doctor.DoctorId &&
            !await CanViewPriorMedicalHistoryAsync(entry.PatientId, doctor.DoctorId)) return NotFound();
        var events = await _context.DoctorClinicalEntryEvents.AsNoTracking()
            .Where(e => e.DoctorClinicalEntryId == entryId)
            .OrderByDescending(e => e.OccurredUtc)
            .Select(e => new { e.Action, e.OccurredUtc, e.Reason })
            .ToListAsync();
        return Json(events);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestProtectedRecordsConsent(int patientId, string? idNumber)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        if (!await CanRecordCareForPatientAsync(patientId, doctor.DoctorId, idNumber)) return NotFound();
        var patient = await _context.Patients.FirstOrDefaultAsync(p => p.PatientId == patientId);
        if (patient == null) return NotFound();
        var consent = await _context.MedicalHistoryConsents
            .FirstOrDefaultAsync(c => c.PatientId == patientId && c.DoctorId == doctor.DoctorId);
        if (consent?.Status == "Granted" || consent?.Status == "Pending")
        {
            TempData["WarningMessage"] = "An access request is already pending or granted.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }
        if (consent != null && consent.RequestedUtc > DateTime.UtcNow.AddHours(-24))
        {
            TempData["WarningMessage"] = "Please wait 24 hours before requesting again.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }
        if (consent == null)
        {
            consent = new MedicalHistoryConsent { PatientId = patientId, DoctorId = doctor.DoctorId };
            _context.MedicalHistoryConsents.Add(consent);
        }
        consent.Status = "Pending";
        consent.RequestedUtc = DateTime.UtcNow;
        consent.DecidedUtc = null;
        consent.RevokedUtc = null;
        // The same visit may also request selective access to past released tests.
        // This does NOT grant any test access: the patient still selects tests separately.
        var otherRequestsExist = await _context.TestRequests.AsNoTracking().AnyAsync(r =>
            r.PatientId == patientId && r.DoctorId != doctor.DoctorId &&
            r.TestRequestDetails.Any(d =>
                d.ReleasedToPatient &&
                d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                d.VerificationStatus == VerificationStatus.Verified));
        var previousResultsRequestPending = await _context.Notifications.AsNoTracking().AnyAsync(n =>
            n.PatientId == patientId && n.DoctorId == doctor.DoctorId &&
            n.NotificationType == "ConsentRequest" && n.Status == "Pending");
        if (otherRequestsExist && !previousResultsRequestPending)
        {
            _context.Notifications.Add(new Notification
            {
                PatientId = patientId,
                DoctorId = doctor.DoctorId,
                NotificationType = "ConsentRequest",
                Status = "Pending",
                DateSent = DateTime.Now,
                DoctorsNote = DoctorName(doctor) + " also requested access to selected released test results."
            });
            _context.ConsentLogs.Add(new ConsentLog
            {
                PatientId = patientId,
                DoctorId = doctor.DoctorId,
                Action = "Requested",
                ActionDate = DateTime.Now,
                PerformedBy = doctor.Email ?? "Doctor",
                Details = "Requested patient-selected previous released test results.",
                SharedTestDetails = "No tests shared; awaiting patient consent"
            });
        }
        _context.Notifications.Add(new Notification
        {
            PatientId = patientId,
            DoctorId = doctor.DoctorId,
            NotificationType = "MedicalHistoryConsentRequest",
            Status = "Pending",
            DateSent = DateTime.Now,
            DoctorsNote = DoctorName(doctor) + " requested access to your previous medical history."
        });
        _context.ConsentLogs.Add(new ConsentLog
        {
            PatientId = patientId,
            DoctorId = doctor.DoctorId,
            Action = "MedicalHistoryRequested",
            ActionDate = DateTime.Now,
            PerformedBy = doctor.Email ?? "Doctor",
            Details = "Requested access to previous medical history.",
            SharedTestDetails = "No test results shared"
        });
        await _context.SaveChangesAsync();
        try
        {
            await _emailService.SendEmailAsync(patient.Email,
                "Medical history consent request",
                "<p>" + System.Net.WebUtility.HtmlEncode(DoctorName(doctor)) +
                " requested access to your previous medical history.</p>" +
                "<p>Sign in and open <strong>Doctor Access &amp; Consent</strong> to approve or decline." +
                " Past laboratory test results can be shared separately by selecting released tests.</p>");
            TempData["SuccessMessage"] = "Consent requested. The patient was notified.";
        }
        catch
        {
            TempData["WarningMessage"] = "In-app consent request saved; email could not be delivered.";
        }
        return RedirectToAction(nameof(PatientDetails), new { id = patientId });
    }
}
