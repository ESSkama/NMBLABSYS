using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Models;
using NMHL.Models.ViewModels;
using System.Text.Json;
using System.Data;

namespace NMHL.Controllers;

public partial class DoctorController
{
    private static string DoctorName(Doctor doctor) => $"Dr. {doctor.FirstName} {doctor.LastName}";

    private static PatientClinicalHistoryEvent NewHistoryEvent(
        int patientId, string type, int itemId, string action, Doctor doctor,
        string? before, string? after, DateTime? effectiveDate, string? reason) => new()
        {
            PatientId = patientId,
            RecordType = type,
            CatalogueItemId = itemId,
            EventType = action,
            DoctorId = doctor.DoctorId,
            ActorName = DoctorName(doctor),
            OccurredUtc = DateTime.UtcNow,
            EffectiveDate = effectiveDate,
            Reason = reason,
            BeforeJson = before,
            AfterJson = after
        };

    private static string? ExtractClinicalEventDetails(PatientClinicalHistoryEvent evt)
    {
        if (evt.RecordType != "Allergy" || evt.EventType != "Reactivated" ||
            string.IsNullOrWhiteSpace(evt.AfterJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(evt.AfterJson);
            return doc.RootElement.TryGetProperty("NewReaction", out var element)
                ? element.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool OriginalAuthor(string? createdBy, Doctor doctor) =>
        !string.IsNullOrWhiteSpace(createdBy) &&
        string.Equals(createdBy.Trim(), doctor.Email.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool ValidClinicalDate(DateTime date) =>
        date.Date > new DateTime(1900, 1, 1) && date.Date <= DateTime.Today;

    // Used only for a warning while adding a new item. The POST still checks for
    // duplicates independently, and composite database keys remain the last guard.
    [HttpGet]
    public async Task<IActionResult> CheckExistingClinicalRecord(
        int patientId, string type, int catalogueItemId, string? idNumber = null)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanRecordCareForPatientAsync(patientId, doctor.DoctorId, idNumber))
            return NotFound();
        if (catalogueItemId <= 0 || type is not ("Condition" or "Allergy" or "Medication"))
            return BadRequest();
        var exists = await OwnActiveEntryExistsAsync(patientId, doctor.DoctorId, type, catalogueItemId) ||
            await OwnLegacyItemExistsAsync(patientId, doctor, type, catalogueItemId);
        return Json(new { exists, detailsUrl = Url.Action(nameof(PatientDetails), "Doctor", new { id = patientId }) });
    }

    // -------- Medical condition: original-author correction --------
    [HttpGet]
    public async Task<IActionResult> EditCondition(int patientId, int conditionId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var c = await _context.PatientConditions.AsNoTracking().Include(x => x.Condition)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.ConditionId == conditionId);
        if (c == null) return NotFound();
        if (!OriginalAuthor(c.CreatedBy, doctor)) return Forbid();
        return View(new DoctorEditConditionViewModel
        {
            PatientId = patientId,
            ConditionId = conditionId,
            ConditionName = c.Condition.ConditionName,
            DiagnosisDate = c.DiagnosisDate,
            Notes = c.Notes
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditCondition(DoctorEditConditionViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        var c = await _context.PatientConditions.Include(x => x.Condition)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.ConditionId == model.ConditionId);
        if (c == null) return NotFound();
        if (!OriginalAuthor(c.CreatedBy, doctor)) return Forbid();
        model.ConditionName = c.Condition.ConditionName;
        if (!ValidClinicalDate(model.DiagnosisDate)) ModelState.AddModelError(nameof(model.DiagnosisDate), "Choose a valid past or current date.");
        if (!ModelState.IsValid) return View(model);
        var before = JsonSerializer.Serialize(new { c.DiagnosisDate, c.Notes, c.IsActive });
        c.DiagnosisDate = model.DiagnosisDate.Date;
        c.Notes = model.Notes?.Trim();
        c.UpdatedDate = DateTime.UtcNow; c.UpdatedBy = doctor.Email;
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Condition", model.ConditionId,
            "Corrected", doctor, before, JsonSerializer.Serialize(new { c.DiagnosisDate, c.Notes, c.IsActive }),
            model.DiagnosisDate, "Correction confirmed by the original recording doctor"));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Condition corrected. Previous values remain in its clinical history.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    [HttpGet]
    public async Task<IActionResult> ReactivateCondition(int patientId, int conditionId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var c = await _context.PatientConditions.AsNoTracking().Include(x => x.Condition)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.ConditionId == conditionId);
        if (c == null) return NotFound();
        if (!await CanViewLegacyItemAsync(patientId, doctor, "Condition", conditionId)) return NotFound();
        if (c.IsActive) { TempData["WarningMessage"] = "This condition is already active."; return RedirectToAction(nameof(PatientDetails), new { id = patientId }); }
        return View(new DoctorReactivateConditionViewModel
        { PatientId = patientId, ConditionId = conditionId, ConditionName = c.Condition.ConditionName });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReactivateCondition(DoctorReactivateConditionViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        var c = await _context.PatientConditions.Include(x => x.Condition)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.ConditionId == model.ConditionId);
        if (c == null) return NotFound();
        if (!await CanViewLegacyItemAsync(model.PatientId, doctor, "Condition", model.ConditionId)) return NotFound();
        model.ConditionName = c.Condition.ConditionName;
        if (c.IsActive) { ModelState.AddModelError("", "This condition is already active."); return View(model); }
        if (!ValidClinicalDate(model.EffectiveDate)) ModelState.AddModelError(nameof(model.EffectiveDate), "Choose a valid confirmation date.");
        if (!ModelState.IsValid) return View(model);
        var before = JsonSerializer.Serialize(new { c.IsActive, c.DiagnosisDate, c.DiagnosedBy, c.Notes, c.DiscontinuedDate, c.DiscontinuedReason });
        c.IsActive = true; c.UpdatedDate = DateTime.UtcNow; c.UpdatedBy = doctor.Email;
        // IMPORTANT: original diagnosis, author, notes and earlier deactivation facts remain untouched.
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Condition", model.ConditionId,
            "Reactivated", doctor, before, JsonSerializer.Serialize(new { c.IsActive, c.DiagnosisDate, c.DiagnosedBy, c.Notes }),
            model.EffectiveDate.Date, model.Reason.Trim()));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Condition reactivated; the earlier diagnosis has been preserved.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    // -------- Allergy: original-author correction or reassessment --------
    [HttpGet]
    public async Task<IActionResult> EditAllergy(int patientId, int allergyId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var a = await _context.PatientAllergies.AsNoTracking().Include(x => x.Allergy)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.AllergyId == allergyId);
        if (a == null) return NotFound();
        if (!OriginalAuthor(a.CreatedBy, doctor)) return Forbid();
        return View(new DoctorEditAllergyViewModel
        {
            PatientId = patientId,
            AllergyId = allergyId,
            AllergyName = a.Allergy.AllergyName,
            Severity = a.Severity,
            ReactionDescription = a.ReactionDescription,
            FirstReactionDate = a.FirstReactionDate
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditAllergy(DoctorEditAllergyViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        var a = await _context.PatientAllergies.Include(x => x.Allergy)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.AllergyId == model.AllergyId);
        if (a == null) return NotFound();
        if (!OriginalAuthor(a.CreatedBy, doctor)) return Forbid();
        model.AllergyName = a.Allergy.AllergyName;
        if (!Enum.IsDefined(typeof(AllergySeverity), model.Severity)) ModelState.AddModelError(nameof(model.Severity), "Choose a valid severity.");
        if (model.FirstReactionDate.HasValue && !ValidClinicalDate(model.FirstReactionDate.Value)) ModelState.AddModelError(nameof(model.FirstReactionDate), "Choose a valid date.");
        if (!ModelState.IsValid) return View(model);
        var before = JsonSerializer.Serialize(new { a.Severity, a.ReactionDescription, a.FirstReactionDate, a.IsActive });
        a.Severity = model.Severity; a.ReactionDescription = model.ReactionDescription?.Trim();
        a.FirstReactionDate = model.FirstReactionDate?.Date;
        a.UpdatedDate = DateTime.UtcNow; a.UpdatedBy = doctor.Email;
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Allergy", model.AllergyId,
            "Corrected", doctor, before, JsonSerializer.Serialize(new { a.Severity, a.ReactionDescription, a.FirstReactionDate, a.IsActive }),
            DateTime.Today, "Correction confirmed by the original recording doctor"));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Allergy corrected; previous values remain in its clinical history.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    [HttpGet]
    public async Task<IActionResult> ReactivateAllergy(int patientId, int allergyId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var a = await _context.PatientAllergies.AsNoTracking().Include(x => x.Allergy)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.AllergyId == allergyId);
        if (a == null) return NotFound();
        if (!await CanViewLegacyItemAsync(patientId, doctor, "Allergy", allergyId)) return NotFound();
        if (a.IsActive) { TempData["WarningMessage"] = "This allergy is already active."; return RedirectToAction(nameof(PatientDetails), new { id = patientId }); }
        return View(new DoctorReactivateAllergyViewModel
        {
            PatientId = patientId,
            AllergyId = allergyId,
            AllergyName = a.Allergy.AllergyName,
            Severity = a.Severity
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReactivateAllergy(DoctorReactivateAllergyViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        var a = await _context.PatientAllergies.Include(x => x.Allergy)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.AllergyId == model.AllergyId);
        if (a == null) return NotFound();
        if (!await CanViewLegacyItemAsync(model.PatientId, doctor, "Allergy", model.AllergyId)) return NotFound();
        model.AllergyName = a.Allergy.AllergyName;
        if (a.IsActive) { ModelState.AddModelError("", "This allergy is already active."); return View(model); }
        if (!Enum.IsDefined(typeof(AllergySeverity), model.Severity)) ModelState.AddModelError(nameof(model.Severity), "Choose a valid severity.");
        if (!ValidClinicalDate(model.EffectiveDate)) ModelState.AddModelError(nameof(model.EffectiveDate), "Choose a valid date.");
        if (!ModelState.IsValid) return View(model);
        var before = JsonSerializer.Serialize(new { a.Severity, a.ReactionDescription, a.FirstReactionDate, a.DiagnosedBy, a.IsActive, a.DeactivatedDate, a.DeactivatedReason });
        a.IsActive = true; a.Severity = model.Severity;
        // Newly observed reaction remains in the event; original reaction and first-reaction date remain unchanged.
        a.UpdatedDate = DateTime.UtcNow; a.UpdatedBy = doctor.Email;
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Allergy", model.AllergyId,
            "Reactivated", doctor, before,
            JsonSerializer.Serialize(new { a.IsActive, CurrentSeverity = model.Severity, NewReaction = model.NewReactionDescription }),
            model.EffectiveDate.Date, model.Reason.Trim()));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Allergy reactivated. Previous reaction details have been preserved.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    // -------- Add clinical update: does not edit the first doctor's entry --------
    [HttpGet]
    public async Task<IActionResult> AddClinicalUpdate(int patientId, string recordType, int catalogueItemId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        if (!await CanViewLegacyItemAsync(patientId, doctor, recordType, catalogueItemId)) return NotFound();
        var title = await ClinicalRecordTitle(patientId, recordType, catalogueItemId);
        if (title == null) return NotFound();
        return View(new DoctorClinicalUpdateViewModel
        { PatientId = patientId, RecordType = recordType, CatalogueItemId = catalogueItemId, RecordName = title });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddClinicalUpdate(DoctorClinicalUpdateViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        if (!await CanViewLegacyItemAsync(model.PatientId, doctor, model.RecordType, model.CatalogueItemId)) return NotFound();
        model.RecordName = await ClinicalRecordTitle(model.PatientId, model.RecordType, model.CatalogueItemId) ?? "";
        if (model.RecordName.Length == 0) return NotFound();
        if (!ValidClinicalDate(model.EffectiveDate)) ModelState.AddModelError(nameof(model.EffectiveDate), "Choose a valid date.");
        if (!ModelState.IsValid) return View(model);
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, model.RecordType,
            model.CatalogueItemId, "ClinicalUpdate", doctor, null, null,
            model.EffectiveDate.Date, model.Note.Trim()));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Clinical update recorded under your name.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    private async Task<string?> ClinicalRecordTitle(int patientId, string type, int itemId) => type switch
    {
        "Condition" => await _context.PatientConditions.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.ConditionId == itemId)
            .Select(x => x.Condition.ConditionName).FirstOrDefaultAsync(),
        "Allergy" => await _context.PatientAllergies.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.AllergyId == itemId)
            .Select(x => x.Allergy.AllergyName).FirstOrDefaultAsync(),
        "Medication" => await _context.PatientMedications.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.MedicationId == itemId)
            .Select(x => x.Medication.MedicationName).FirstOrDefaultAsync(),
        _ => null
    };

    // -------- Medication: correct current course, or restart as NEW course --------
    [HttpGet]
    public async Task<IActionResult> EditMedication(int patientId, int medicationId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var m = await _context.PatientMedications.AsNoTracking().Include(x => x.Medication)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.MedicationId == medicationId);
        if (m == null) return NotFound();
        if (!m.IsActive || (m.EndDate.HasValue && m.EndDate.Value.Date < DateTime.Today))
        {
            TempData["WarningMessage"] = "Past medication courses cannot be edited. Use Restart Medication to create a new course.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }
        var current = await _context.PatientMedicationCourses.AsNoTracking().SingleOrDefaultAsync(c =>
            c.PatientId == patientId && c.MedicationId == medicationId && c.IsCurrent);
        if (current == null) return StatusCode(409, "Current course missing. Apply SQL migration.");
        if (current.PrescribedByDoctorId != doctor.DoctorId &&
            !(current.PrescribedByDoctorId == null && OriginalAuthor(m.CreatedBy, doctor))) return Forbid();
        return View(new DoctorEditMedicationViewModel
        {
            PatientId = patientId,
            MedicationId = medicationId,
            MedicationName = m.Medication.MedicationName,
            Dosage = m.Dosage,
            Frequency = m.Frequency,
            Timing = m.Timing ?? "",
            StartDate = m.StartDate,
            EndDate = m.EndDate,
            Notes = m.Notes
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditMedication(DoctorEditMedicationViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        var m = await _context.PatientMedications.Include(x => x.Medication)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.MedicationId == model.MedicationId);
        if (m == null) return NotFound();
        if (!m.IsActive || (m.EndDate.HasValue && m.EndDate.Value.Date < DateTime.Today))
            return Conflict("A finished medication course cannot be corrected; use Restart Medication.");
        var current = await _context.PatientMedicationCourses.SingleOrDefaultAsync(c =>
            c.PatientId == model.PatientId && c.MedicationId == model.MedicationId && c.IsCurrent);
        if (current == null) return StatusCode(409, "Current course missing. Apply SQL migration.");
        if (current.PrescribedByDoctorId != doctor.DoctorId &&
            !(current.PrescribedByDoctorId == null && OriginalAuthor(m.CreatedBy, doctor))) return Forbid();
        model.MedicationName = m.Medication.MedicationName;
        if (model.EndDate.HasValue && model.EndDate.Value.Date < model.StartDate.Date)
            ModelState.AddModelError(nameof(model.EndDate), "End date cannot be before start date.");
        if (!ModelState.IsValid) return View(model);
        var before = JsonSerializer.Serialize(new { m.Dosage, m.Frequency, m.Timing, m.StartDate, m.EndDate, m.Notes });
        m.Dosage = model.Dosage.Trim(); m.Frequency = model.Frequency.Trim(); m.Timing = model.Timing.Trim();
        m.StartDate = model.StartDate.Date; m.EndDate = model.EndDate?.Date; m.Notes = model.Notes?.Trim();
        m.UpdatedDate = DateTime.UtcNow; m.UpdatedBy = doctor.Email;
        // Correction to current course is audited; original values survive in BeforeJson.
        current.Dosage = m.Dosage; current.Frequency = m.Frequency; current.Timing = m.Timing;
        current.StartDate = m.StartDate; current.EndDate = m.EndDate; current.DoctorNote = m.Notes;
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Medication", model.MedicationId,
            "Corrected", doctor, before,
            JsonSerializer.Serialize(new { m.Dosage, m.Frequency, m.Timing, m.StartDate, m.EndDate, m.Notes }),
            DateTime.Today, "Correction confirmed by the original recording doctor"));
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Medication correction saved and audited.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }

    [HttpGet]
    public async Task<IActionResult> RestartMedication(int patientId, int medicationId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
        var m = await _context.PatientMedications.AsNoTracking().Include(x => x.Medication)
            .SingleOrDefaultAsync(x => x.PatientId == patientId && x.MedicationId == medicationId);
        if (m == null) return NotFound();
        if (!await CanViewLegacyItemAsync(patientId, doctor, "Medication", medicationId)) return NotFound();
        if (m.IsActive && (!m.EndDate.HasValue || m.EndDate.Value.Date >= DateTime.Today))
        {
            TempData["WarningMessage"] = "This medication is still active; a restart is not appropriate.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }
        return View(new DoctorRestartMedicationViewModel
        {
            PatientId = patientId,
            MedicationId = medicationId,
            MedicationName = m.Medication.MedicationName,
            Dosage = m.Dosage,
            Frequency = m.Frequency,
            Timing = m.Timing
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestartMedication(DoctorRestartMedicationViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null || !await CanManageHistoricalPatientAsync(model.PatientId, doctor.DoctorId)) return Forbid();
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var m = await _context.PatientMedications.Include(x => x.Medication)
            .SingleOrDefaultAsync(x => x.PatientId == model.PatientId && x.MedicationId == model.MedicationId);
        if (m == null) return NotFound();
        if (!await CanViewLegacyItemAsync(model.PatientId, doctor, "Medication", model.MedicationId)) return NotFound();
        model.MedicationName = m.Medication.MedicationName;
        model.Dosage = m.Dosage; model.Frequency = m.Frequency; model.Timing = m.Timing;
        if (m.IsActive && (!m.EndDate.HasValue || m.EndDate.Value.Date >= DateTime.Today))
            ModelState.AddModelError("", "This medication is currently active and cannot be restarted.");
        if (model.EndDate.HasValue && model.EndDate.Value.Date < model.StartDate.Date)
            ModelState.AddModelError(nameof(model.EndDate), "End date cannot be before start date.");
        if (model.StartDate.Date < DateTime.Today)
            ModelState.AddModelError(nameof(model.StartDate), "A restarted course must begin today or later.");
        if (!ModelState.IsValid) return View(model);
        var oldCourse = await _context.PatientMedicationCourses.SingleOrDefaultAsync(c =>
            c.PatientId == model.PatientId && c.MedicationId == model.MedicationId && c.IsCurrent);
        if (oldCourse == null) return StatusCode(409, "Current course missing. Apply SQL migration.");
        var before = JsonSerializer.Serialize(new
        {
            m.Dosage,
            m.Frequency,
            m.Timing,
            m.StartDate,
            m.EndDate,
            m.Notes,
            m.PrescribedBy,
            m.IsActive,
            m.DiscontinuedDate
        });
        oldCourse.IsCurrent = false;
        // First clear the old current flag WITHIN this serializable transaction.
        // The filtered UNIQUE index forbids two current courses, regardless
        // of the order in which EF schedules UPDATE and INSERT commands.
        await _context.SaveChangesAsync();
        // The old course (including original dates, note, clinician) remains untouched otherwise.
        var newCourse = new PatientMedicationCourse
        {
            PatientId = model.PatientId,
            MedicationId = model.MedicationId,
            Dosage = oldCourse.Dosage,
            Frequency = oldCourse.Frequency,
            Timing = oldCourse.Timing,
            StartDate = model.StartDate.Date,
            EndDate = model.EndDate?.Date,
            DoctorNote = model.DoctorNote.Trim(),
            PrescribedByDoctorId = doctor.DoctorId,
            PrescribedByName = DoctorName(doctor),
            IsCurrent = true
        };
        _context.PatientMedicationCourses.Add(newCourse);
        m.Dosage = newCourse.Dosage; m.Frequency = newCourse.Frequency; m.Timing = newCourse.Timing;
        m.StartDate = newCourse.StartDate; m.EndDate = newCourse.EndDate; m.Notes = newCourse.DoctorNote;
        m.PrescribedBy = newCourse.PrescribedByName; m.IsActive = true;
        m.DiscontinuedDate = null; m.DiscontinuedReason = null;
        m.UpdatedDate = DateTime.UtcNow; m.UpdatedBy = doctor.Email;
        _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(model.PatientId, "Medication", model.MedicationId,
            "Restarted", doctor, before,
            JsonSerializer.Serialize(new { m.Dosage, m.Frequency, m.Timing, m.StartDate, m.EndDate, m.Notes, m.PrescribedBy }),
            model.StartDate.Date, model.DoctorNote.Trim()));
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["SuccessMessage"] = "New medication course created; prior course preserved.";
        return RedirectToAction(nameof(PatientDetails), new { id = model.PatientId });
    }
}
