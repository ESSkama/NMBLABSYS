using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Security.Claims;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Controllers
{
    [Authorize(Roles = "Patient")]
    [TypeFilter(typeof(NMHL.Filters.PatientFirstLoginFilter))]
    public class PatientMedicalController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<PatientMedicalController> _logger;

        public PatientMedicalController(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager,
            ILogger<PatientMedicalController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
        }

        private async Task<Patient> GetCurrentPatientAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return null;
            return await _context.Patients.FirstOrDefaultAsync(p => p.IdentityUserId == user.Id);
        }

        // ============================================
        // VIEW MY MEDICAL HISTORY
        // ============================================
        public async Task<IActionResult> Index(string section = null)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // ---------- AUTO-COMPLETE EXPIRED MEDICATIONS ----------
            var expiredMeds = await _context.PatientMedications
                .Where(pm => pm.PatientId == patient.PatientId
                          && pm.IsActive
                          && pm.EndDate.HasValue
                          && pm.EndDate.Value.Date < PatientDateClock.Today)
                .ToListAsync();

            foreach (var med in expiredMeds)
            {
                med.IsActive = false;
                med.DiscontinuedDate = DateTime.Now;
                med.DiscontinuedReason = "Auto-completed (end date passed)";
                med.UpdatedDate = DateTime.Now;
                med.UpdatedBy = "System (auto-completed)";
            }
            if (expiredMeds.Any())
                await _context.SaveChangesAsync();


            // ---------- CONDITIONS ----------
            var conditions = await _context.PatientConditions
                .Where(pc => pc.PatientId == patient.PatientId)
                .Include(pc => pc.Condition)
                    .ThenInclude(c => c.CategoryCondition)
                .OrderBy(pc => pc.Condition.ConditionName)
                .Select(pc => new PatientConditionViewModel
                {
                    PatientConditionId = pc.ConditionId,
                    ConditionId = pc.ConditionId,
                    ConditionName = pc.Condition.ConditionName,
                    Category = pc.Condition.CategoryCondition.CategoryName ?? "Uncategorized",
                    Description = pc.Condition.Description,
                    DiagnosisDate = pc.DiagnosisDate,
                    IsActive = pc.IsActive,
                    DiagnosedBy = pc.DiagnosedBy
                })
                .ToListAsync();

            // ---------- ALLERGIES ----------
            var allergies = await _context.PatientAllergies
                .Where(pa => pa.PatientId == patient.PatientId)
                .Include(pa => pa.Allergy)
                    .ThenInclude(a => a.CategoryAllergy)
                .OrderBy(pa => pa.Allergy.AllergyName)
                .Select(pa => new PatientAllergyViewModel
                {
                    PatientAllergyId = pa.AllergyId,
                    AllergyId = pa.AllergyId,
                    AllergyName = pa.Allergy.AllergyName,
                    Category = pa.Allergy.CategoryAllergy.CategoryName ?? "Uncategorized",
                    Severity = pa.Severity,
                    ReactionDescription = pa.ReactionDescription,
                    FirstReactionDate = pa.FirstReactionDate,
                    IsActive = pa.IsActive,
                    DiagnosedBy = pa.DiagnosedBy
                })
                .ToListAsync();

            // ---------- MEDICATIONS ----------
            var medications = await _context.PatientMedications
                .Where(pm => pm.PatientId == patient.PatientId)
                .Include(pm => pm.Medication)
                    .ThenInclude(m => m.CategoryMedication)
                .OrderByDescending(pm => pm.IsActive)
                .Select(pm => new PatientMedicationViewModel
                {
                    PatientMedicationId = pm.MedicationId,
                    MedicationId = pm.MedicationId,
                    MedicationName = pm.Medication.MedicationName,
                    Category = pm.Medication.CategoryMedication.CategoryName ?? "Uncategorized",
                    Dosage = pm.Dosage,
                    Frequency = pm.Frequency,
                    Timing = pm.Timing,
                    StartDate = pm.StartDate,
                    EndDate = pm.EndDate,
                    IsActive = pm.IsActive,
                    WasAutoCompleted = pm.DiscontinuedReason == "Auto-completed (end date passed)",
                    PrescribedBy = pm.PrescribedBy,
                    AddedBy = pm.CreatedBy
                })
                .ToListAsync();

            var model = new PatientMedicalHistoryViewModel
            {
                Patient = patient,
                ConditionsByCategory = conditions.GroupBy(c => c.Category).ToDictionary(g => g.Key, g => g.ToList()),
                AllergiesByCategory = allergies.GroupBy(a => a.Category).ToDictionary(g => g.Key, g => g.ToList()),
                MedicationsByCategory = medications.GroupBy(m => m.Category).ToDictionary(g => g.Key, g => g.ToList()),
                Conditions = conditions,
                Allergies = allergies,
                Medications = medications,
                TotalConditions = conditions.Count,
                TotalAllergies = allergies.Count,
                TotalMedications = medications.Count,
                ActiveConditions = conditions.Count(c => c.IsActive),
                ActiveAllergies = allergies.Count(a => a.IsActive),
                ActiveMedications = medications.Count(m => m.IsCurrentlyActive)
            };

            // Patient can always see the clinician-specific encounters documented about them.
            // Kept separate from the legacy editable composite-key rows, to avoid
            // allowing a patient edit link to target the wrong doctor's entry.
            var doctorEntries = await _context.DoctorClinicalEntries.AsNoTracking()
                .Include(e => e.Doctor).Where(e => e.PatientId == patient.PatientId)
                .OrderByDescending(e => e.RecordedUtc).ToListAsync();
            // Summary cards: count distinct catalogue items across patient and doctor records.
            // Keep the two record collections separate so doctors' entries stay read-only.
            // A condition/allergy/medication entered by both sides counts only once.
            var doctorConditions = doctorEntries.Where(e => e.RecordType == "Condition").ToList();
            var doctorAllergies = doctorEntries.Where(e => e.RecordType == "Allergy").ToList();
            var doctorMedications = doctorEntries.Where(e => e.RecordType == "Medication").ToList();

            model.TotalConditions = conditions.Select(c => c.ConditionId)
                .Union(doctorConditions.Select(e => e.CatalogueItemId)).Count();
            model.TotalAllergies = allergies.Select(a => a.AllergyId)
                .Union(doctorAllergies.Select(e => e.CatalogueItemId)).Count();
            model.TotalMedications = medications.Select(m => m.MedicationId)
                .Union(doctorMedications.Select(e => e.CatalogueItemId)).Count();

            model.ActiveConditions = conditions.Where(c => c.IsActive).Select(c => c.ConditionId)
                .Union(doctorConditions.Where(e => e.IsActive).Select(e => e.CatalogueItemId)).Count();
            model.ActiveAllergies = allergies.Where(a => a.IsActive).Select(a => a.AllergyId)
                .Union(doctorAllergies.Where(e => e.IsActive).Select(e => e.CatalogueItemId)).Count();
            model.ActiveMedications = medications.Where(m => m.IsCurrentlyActive).Select(m => m.MedicationId)
                .Union(doctorMedications.Where(e => e.IsActive &&
                     (!e.EndDate.HasValue || e.EndDate.Value.Date >= PatientDateClock.Today))
                     .Select(e => e.CatalogueItemId)).Count();

            var conditionIds = doctorEntries.Where(e => e.RecordType == "Condition")
                .Select(e => e.CatalogueItemId).Distinct().ToList();
            var allergyIds = doctorEntries.Where(e => e.RecordType == "Allergy")
                .Select(e => e.CatalogueItemId).Distinct().ToList();
            var medicationIds = doctorEntries.Where(e => e.RecordType == "Medication")
                .Select(e => e.CatalogueItemId).Distinct().ToList();
            var conditionNames = await _context.Conditions.AsNoTracking()
                .Where(c => conditionIds.Contains(c.ConditionId))
                .ToDictionaryAsync(c => c.ConditionId, c => c.ConditionName);
            var allergyNames = await _context.Allergies.AsNoTracking()
                .Where(a => allergyIds.Contains(a.AllergyId))
                .ToDictionaryAsync(a => a.AllergyId, a => a.AllergyName);
            var medicationNames = await _context.Medications.AsNoTracking()
                .Where(m => medicationIds.Contains(m.MedicationId))
                .ToDictionaryAsync(m => m.MedicationId, m => m.MedicationName);
            ViewBag.DoctorClinicalEntries = doctorEntries.Select(e => new DoctorOwnClinicalEntryViewModel
            {
                Id = e.DoctorClinicalEntryId,
                RecordType = e.RecordType,
                ItemName = e.RecordType == "Condition" ? conditionNames.GetValueOrDefault(e.CatalogueItemId, "Medical condition")
                    : e.RecordType == "Allergy" ? allergyNames.GetValueOrDefault(e.CatalogueItemId, "Allergy")
                    : medicationNames.GetValueOrDefault(e.CatalogueItemId, "Medication"),
                DoctorName = "Dr. " + e.Doctor.FirstName + " " + e.Doctor.LastName,
                EffectiveDate = e.EffectiveDate,
                IsActive = e.IsActive,
                Notes = e.Notes,
                Severity = e.Severity?.ToString(),
                ReactionDescription = e.ReactionDescription,
                Dosage = e.Dosage,
                Frequency = e.Frequency,
                Timing = e.Timing,
                StartDate = e.StartDate,
                EndDate = e.EndDate
            }).ToList();

            ViewBag.ScrollToSection = section;

            return View(model);
        }

        // ============================================
        // PATIENT MANAGEMENT OF DOCTOR-RECORDED HISTORY
        // ============================================
        [HttpGet]
        public async Task<IActionResult> EditDoctorClinicalEntry(long id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries.AsNoTracking()
                .Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == id && e.PatientId == patient.PatientId);
            if (entry == null) return NotFound();
            var editModel = new NMHL.Models.ViewModels.PatientDoctorClinicalEditViewModel
            {
                Id = entry.DoctorClinicalEntryId,
                CatalogueItemId = entry.CatalogueItemId,
                RecordType = entry.RecordType,
                ItemName = await ClinicalItemNameAsync(entry.RecordType, entry.CatalogueItemId),
                DoctorName = "Dr. " + entry.Doctor.FirstName + " " + entry.Doctor.LastName,
                RecordedUtc = entry.RecordedUtc,
                EffectiveDate = entry.EffectiveDate,
                IsActive = entry.IsActive,
                Notes = entry.Notes,
                Severity = entry.Severity?.ToString(),
                ReactionDescription = entry.ReactionDescription,
                Dosage = entry.Dosage,
                Frequency = entry.Frequency,
                Timing = entry.Timing,
                StartDate = entry.StartDate,
                EndDate = entry.EndDate
            };
            await PopulateClinicalOptionsAsync(editModel, entry.RecordType);
            return View(editModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditDoctorClinicalEntry(NMHL.Models.ViewModels.PatientDoctorClinicalEditViewModel model)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries.Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == model.Id && e.PatientId == patient.PatientId);
            if (entry == null) return NotFound();

            model.RecordType = entry.RecordType;
            ModelState.Remove(nameof(model.RecordType));
            ModelState.Remove(nameof(model.ItemName));
            ModelState.Remove(nameof(model.DoctorName));
            ModelState.Remove(nameof(model.AvailableItems));
            ModelState.Remove(nameof(model.AvailableCategories));

            await PopulateClinicalOptionsAsync(model, entry.RecordType);
            if (!model.AvailableItems.Any(x => x.Id == model.CatalogueItemId && x.CategoryId == model.CategoryId))
                ModelState.AddModelError(nameof(model.CatalogueItemId), "Select an active entry from the selected category.");
            if (model.EffectiveDate == default || model.EffectiveDate.Date > PatientDateClock.Today)
                ModelState.AddModelError(nameof(model.EffectiveDate), "Choose a date on or before today.");
            if (entry.RecordType == "Medication" && model.StartDate.HasValue && model.EndDate.HasValue && model.EndDate.Value.Date < model.StartDate.Value.Date)
                ModelState.AddModelError(nameof(model.EndDate), "End date cannot be earlier than start date.");
            if (entry.RecordType == "Allergy" && !string.IsNullOrWhiteSpace(model.Severity)
                && !Enum.TryParse<AllergySeverity>(model.Severity, true, out _))
                ModelState.AddModelError(nameof(model.Severity), "Select a valid severity.");

            if (!ModelState.IsValid)
            {
                model.ItemName = await ClinicalItemNameAsync(entry.RecordType, entry.CatalogueItemId);
                model.DoctorName = "Dr. " + entry.Doctor.FirstName + " " + entry.Doctor.LastName;
                model.RecordedUtc = entry.RecordedUtc;
                return View(model);
            }

            // The before/after snapshots include CatalogueItemId and therefore
            // retain the doctor's original selection and every subsequent change.
            var beforeJson = DoctorClinicalSnapshot(entry);
            entry.CatalogueItemId = model.CatalogueItemId;
            entry.EffectiveDate = model.EffectiveDate;
            entry.Notes = model.Notes?.Trim();
            if (entry.RecordType == "Allergy")
            {
                entry.ReactionDescription = model.ReactionDescription?.Trim();
                entry.Severity = string.IsNullOrWhiteSpace(model.Severity)
                    ? null : Enum.Parse<AllergySeverity>(model.Severity, true);
            }
            else if (entry.RecordType == "Medication")
            {
                entry.Dosage = model.Dosage?.Trim();
                entry.Frequency = model.Frequency?.Trim();
                entry.Timing = model.Timing?.Trim();
                entry.StartDate = model.StartDate;
                entry.EndDate = model.EndDate;
            }
            var afterJson = DoctorClinicalSnapshot(entry);
            if (beforeJson != afterJson)
                AddClinicalAudit(entry, patient.PatientId, "PatientEdited", beforeJson, afterJson);
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Medical history updated. The previous version was saved in history.";
            return RedirectToAction(nameof(Index), new { section = "doctorClinicalHistory" });
        }

        // Uses the same active category/catalogue data as the Add forms.
        private async Task PopulateClinicalOptionsAsync(NMHL.Models.ViewModels.PatientDoctorClinicalEditViewModel model, string recordType)
        {
            if (recordType == "Condition")
            {
                model.AvailableCategories = await _context.CategoryConditions.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName)
                    .Select(c => new NMHL.Models.ViewModels.ClinicalCategoryOption { Id = c.CategoryConditionId, Name = c.CategoryName }).ToListAsync();
                model.AvailableItems = await _context.Conditions.AsNoTracking()
                    .Where(c => c.IsActive && c.CategoryCondition.IsActive).OrderBy(c => c.ConditionName)
                    .Select(c => new NMHL.Models.ViewModels.ClinicalCatalogueOption { Id = c.ConditionId, CategoryId = c.CategoryConditionId, Name = c.ConditionName, Description = c.Description ?? "" }).ToListAsync();
            }
            else if (recordType == "Allergy")
            {
                model.AvailableCategories = await _context.CategoryAllergies.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName)
                    .Select(c => new NMHL.Models.ViewModels.ClinicalCategoryOption { Id = c.CategoryAllergyId, Name = c.CategoryName }).ToListAsync();
                model.AvailableItems = await _context.Allergies.AsNoTracking()
                    .Where(a => a.IsActive && a.CategoryAllergy.IsActive).OrderBy(a => a.AllergyName)
                    .Select(a => new NMHL.Models.ViewModels.ClinicalCatalogueOption { Id = a.AllergyId, CategoryId = a.CategoryAllergyId, Name = a.AllergyName }).ToListAsync();
            }
            else if (recordType == "Medication")
            {
                model.AvailableCategories = await _context.CategoryMedications.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName)
                    .Select(c => new NMHL.Models.ViewModels.ClinicalCategoryOption { Id = c.CategoryMedicationId, Name = c.CategoryName }).ToListAsync();
                model.AvailableItems = await _context.Medications.AsNoTracking()
                    .Where(m => m.IsActive && m.CategoryMedication.IsActive).OrderBy(m => m.MedicationName)
                    .Select(m => new NMHL.Models.ViewModels.ClinicalCatalogueOption { Id = m.MedicationId, CategoryId = m.CategoryMedicationId, Name = m.MedicationName }).ToListAsync();
            }
            if (model.CategoryId == 0)
                model.CategoryId = model.AvailableItems.FirstOrDefault(x => x.Id == model.CatalogueItemId)?.CategoryId ?? 0;
        }

        // Patient-owned clinical entry lookup helper for display only.
        private async Task<string> ClinicalItemNameAsync(string type, int catalogueId)
        {
            if (type == "Condition") return await _context.Conditions
                .Where(x => x.ConditionId == catalogueId).Select(x => x.ConditionName)
                .FirstOrDefaultAsync() ?? "Medical condition";
            if (type == "Allergy") return await _context.Allergies
                .Where(x => x.AllergyId == catalogueId).Select(x => x.AllergyName)
                .FirstOrDefaultAsync() ?? "Allergy";
            if (type == "Medication") return await _context.Medications
                .Where(x => x.MedicationId == catalogueId).Select(x => x.MedicationName)
                .FirstOrDefaultAsync() ?? "Medication";
            return "Medical record";
        }

        [HttpGet]
        public async Task<IActionResult> DeactivateDoctorClinicalEntry(long id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries.AsNoTracking()
                .Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == id && e.PatientId == patient.PatientId);
            if (entry == null) return NotFound();
            if (!entry.IsActive)
                return RedirectToAction(nameof(Index), new { section = "doctorClinicalHistory" });
            return View("DeactivateDoctorClinicalEntry", new PatientClinicalDeleteViewModel
            {
                Id = entry.DoctorClinicalEntryId,
                RecordType = entry.RecordType,
                ItemName = await ClinicalItemNameAsync(entry.RecordType, entry.CatalogueItemId),
                DoctorName = "Dr. " + entry.Doctor.FirstName + " " + entry.Doctor.LastName,
                RecordedUtc = entry.RecordedUtc,
                IsActive = entry.IsActive
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ActionName("DeactivateDoctorClinicalEntry")]
        public async Task<IActionResult> ConfirmDeactivateDoctorClinicalEntry(PatientClinicalDeleteViewModel model)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries
                .Include(e => e.Doctor)
                .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == model.Id && e.PatientId == patient.PatientId);
            if (entry == null) return NotFound();
            // This form posts only Id and Confirmed. Display fields are loaded from
            // the database and must not make the confirmation fail validation.
            ModelState.Clear();
            if (!model.Confirmed)
            {
                ModelState.AddModelError(nameof(model.Confirmed),
                    "Please confirm the deactivation.");
                model.RecordType = entry.RecordType;
                model.ItemName = await ClinicalItemNameAsync(entry.RecordType, entry.CatalogueItemId);
                model.DoctorName = "Dr. " + entry.Doctor.FirstName + " " + entry.Doctor.LastName;
                model.RecordedUtc = entry.RecordedUtc;
                model.IsActive = entry.IsActive;
                return View("DeactivateDoctorClinicalEntry", model);
            }
            if (entry.IsActive)
            {
                var beforeJson = DoctorClinicalSnapshot(entry);
                entry.IsActive = false;
                AddClinicalAudit(entry, patient.PatientId, "PatientDeactivated", beforeJson, DoctorClinicalSnapshot(entry));
                await _context.SaveChangesAsync();
            }
            TempData["SuccessMessage"] = "Entry removed from active medical history. You can reactivate it later.";
            return RedirectToAction(nameof(Index), new { section = "doctorClinicalHistory" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReactivateDoctorClinicalEntry(long id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries
                .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == id && e.PatientId == patient.PatientId);
            if (entry == null) return NotFound();
            if (!entry.IsActive)
            {
                var beforeJson = DoctorClinicalSnapshot(entry);
                entry.IsActive = true;
                AddClinicalAudit(entry, patient.PatientId, "PatientReactivated", beforeJson, DoctorClinicalSnapshot(entry));
                await _context.SaveChangesAsync();
            }
            TempData["SuccessMessage"] = "Medical history entry reactivated.";
            return RedirectToAction(nameof(Index), new { section = "doctorClinicalHistory" });
        }

        // Full state snapshots preserve the doctor's values as they existed before
        // the first patient change. Later updates retain both previous and new values.
        private static string DoctorClinicalSnapshot(DoctorClinicalEntry e) => JsonSerializer.Serialize(new
        {
            e.RecordType,
            e.CatalogueItemId,
            e.DoctorId,
            e.RecordedUtc,
            e.EffectiveDate,
            e.IsActive,
            e.Notes,
            e.Severity,
            e.ReactionDescription,
            e.Dosage,
            e.Frequency,
            e.Timing,
            e.StartDate,
            e.EndDate
        });

        private void AddClinicalAudit(DoctorClinicalEntry entry, int patientId,
            string action, string beforeJson, string afterJson)
        {
            _context.PatientClinicalEntryAudits.Add(new PatientClinicalEntryAudit
            {
                DoctorClinicalEntryId = entry.DoctorClinicalEntryId,
                PatientId = patientId,
                Action = action,
                ChangedAtUtc = DateTime.UtcNow,
                ChangedByIdentityUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                BeforeJson = beforeJson,
                AfterJson = afterJson
            });
        }

        [HttpGet]
        public async Task<IActionResult> DoctorClinicalEntryHistory(long id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return Challenge();
            var entry = await _context.DoctorClinicalEntries.AsNoTracking()
                .Include(x => x.Doctor)
                .FirstOrDefaultAsync(x => x.DoctorClinicalEntryId == id && x.PatientId == patient.PatientId);
            if (entry == null) return NotFound();
            var changes = await _context.PatientClinicalEntryAudits.AsNoTracking()
                .Where(x => x.DoctorClinicalEntryId == id && x.PatientId == patient.PatientId)
                .OrderBy(x => x.ChangedAtUtc).ThenBy(x => x.PatientClinicalEntryAuditId)
                .ToListAsync();
            // Include inactive catalogue entries because the previous selection
            // might have been deactivated since it was originally recorded.
            Dictionary<int, string> catalogueNames;
            if (entry.RecordType == "Condition")
                catalogueNames = await _context.Conditions.AsNoTracking()
                    .ToDictionaryAsync(x => x.ConditionId, x => x.ConditionName);
            else if (entry.RecordType == "Allergy")
                catalogueNames = await _context.Allergies.AsNoTracking()
                    .ToDictionaryAsync(x => x.AllergyId, x => x.AllergyName);
            else if (entry.RecordType == "Medication")
                catalogueNames = await _context.Medications.AsNoTracking()
                    .ToDictionaryAsync(x => x.MedicationId, x => x.MedicationName);
            else
                catalogueNames = new Dictionary<int, string>();

            return View(new PatientClinicalAuditHistoryViewModel
            {
                CatalogueNames = catalogueNames,
                EntryId = entry.DoctorClinicalEntryId,
                RecordType = entry.RecordType,
                ItemName = await ClinicalItemNameAsync(entry.RecordType, entry.CatalogueItemId),
                DoctorName = "Dr. " + entry.Doctor.FirstName + " " + entry.Doctor.LastName,
                RecordedUtc = entry.RecordedUtc,
                CurrentJson = DoctorClinicalSnapshot(entry),
                Changes = changes
            });
        }

        // ============================================
        // ADD CONDITION
        // ============================================
        private async Task PopulateConditionCategoriesAsync(int selectedId)
        {
            var categories = await _context.CategoryConditions.AsNoTracking()
                .Where(x => x.IsActive).OrderBy(x => x.CategoryName).ToListAsync();
            ViewBag.EntryCategories = new SelectList(categories, "CategoryConditionId", "CategoryName", selectedId);
        }

        private async Task PopulateAllergyCategoriesAsync(int selectedId)
        {
            var categories = await _context.CategoryAllergies.AsNoTracking()
                .Where(x => x.IsActive).OrderBy(x => x.CategoryName).ToListAsync();
            ViewBag.EntryCategories = new SelectList(categories, "CategoryAllergyId", "CategoryName", selectedId);
        }

        private async Task PopulateMedicationCategoriesAsync(int selectedId)
        {
            var categories = await _context.CategoryMedications.AsNoTracking()
                .Where(x => x.IsActive).OrderBy(x => x.CategoryName).ToListAsync();
            ViewBag.EntryCategories = new SelectList(categories, "CategoryMedicationId", "CategoryName", selectedId);
        }

        [HttpGet]
        public async Task<IActionResult> AddCondition()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var model = new AddPatientConditionViewModel
            {
                PatientId = patient.PatientId,
                DiagnosisDate = DateTime.Now,
                AvailableConditions = await _context.Conditions
                    .Where(c => c.IsActive && c.CategoryCondition.IsActive)
                    .OrderBy(c => c.ConditionName)
                    .ToListAsync()
            };
            await PopulateConditionCategoriesAsync(model.CategoryConditionId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddCondition(AddPatientConditionViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;
            if (model.DiagnosisDate == default || model.DiagnosisDate.Date > PatientDateClock.Today)
                ModelState.AddModelError("DiagnosisDate", "Choose a diagnosis date on or before today.");

            if (!await _context.Conditions.AnyAsync(x => x.ConditionId == model.ConditionId && x.IsActive && x.CategoryCondition.IsActive && x.CategoryConditionId == model.CategoryConditionId))
                ModelState.AddModelError("ConditionId", "Please select an active condition belonging to your selected category.");

            if (!await _context.CategoryConditions.AnyAsync(x => x.CategoryConditionId == model.CategoryConditionId && x.IsActive))
                ModelState.AddModelError("CategoryConditionId", "Please select an active category.");

            ModelState.Remove("AvailableConditions");
            ModelState.Remove("Description");   // display-only, sourced server-side

            if (!ModelState.IsValid)
            {
                model.AvailableConditions = await _context.Conditions
                    .Where(c => c.IsActive && c.CategoryCondition.IsActive)
                    .OrderBy(c => c.ConditionName)
                    .ToListAsync();
                await PopulateConditionCategoriesAsync(model.CategoryConditionId);
                return View(model);
            }

            try
            {
                // Guard: same condition can't be added twice while active
                var existing = await _context.PatientConditions
                    .FirstOrDefaultAsync(pc => pc.PatientId == model.PatientId &&
                                               pc.ConditionId == model.ConditionId);

                if (existing != null && existing.IsActive)
                {
                    ModelState.AddModelError("ConditionId", "You already have this condition.");
                    model.AvailableConditions = await _context.Conditions
                        .Where(c => c.IsActive && c.CategoryCondition.IsActive)
                        .OrderBy(c => c.ConditionName)
                        .ToListAsync();
                    await PopulateConditionCategoriesAsync(model.CategoryConditionId);
                    return View(model);
                }

                // Verify the condition exists before saving
                var conditionExists = await _context.Conditions
                    .AnyAsync(c => c.ConditionId == model.ConditionId && c.IsActive);

                if (!conditionExists)
                {
                    ModelState.AddModelError("ConditionId", "Selected condition is invalid.");
                    model.AvailableConditions = await _context.Conditions
                        .Where(c => c.IsActive && c.CategoryCondition.IsActive)
                        .OrderBy(c => c.ConditionName)
                        .ToListAsync();
                    await PopulateConditionCategoriesAsync(model.CategoryConditionId);
                    return View(model);
                }

                var patientCondition = new PatientCondition
                {
                    PatientId = model.PatientId,
                    ConditionId = model.ConditionId,
                    DiagnosisDate = model.DiagnosisDate,
                    DiagnosedBy = string.IsNullOrWhiteSpace(model.DiagnosedBy) ? null : model.DiagnosedBy.Trim(),
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity?.Name
                };

                if (existing == null)
                    _context.PatientConditions.Add(patientCondition);
                else
                {
                    existing.DiagnosisDate = patientCondition.DiagnosisDate;
                    existing.DiagnosedBy = patientCondition.DiagnosedBy;
                    existing.IsActive = true;
                    existing.DiscontinuedDate = null;
                    existing.DiscontinuedReason = null;
                    existing.UpdatedDate = DateTime.Now;
                    existing.UpdatedBy = User.Identity?.Name;
                }
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Condition added successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding condition");
                ModelState.AddModelError("", "The condition could not be saved. Please try again.");
                model.AvailableConditions = await _context.Conditions
                    .Where(c => c.IsActive && c.CategoryCondition.IsActive)
                    .OrderBy(c => c.ConditionName)
                    .ToListAsync();
                await PopulateConditionCategoriesAsync(model.CategoryConditionId);
                return View(model);
            }
        }

        // ============================================
        // EDIT CONDITION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> EditCondition(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientCondition = await _context.PatientConditions
                .Include(pc => pc.Condition)
                .FirstOrDefaultAsync(pc => pc.ConditionId == id && pc.PatientId == patient.PatientId);

            if (patientCondition == null) return NotFound();

            var model = new EditPatientConditionViewModel
            {
                PatientConditionId = patientCondition.PatientConditionId,
                ConditionId = patientCondition.ConditionId,
                PatientId = patientCondition.PatientId,
                ConditionName = patientCondition.Condition.ConditionName,
                Description = patientCondition.Condition.Description,
                DiagnosisDate = patientCondition.DiagnosisDate,
                DiagnosedBy = patientCondition.DiagnosedBy,
                IsActive = patientCondition.IsActive
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCondition(EditPatientConditionViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;

            // Only IsActive is editable on this form
            ModelState.Remove("ConditionName");
            ModelState.Remove("Description");
            ModelState.Remove("DiagnosisDate");
            ModelState.Remove("DiagnosedBy");

            if (ModelState.IsValid)
            {
                var patientCondition = await _context.PatientConditions
                    .FindAsync(currentPatient.PatientId, model.ConditionId);

                if (patientCondition == null) return NotFound();

                // Guard: only the owner can edit
                var patient = await GetCurrentPatientAsync();
                if (patient == null || patientCondition.PatientId != patient.PatientId)
                    return Forbid();

                // ---- Soft delete / reactivate logic ----
                if (!model.IsActive)
                {
                    patientCondition.IsActive = false;
                    patientCondition.DiscontinuedDate = DateTime.Now;
                    patientCondition.DiscontinuedReason = "Discontinued by patient";
                }
                else
                {
                    patientCondition.IsActive = true;
                    patientCondition.DiscontinuedDate = null;
                    patientCondition.DiscontinuedReason = null;
                }

                patientCondition.UpdatedDate = DateTime.Now;
                patientCondition.UpdatedBy = User.Identity?.Name;

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = patientCondition.IsActive
                    ? "Condition reactivated successfully!"
                    : "Condition marked as discontinued.";

                return RedirectToAction(nameof(Index));
            }

            // Something went wrong — reload the read-only fields
            var fallback = await _context.PatientConditions
                .Include(pc => pc.Condition)
                .FirstOrDefaultAsync(pc => pc.ConditionId == model.ConditionId && pc.PatientId == currentPatient.PatientId);

            if (fallback != null)
            {
                model.ConditionName = fallback.Condition.ConditionName;
                model.Description = fallback.Condition.Description;
                model.DiagnosisDate = fallback.DiagnosisDate;
                model.DiagnosedBy = fallback.DiagnosedBy;
            }

            return View(model);
        }

        // ============================================
        // DELETE CONDITION (Soft Delete) — CONFIRMATION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> DeleteConditionConfirm(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var pc = await _context.PatientConditions
                .Include(x => x.Condition)
                    .ThenInclude(c => c.CategoryCondition)
                .FirstOrDefaultAsync(x => x.ConditionId == id
                                       && x.PatientId == patient.PatientId);

            if (pc == null) return NotFound();

            var model = new SoftDeleteViewModel
            {
                Id = pc.ConditionId,
                PatientId = pc.PatientId,
                EntityType = "Condition",
                ItemName = pc.Condition.ConditionName,
                ItemDetail = pc.Condition.Description,
                Category = pc.Condition.CategoryCondition?.CategoryName,
                CreatedDate = pc.CreatedDate
            };

            return View("SoftDelete", model);
        }

        // ============================================
        // DELETE CONDITION (Soft Delete) — POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCondition(int id, string? reason, bool confirmed = false)
        {
            if (!confirmed)
                ModelState.AddModelError("Confirmed", "Please confirm you want to remove this item.");
            if ((reason?.Length ?? 0) > 200)
                ModelState.AddModelError("Reason", "Reason must be 200 characters or fewer.");
            if (!ModelState.IsValid)
                return await DeleteConditionConfirm(id);

            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientCondition = await _context.PatientConditions
                .FirstOrDefaultAsync(pc => pc.ConditionId == id
                                        && pc.PatientId == patient.PatientId);

            if (patientCondition != null)
            {
                patientCondition.IsActive = false;
                patientCondition.DiscontinuedDate = DateTime.Now;
                patientCondition.DiscontinuedReason = string.IsNullOrWhiteSpace(reason)
                    ? "Removed by patient"
                    : reason.Trim();
                patientCondition.UpdatedDate = DateTime.Now;
                patientCondition.UpdatedBy = User.Identity?.Name;

                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Condition removed from your active list.";
            }

            return RedirectToAction(nameof(Index));
        }

        // ============================================
        // ADD ALLERGY
        // ============================================
        [HttpGet]
        public async Task<IActionResult> AddAllergy()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var model = new AddPatientAllergyViewModel
            {
                PatientId = patient.PatientId,
                AvailableAllergies = await _context.Allergies
                    .Where(a => a.IsActive && a.CategoryAllergy.IsActive)
                    .Include(a => a.CategoryAllergy)
                    .OrderBy(a => a.AllergyName)
                    .ToListAsync()
            };
            await PopulateAllergyCategoriesAsync(model.CategoryAllergyId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddAllergy(AddPatientAllergyViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;
            if (model.FirstReactionDate.HasValue && model.FirstReactionDate.Value.Date > PatientDateClock.Today)
                ModelState.AddModelError("FirstReactionDate", "The first reaction date cannot be in the future.");

            if (!await _context.Allergies.AnyAsync(x => x.AllergyId == model.AllergyId && x.IsActive && x.CategoryAllergy.IsActive && x.CategoryAllergyId == model.CategoryAllergyId))
                ModelState.AddModelError("AllergyId", "Please select an active allergy belonging to your selected category.");

            if (!await _context.CategoryAllergies.AnyAsync(x => x.CategoryAllergyId == model.CategoryAllergyId && x.IsActive))
                ModelState.AddModelError("CategoryAllergyId", "Please select an active category.");

            ModelState.Remove("AvailableAllergies");

            if (ModelState.IsValid)
            {
                var existing = await _context.PatientAllergies
                    .FirstOrDefaultAsync(pa => pa.PatientId == model.PatientId &&
                                               pa.AllergyId == model.AllergyId);

                if (existing != null && existing.IsActive)
                {
                    ModelState.AddModelError("AllergyId", "You already have this allergy.");
                    model.AvailableAllergies = await _context.Allergies
                        .Where(a => a.IsActive && a.CategoryAllergy.IsActive)
                        .Include(a => a.CategoryAllergy)
                        .OrderBy(a => a.AllergyName)
                        .ToListAsync();
                    await PopulateAllergyCategoriesAsync(model.CategoryAllergyId);
                    return View(model);
                }

                var patientAllergy = new PatientAllergy
                {
                    PatientId = model.PatientId,
                    AllergyId = model.AllergyId,
                    Severity = model.Severity,
                    ReactionDescription = model.ReactionDescription,
                    FirstReactionDate = model.FirstReactionDate,
                    DiagnosedBy = string.IsNullOrWhiteSpace(model.DiagnosedBy) ? null : model.DiagnosedBy.Trim(),
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity?.Name
                };

                if (existing == null)
                    _context.PatientAllergies.Add(patientAllergy);
                else
                {
                    existing.Severity = patientAllergy.Severity;
                    existing.ReactionDescription = patientAllergy.ReactionDescription;
                    existing.FirstReactionDate = patientAllergy.FirstReactionDate;
                    existing.DiagnosedBy = patientAllergy.DiagnosedBy;
                    existing.IsActive = true;
                    existing.DeactivatedDate = null;
                    existing.DeactivatedReason = null;
                    existing.UpdatedDate = DateTime.Now;
                    existing.UpdatedBy = User.Identity?.Name;
                }
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Allergy added successfully!";
                return RedirectToAction(nameof(Index));
            }

            model.AvailableAllergies = await _context.Allergies
                .Where(a => a.IsActive && a.CategoryAllergy.IsActive)
                .Include(a => a.CategoryAllergy)
                .OrderBy(a => a.AllergyName)
                .ToListAsync();
            await PopulateAllergyCategoriesAsync(model.CategoryAllergyId);
            return View(model);
        }

        // ============================================
        // EDIT ALLERGY
        // ============================================
        [HttpGet]
        public async Task<IActionResult> EditAllergy(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientAllergy = await _context.PatientAllergies
                .FirstOrDefaultAsync(pa => pa.AllergyId == id && pa.PatientId == patient.PatientId);

            if (patientAllergy == null) return NotFound();

            var model = new EditPatientAllergyViewModel
            {
                PatientAllergyId = patientAllergy.PatientAllergyId,
                AllergyId = patientAllergy.AllergyId,
                PatientId = patientAllergy.PatientId,
                Severity = patientAllergy.Severity,
                ReactionDescription = patientAllergy.ReactionDescription,
                FirstReactionDate = patientAllergy.FirstReactionDate,
                DiagnosedBy = patientAllergy.DiagnosedBy,
                IsActive = patientAllergy.IsActive
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAllergy(EditPatientAllergyViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;
            if (model.FirstReactionDate.HasValue && model.FirstReactionDate.Value.Date > PatientDateClock.Today)
                ModelState.AddModelError("FirstReactionDate", "The first reaction date cannot be in the future.");


            if (ModelState.IsValid)
            {
                var patientAllergy = await _context.PatientAllergies
                    .FindAsync(currentPatient.PatientId, model.AllergyId);

                if (patientAllergy == null) return NotFound();

                var patient = await GetCurrentPatientAsync();
                if (patient == null || patientAllergy.PatientId != patient.PatientId)
                    return Forbid();

                patientAllergy.Severity = model.Severity;
                patientAllergy.ReactionDescription = model.ReactionDescription;
                patientAllergy.FirstReactionDate = model.FirstReactionDate;
                patientAllergy.DiagnosedBy = string.IsNullOrWhiteSpace(model.DiagnosedBy) ? null : model.DiagnosedBy.Trim();
                patientAllergy.IsActive = model.IsActive;
                patientAllergy.UpdatedDate = DateTime.Now;
                patientAllergy.UpdatedBy = User.Identity?.Name;

                if (!model.IsActive)
                {
                    patientAllergy.DeactivatedDate = DateTime.Now;
                    patientAllergy.DeactivatedReason = "Deactivated by patient";
                }
                else
                {
                    patientAllergy.DeactivatedDate = null;
                    patientAllergy.DeactivatedReason = null;
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Allergy updated successfully!";
                return RedirectToAction(nameof(Index));
            }

            return View(model);
        }

        // ============================================
        // DELETE ALLERGY (Soft Delete) — CONFIRMATION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> DeleteAllergyConfirm(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var pa = await _context.PatientAllergies
                .Include(x => x.Allergy)
                    .ThenInclude(a => a.CategoryAllergy)
                .FirstOrDefaultAsync(x => x.AllergyId == id
                                       && x.PatientId == patient.PatientId);

            if (pa == null) return NotFound();

            var model = new SoftDeleteViewModel
            {
                Id = pa.AllergyId,
                PatientId = pa.PatientId,
                EntityType = "Allergy",
                ItemName = pa.Allergy.AllergyName,
                ItemDetail = pa.Severity.ToString(),
                Category = pa.Allergy.CategoryAllergy?.CategoryName,
                CreatedDate = pa.CreatedDate
            };

            return View("SoftDelete", model);
        }

        // ============================================
        // DELETE ALLERGY (Soft Delete) — POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAllergy(int id, string? reason, bool confirmed = false)
        {
            if (!confirmed)
                ModelState.AddModelError("Confirmed", "Please confirm you want to remove this item.");
            if ((reason?.Length ?? 0) > 200)
                ModelState.AddModelError("Reason", "Reason must be 200 characters or fewer.");
            if (!ModelState.IsValid)
                return await DeleteAllergyConfirm(id);

            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientAllergy = await _context.PatientAllergies
                .FirstOrDefaultAsync(pa => pa.AllergyId == id
                                        && pa.PatientId == patient.PatientId);

            if (patientAllergy != null)
            {
                patientAllergy.IsActive = false;
                patientAllergy.DeactivatedDate = DateTime.Now;
                patientAllergy.DeactivatedReason = string.IsNullOrWhiteSpace(reason)
                    ? "Removed by patient"
                    : reason.Trim();
                patientAllergy.UpdatedDate = DateTime.Now;
                patientAllergy.UpdatedBy = User.Identity?.Name;

                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Allergy removed from your active list.";
            }

            return RedirectToAction(nameof(Index));
        }

        // ============================================
        // ADD MEDICATION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> AddMedication()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var model = new AddPatientMedicationViewModel
            {
                PatientId = patient.PatientId,
                StartDate = PatientDateClock.Today,
                AvailableMedications = await _context.Medications
                    .Where(m => m.IsActive && m.CategoryMedication.IsActive)
                    .OrderBy(m => m.MedicationName)
                    .ToListAsync()
            };
            await PopulateMedicationCategoriesAsync(model.CategoryMedicationId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMedication(AddPatientMedicationViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;
            if (!await _context.Medications.AnyAsync(x => x.MedicationId == model.MedicationId && x.IsActive && x.CategoryMedication.IsActive && x.CategoryMedicationId == model.CategoryMedicationId))
                ModelState.AddModelError("MedicationId", "Please select an active medication belonging to your selected category.");

            if (!await _context.CategoryMedications.AnyAsync(x => x.CategoryMedicationId == model.CategoryMedicationId && x.IsActive))
                ModelState.AddModelError("CategoryMedicationId", "Please select an active category.");

            ModelState.Remove("AvailableMedications");

            // EndDate is calculated from the course length, never trusted from the browser.
            ModelState.Remove("EndDate");
            model.EndDate = null;
            if (model.StartDate == default)
                ModelState.AddModelError("StartDate", "Please select a valid start date.");
            if (model.CourseDays.HasValue && model.CourseDays.Value > 0 && model.StartDate != default)
            {
                try { model.EndDate = model.StartDate.Date.AddDays(model.CourseDays.Value - 1); }
                catch (ArgumentOutOfRangeException)
                { ModelState.AddModelError("CourseDays", "This course is too long for the selected start date."); }
            }
            if (ModelState.IsValid)
            {
                var existing = await _context.PatientMedications
                    .FirstOrDefaultAsync(pm => pm.PatientId == model.PatientId &&
                                               pm.MedicationId == model.MedicationId);

                if (existing != null && existing.IsActive)
                {
                    ModelState.AddModelError("MedicationId", "You are already taking this medication.");
                    model.AvailableMedications = await _context.Medications
                        .Where(m => m.IsActive && m.CategoryMedication.IsActive).OrderBy(m => m.MedicationName).ToListAsync();
                    await PopulateMedicationCategoriesAsync(model.CategoryMedicationId);
                    return View(model);
                }

                var patientMedication = new PatientMedication
                {
                    PatientId = model.PatientId,
                    MedicationId = model.MedicationId,
                    Dosage = model.Dosage,
                    Frequency = model.Frequency,
                    Timing = model.Timing,
                    StartDate = model.StartDate,
                    EndDate = model.EndDate,
                    PrescribedBy = string.IsNullOrWhiteSpace(model.PrescribedBy) ? null : model.PrescribedBy.Trim(),
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity?.Name
                };

                if (existing == null)
                    _context.PatientMedications.Add(patientMedication);
                else
                {
                    existing.Dosage = patientMedication.Dosage;
                    existing.Frequency = patientMedication.Frequency;
                    existing.Timing = patientMedication.Timing;
                    existing.StartDate = patientMedication.StartDate;
                    existing.EndDate = patientMedication.EndDate;
                    existing.PrescribedBy = patientMedication.PrescribedBy;
                    existing.IsActive = true;
                    existing.DiscontinuedDate = null;
                    existing.DiscontinuedReason = null;
                    existing.UpdatedDate = DateTime.Now;
                    existing.UpdatedBy = User.Identity?.Name;
                }
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Medication added successfully!";
                return RedirectToAction(nameof(Index));
            }

            model.AvailableMedications = await _context.Medications
                .Where(m => m.IsActive && m.CategoryMedication.IsActive).OrderBy(m => m.MedicationName).ToListAsync();
            await PopulateMedicationCategoriesAsync(model.CategoryMedicationId);
            return View(model);
        }

        // ============================================
        // EDIT MEDICATION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> EditMedication(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientMedication = await _context.PatientMedications
                .FirstOrDefaultAsync(pm => pm.MedicationId == id && pm.PatientId == patient.PatientId);

            if (patientMedication == null) return NotFound();

            var model = new EditPatientMedicationViewModel
            {
                PatientMedicationId = patientMedication.PatientMedicationId,
                MedicationId = patientMedication.MedicationId,
                PatientId = patientMedication.PatientId,
                Dosage = patientMedication.Dosage,
                Frequency = patientMedication.Frequency,
                Timing = patientMedication.Timing,
                StartDate = patientMedication.StartDate,
                EndDate = patientMedication.EndDate,
                CourseDays = patientMedication.EndDate.HasValue && patientMedication.EndDate.Value.Date >= patientMedication.StartDate.Date
                    ? (patientMedication.EndDate.Value.Date - patientMedication.StartDate.Date).Days + 1 : null,
                PrescribedBy = patientMedication.PrescribedBy,
                IsActive = patientMedication.IsActive
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditMedication(EditPatientMedicationViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return RedirectToAction("Login", "Account");
            if (model.PatientId != currentPatient.PatientId) return Forbid();
            model.PatientId = currentPatient.PatientId;

            var patientMedication = await _context.PatientMedications.FirstOrDefaultAsync(pm =>
                pm.PatientId == currentPatient.PatientId && pm.MedicationId == model.MedicationId);
            if (patientMedication == null) return NotFound();
            ModelState.Remove("EndDate");
            model.EndDate = null;
            if (model.StartDate == default)
                ModelState.AddModelError("StartDate", "Please select a valid start date.");
            if (model.CourseDays.HasValue && model.CourseDays.Value > 0 && model.StartDate != default)
            {
                try { model.EndDate = model.StartDate.Date.AddDays(model.CourseDays.Value - 1); }
                catch (ArgumentOutOfRangeException)
                { ModelState.AddModelError("CourseDays", "This course is too long for the selected start date."); }
            }
            if (ModelState.IsValid)
            {
                var patient = await GetCurrentPatientAsync();
                if (patient == null || patientMedication.PatientId != patient.PatientId)
                    return Forbid();

                var wasActive = patientMedication.IsActive;
                patientMedication.Dosage = model.Dosage;
                patientMedication.Frequency = model.Frequency;
                patientMedication.Timing = model.Timing;
                patientMedication.StartDate = model.StartDate;
                patientMedication.EndDate = model.EndDate;
                patientMedication.PrescribedBy = string.IsNullOrWhiteSpace(model.PrescribedBy) ? null : model.PrescribedBy.Trim();
                patientMedication.IsActive = model.IsActive;
                patientMedication.UpdatedDate = DateTime.Now;
                patientMedication.UpdatedBy = User.Identity?.Name;

                if (!model.IsActive && wasActive)
                {
                    patientMedication.DiscontinuedDate = DateTime.Now;
                    patientMedication.DiscontinuedReason = "Discontinued by patient";
                }
                else if (model.IsActive)
                {
                    patientMedication.DiscontinuedDate = null;
                    patientMedication.DiscontinuedReason = null;
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "Medication updated successfully!";
                return RedirectToAction(nameof(Index));
            }

            return View(model);
        }

        // ============================================
        // DELETE MEDICATION (Soft Delete) — CONFIRMATION
        // ============================================
        [HttpGet]
        public async Task<IActionResult> DeleteMedicationConfirm(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var pm = await _context.PatientMedications
                .Include(x => x.Medication)
                    .ThenInclude(m => m.CategoryMedication)
                .FirstOrDefaultAsync(x => x.MedicationId == id
                                       && x.PatientId == patient.PatientId);

            if (pm == null) return NotFound();

            var model = new SoftDeleteViewModel
            {
                Id = pm.MedicationId,
                PatientId = pm.PatientId,
                EntityType = "Medication",
                ItemName = pm.Medication.MedicationName,
                ItemDetail = $"{pm.Dosage} — {pm.Frequency}",
                Category = pm.Medication.CategoryMedication?.CategoryName,
                CreatedDate = pm.CreatedDate
            };

            return View("SoftDelete", model);
        }

        // ============================================
        // DELETE MEDICATION (Soft Delete) — POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMedication(int id, string? reason, bool confirmed = false)
        {
            if (!confirmed)
                ModelState.AddModelError("Confirmed", "Please confirm you want to remove this item.");
            if ((reason?.Length ?? 0) > 200)
                ModelState.AddModelError("Reason", "Reason must be 200 characters or fewer.");
            if (!ModelState.IsValid)
                return await DeleteMedicationConfirm(id);

            var patient = await GetCurrentPatientAsync();
            if (patient == null) return RedirectToAction("Login", "Account");

            var patientMedication = await _context.PatientMedications
                .FirstOrDefaultAsync(pm => pm.MedicationId == id
                                        && pm.PatientId == patient.PatientId);

            if (patientMedication != null)
            {
                patientMedication.IsActive = false;
                patientMedication.DiscontinuedDate = DateTime.Now;
                patientMedication.DiscontinuedReason = string.IsNullOrWhiteSpace(reason)
                    ? "Removed by patient"
                    : reason.Trim();
                patientMedication.UpdatedDate = DateTime.Now;
                patientMedication.UpdatedBy = User.Identity?.Name;

                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Medication removed from your active list.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
