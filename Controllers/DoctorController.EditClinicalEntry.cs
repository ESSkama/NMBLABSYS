using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Models;
using NMHL.Models.ViewModels;
using System.Text.Json;

namespace NMHL.Controllers;

public partial class DoctorController
{
    // Correct only the author's ORIGINAL episode. Status changes by other
    // authorised treating doctors are handled by ChangeOwnClinicalEntry.
    [HttpGet]
    public async Task<IActionResult> EditDoctorClinicalEntry(long entryId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        var entry = await _context.DoctorClinicalEntries.AsNoTracking()
            .SingleOrDefaultAsync(e => e.DoctorClinicalEntryId == entryId && e.DoctorId == doctor.DoctorId);
        if (entry == null) return NotFound();
        if (!await CanRecordCareForPatientAsync(entry.PatientId, doctor.DoctorId, null)) return NotFound();
        if (entry.RecordType == "Medication" && (!entry.IsActive ||
            (entry.EndDate.HasValue && entry.EndDate.Value.Date < DateTime.Today)))
            return Conflict("An ended medication course cannot be edited. Restart it instead.");
        return View(await BuildClinicalEntryEditModel(entry));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditDoctorClinicalEntry(DoctorClinicalEntryEditViewModel model)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        var entry = await _context.DoctorClinicalEntries
            .SingleOrDefaultAsync(e => e.DoctorClinicalEntryId == model.EntryId && e.DoctorId == doctor.DoctorId);
        if (entry == null) return NotFound();
        if (!await CanRecordCareForPatientAsync(entry.PatientId, doctor.DoctorId, null)) return NotFound();
        if (entry.RecordType == "Medication" && (!entry.IsActive ||
            (entry.EndDate.HasValue && entry.EndDate.Value.Date < DateTime.Today)))
            return Conflict("An ended medication course cannot be edited. Restart it instead.");

        // Never trust the submitted patient ID, category or catalogue item.
        model.PatientId = entry.PatientId;
        model.RecordType = entry.RecordType;
        model.ItemName = await GetClinicalEntryItemName(entry);
        if (entry.RecordType == "Condition")
        {
            if (!ValidClinicalDate(model.EffectiveDate))
                ModelState.AddModelError(nameof(model.EffectiveDate), "Enter a valid diagnosis date.");
        }
        else if (entry.RecordType == "Allergy")
        {
            if (!model.Severity.HasValue || !Enum.IsDefined(typeof(AllergySeverity), model.Severity.Value))
                ModelState.AddModelError(nameof(model.Severity), "Select a severity.");
            if (model.FirstReactionDate.HasValue && !ValidClinicalDate(model.FirstReactionDate.Value))
                ModelState.AddModelError(nameof(model.FirstReactionDate), "Enter a valid first reaction date.");
        }
        else if (entry.RecordType == "Medication")
        {
            if (string.IsNullOrWhiteSpace(model.Dosage) || string.IsNullOrWhiteSpace(model.Frequency) ||
                string.IsNullOrWhiteSpace(model.Timing))
                ModelState.AddModelError("", "Dosage, frequency and timing are required.");
            if (!model.StartDate.HasValue || model.StartDate.Value <= new DateTime(1900, 1, 1))
                ModelState.AddModelError(nameof(model.StartDate), "Enter a valid start date.");
            if (model.EndDate.HasValue && model.StartDate.HasValue && model.EndDate < model.StartDate)
                ModelState.AddModelError(nameof(model.EndDate), "End date cannot be before start date.");
        }
        else return BadRequest();
        if (!ModelState.IsValid) return View(model);

        var before = JsonSerializer.Serialize(new
        {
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
        });
        if (entry.RecordType == "Condition")
        {
            entry.EffectiveDate = model.EffectiveDate.Date;
            entry.Notes = model.Notes?.Trim();
        }
        else if (entry.RecordType == "Allergy")
        {
            entry.Severity = model.Severity;
            entry.ReactionDescription = model.ReactionDescription?.Trim();
            entry.FirstReactionDate = model.FirstReactionDate?.Date;
        }
        else
        {
            entry.Dosage = model.Dosage?.Trim();
            entry.Frequency = model.Frequency?.Trim();
            entry.Timing = model.Timing?.Trim();
            entry.StartDate = model.StartDate?.Date;
            entry.EndDate = model.EndDate?.Date;
            entry.EffectiveDate = model.StartDate!.Value.Date;
            entry.Notes = model.Notes?.Trim();
        }
        _context.DoctorClinicalEntryEvents.Add(new DoctorClinicalEntryEvent
        {
            Entry = entry,
            ActorDoctorId = doctor.DoctorId,
            Action = "Corrected",
            OccurredUtc = DateTime.UtcNow,
            BeforeJson = before,
            AfterJson = JsonSerializer.Serialize(new
            {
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
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Changes saved. Previous values remain in the clinical audit trail.";
        return RedirectToAction(nameof(PatientDetails), new { id = entry.PatientId });
    }

    private async Task<string> GetClinicalEntryItemName(DoctorClinicalEntry entry)
    {
        return entry.RecordType switch
        {
            "Condition" => await _context.Conditions.AsNoTracking()
                .Where(x => x.ConditionId == entry.CatalogueItemId)
                .Select(x => x.ConditionName).FirstOrDefaultAsync() ?? "Medical condition",
            "Allergy" => await _context.Allergies.AsNoTracking()
                .Where(x => x.AllergyId == entry.CatalogueItemId)
                .Select(x => x.AllergyName).FirstOrDefaultAsync() ?? "Allergy",
            _ => await _context.Medications.AsNoTracking()
                .Where(x => x.MedicationId == entry.CatalogueItemId)
                .Select(x => x.MedicationName).FirstOrDefaultAsync() ?? "Medication"
        };
    }

    private async Task<DoctorClinicalEntryEditViewModel> BuildClinicalEntryEditModel(DoctorClinicalEntry entry) => new()
    {
        EntryId = entry.DoctorClinicalEntryId,
        PatientId = entry.PatientId,
        ItemName = await GetClinicalEntryItemName(entry),
        RecordType = entry.RecordType,
        EffectiveDate = entry.EffectiveDate,
        Notes = entry.Notes,
        Severity = entry.Severity,
        ReactionDescription = entry.ReactionDescription,
        FirstReactionDate = entry.FirstReactionDate,
        Dosage = entry.Dosage,
        Frequency = entry.Frequency,
        Timing = entry.Timing,
        StartDate = entry.StartDate,
        EndDate = entry.EndDate
    };

    // Append attributed new observations without editing the prior doctor's data.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddDoctorClinicalEntryNote(long entryId, string note)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();
        var entry = await _context.DoctorClinicalEntries.AsNoTracking()
            .SingleOrDefaultAsync(e => e.DoctorClinicalEntryId == entryId);
        if (entry == null) return NotFound();
        if (entry.DoctorId != doctor.DoctorId &&
            !await CanViewPriorMedicalHistoryAsync(entry.PatientId, doctor.DoctorId))
            return NotFound();
        if (!await CanRecordCareForPatientAsync(entry.PatientId, doctor.DoctorId, null)) return Forbid();
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 1000)
            return BadRequest("A clinical note of up to 1,000 characters is required.");
        _context.DoctorClinicalEntryEvents.Add(new DoctorClinicalEntryEvent
        {
            DoctorClinicalEntryId = entryId,
            ActorDoctorId = doctor.DoctorId,
            Action = "ClinicalUpdate",
            OccurredUtc = DateTime.UtcNow,
            Reason = note.Trim()
        });
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Clinical note saved under your name.";
        return RedirectToAction(nameof(PatientDetails), new { id = entry.PatientId });
    }
}
