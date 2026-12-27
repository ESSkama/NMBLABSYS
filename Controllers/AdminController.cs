using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Services;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class AdminController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AdminController> _logger;

        public AdminController(UserManager<IdentityUser> userManager, SignInManager<IdentityUser> signInManager, ApplicationDbContext context,
            ILogger<AdminController> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _logger = logger;
        }

        // ============================================
        // DASHBOARD
        // ============================================
        public async Task<IActionResult> Dashboard()
        {
            var today = DateTime.Now;
            var startOfMonth = new DateTime(today.Year, today.Month, 1);

            var model = new AdminDashboardViewModel
            {
                // Total Counts
                TotalConditions = await _context.Conditions.CountAsync(),
                TotalAllergies = await _context.Allergies.CountAsync(),
                TotalMedications = await _context.Medications.CountAsync(),
                TotalPatients = await _context.Patients.CountAsync(),
                TotalDoctors = await _context.Doctors.CountAsync(),
                TotalTechnicians = await _context.Technicians.CountAsync(),
                TotalTestRequests = await _context.TestRequests.CountAsync(),
                TotalCategories = await _context.TestCategories.CountAsync(),

                // Active suburbs across all provinces
                TotalSuburbs = await _context.Suburbs
                    .CountAsync(s => s.IsActive && s.City.IsActive && s.City.Province.IsActive),

                // Monthly Stats
                NewConditionsThisMonth = await _context.Conditions
                    .CountAsync(c => c.CreatedDate >= startOfMonth),
                NewAllergiesThisMonth = await _context.Allergies
                    .CountAsync(a => a.CreatedDate >= startOfMonth),
                NewMedicationsThisMonth = await _context.Medications
                    .CountAsync(m => m.CreatedDate >= startOfMonth),
                NewPatientsThisMonth = await _context.Patients
                    .CountAsync(p => p.RegistrationDate >= startOfMonth),

                // Category Counts
                CategoryCounts = await GetCategoryCounts(),

                // Recent Activities
                RecentActivities = await GetRecentActivities(10)
            };

            return View(model);
        }

        private async Task<List<CategoryCountViewModel>> GetCategoryCounts()
        {
            var categories = new List<CategoryCountViewModel>();

            // CONDITION CATEGORIES
            var conditionCategories = await _context.PatientConditions
                .Where(pc => pc.IsActive)
                .Include(pc => pc.Condition)
                    .ThenInclude(c => c.CategoryCondition)
                .GroupBy(pc => pc.Condition.CategoryCondition.CategoryName ?? "Uncategorized")
                .Select(g => new CategoryCountViewModel
                {
                    CategoryName = g.Key,
                    Count = g.Select(x => x.PatientId).Distinct().Count(),
                    Icon = "fa-notes-medical",
                    CategoryType = "Conditions",
                    Color = "primary"
                })
                .ToListAsync();
            categories.AddRange(conditionCategories);

            // ALLERGY CATEGORIES
            var allergyCategories = await _context.PatientAllergies
                .Where(pa => pa.IsActive)
                .Include(pa => pa.Allergy)
                    .ThenInclude(a => a.CategoryAllergy)
                .GroupBy(pa => pa.Allergy.CategoryAllergy.CategoryName ?? "Uncategorized")
                .Select(g => new CategoryCountViewModel
                {
                    CategoryName = g.Key,
                    Count = g.Select(x => x.PatientId).Distinct().Count(),
                    Icon = "fa-allergies",
                    CategoryType = "Allergies",
                    Color = "danger"
                })
                .ToListAsync();
            categories.AddRange(allergyCategories);

            // MEDICATION CATEGORIES
            var medicationCategories = await _context.PatientMedications
                .Where(pm => pm.IsActive)
                .Include(pm => pm.Medication)
                    .ThenInclude(m => m.CategoryMedication)
                .GroupBy(pm => pm.Medication.CategoryMedication.CategoryName ?? "Uncategorized")
                .Select(g => new CategoryCountViewModel
                {
                    CategoryName = g.Key,
                    Count = g.Select(x => x.PatientId).Distinct().Count(),
                    Icon = "fa-pills",
                    CategoryType = "Medications",
                    Color = "success"
                })
                .ToListAsync();
            categories.AddRange(medicationCategories);

            return categories;
        }

        private async Task<List<RecentActivityViewModel>> GetRecentActivities(int count)
        {
            var activities = new List<RecentActivityViewModel>();

            var recentConditions = await _context.Conditions
                .OrderByDescending(c => c.CreatedDate)
                .Take(count)
                .Select(c => new RecentActivityViewModel
                {
                    Activity = "Added Condition",
                    EntityType = "Condition",
                    EntityName = c.ConditionName,
                    Timestamp = c.CreatedDate,
                    User = c.CreatedBy ?? "System"
                })
                .ToListAsync();
            activities.AddRange(recentConditions);

            var recentAllergies = await _context.Allergies
                .OrderByDescending(a => a.CreatedDate)
                .Take(count)
                .Select(a => new RecentActivityViewModel
                {
                    Activity = "Added Allergy",
                    EntityType = "Allergy",
                    EntityName = a.AllergyName,
                    Timestamp = a.CreatedDate,
                    User = a.CreatedBy ?? "System"
                })
                .ToListAsync();
            activities.AddRange(recentAllergies);

            var recentMedications = await _context.Medications
                .OrderByDescending(m => m.CreatedDate)
                .Take(count)
                .Select(m => new RecentActivityViewModel
                {
                    Activity = "Added Medication",
                    EntityType = "Medication",
                    EntityName = m.MedicationName,
                    Timestamp = m.CreatedDate,
                    User = m.CreatedBy ?? "System"
                })
                .ToListAsync();
            activities.AddRange(recentMedications);

            // Registration activity contains daily totals only, with no patient identity or exact registration time.
            var registrationTotals = await _context.Patients.AsNoTracking()
                .GroupBy(p => p.RegistrationDate.Date)
                .Select(g => new { Day = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Day).Take(count).ToListAsync();
            activities.AddRange(registrationTotals.Select(x => new RecentActivityViewModel
            {
                Activity = "Patient Registrations",
                EntityType = "Patient",
                EntityName = $"{x.Count} registration(s) on {x.Day:dd MMM yyyy}",
                Timestamp = x.Day,
                User = "Daily summary"
            }));

            return activities
                .OrderByDescending(a => a.Timestamp)
                .Take(count)
                .ToList();
        }

        // ============================================
        // MANAGE CONDITIONS (Master-Detail View)
        // ============================================
        public async Task<IActionResult> ManageConditions(int? categoryId = null)
        {
            var categories = await _context.CategoryConditions
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryName)
                .Select(c => new CategoryWithCountViewModel
                {
                    CategoryConditionId = c.CategoryConditionId,
                    CategoryName = c.CategoryName,
                    Description = c.Description,
                    IsActive = c.IsActive,
                    ConditionCount = _context.Conditions.Count(cond =>
                        cond.CategoryConditionId == c.CategoryConditionId && cond.IsActive)
                })
                .ToListAsync();

            var allConditions = await _context.Conditions
                .Include(c => c.CategoryCondition)
                .Where(c => c.IsActive)
                .OrderBy(c => c.ConditionName)
                .Select(c => new ConditionWithCategoryViewModel
                {
                    ConditionId = c.ConditionId,
                    ConditionName = c.ConditionName,
                    Description = c.Description,
                    IsChronic = c.IsChronic,
                    IsActive = c.IsActive,
                    CategoryConditionId = c.CategoryConditionId,
                    CategoryName = c.CategoryCondition.CategoryName,
                    PatientCount = _context.PatientConditions.Where(pc => pc.ConditionId == c.ConditionId && pc.IsActive).Select(pc => pc.PatientId).Distinct().Count()
                })
                .ToListAsync();

            var model = new ManageConditionsViewModel
            {
                Categories = categories,
                AllConditions = allConditions,
                SelectedCategoryId = categoryId
            };

            return View(model);
        }

        // ============================================
        // MANAGE ALLERGIES (Master-Detail View)
        // ============================================
        public async Task<IActionResult> ManageAllergies(int? categoryId = null)
        {
            var categories = await _context.CategoryAllergies
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryName)
                .Select(c => new CategoryAllergyWithCountViewModel
                {
                    CategoryAllergyId = c.CategoryAllergyId,
                    CategoryName = c.CategoryName,
                    Description = c.Description,
                    IsActive = c.IsActive,
                    AllergyCount = _context.Allergies.Count(a =>
                        a.CategoryAllergyId == c.CategoryAllergyId && a.IsActive)
                })
                .ToListAsync();

            var allAllergies = await _context.Allergies
                .Include(a => a.CategoryAllergy)
                .Where(a => a.IsActive)
                .OrderBy(a => a.AllergyName)
                .Select(a => new AllergyWithCategoryViewModel
                {
                    AllergyId = a.AllergyId,
                    AllergyName = a.AllergyName,
                    Description = a.Description,
                    CommonReactions = a.CommonReactions,
                    IsActive = a.IsActive,
                    CategoryAllergyId = a.CategoryAllergyId,
                    CategoryName = a.CategoryAllergy.CategoryName,
                    PatientCount = _context.PatientAllergies.Where(pa => pa.AllergyId == a.AllergyId && pa.IsActive).Select(pa => pa.PatientId).Distinct().Count()
                })
                .ToListAsync();

            var model = new ManageAllergiesViewModel
            {
                Categories = categories,
                AllAllergies = allAllergies,
                SelectedCategoryId = categoryId
            };

            return View(model);
        }

        // ============================================
        // MANAGE MEDICATIONS (Master-Detail View)
        // ============================================
        public async Task<IActionResult> ManageMedications(int? categoryId = null)
        {
            var categories = await _context.CategoryMedications
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryName)
                .Select(c => new CategoryMedicationWithCountViewModel
                {
                    CategoryMedicationId = c.CategoryMedicationId,
                    CategoryName = c.CategoryName,
                    Description = c.Description,
                    IsActive = c.IsActive,
                    MedicationCount = _context.Medications.Count(m =>
                        m.CategoryMedicationId == c.CategoryMedicationId && m.IsActive)
                })
                .ToListAsync();

            var allMedications = await _context.Medications
                .Include(m => m.CategoryMedication)
                .Where(m => m.IsActive)
                .OrderBy(m => m.MedicationName)
                .Select(m => new MedicationWithCategoryViewModel
                {
                    MedicationId = m.MedicationId,
                    MedicationName = m.MedicationName,
                    Description = m.Description,
                    DosageForm = m.DosageForm,
                    Strength = m.Strength,
                    Frequency = m.Frequency,
                    Timing = m.Timing,
                    CommonSideEffects = m.CommonSideEffects,
                    IsActive = m.IsActive,
                    CategoryMedicationId = m.CategoryMedicationId,
                    CategoryName = m.CategoryMedication.CategoryName,
                    PatientCount = _context.PatientMedications.Where(pm => pm.MedicationId == m.MedicationId && pm.IsActive).Select(pm => pm.PatientId).Distinct().Count()
                })
                .ToListAsync();

            var model = new ManageMedicationsViewModel
            {
                Categories = categories,
                AllMedications = allMedications,
                SelectedCategoryId = categoryId
            };

            return View(model);
        }

        // ============================================
        // CONDITIONS - CRUD
        // ============================================
        public async Task<IActionResult> Conditions()
        {
            var conditions = await _context.Conditions
                .Include(c => c.CategoryCondition)
                .Where(c => c.IsActive)
                .Select(c => new ConditionListViewModel
                {
                    Id = c.ConditionId,
                    ConditionName = c.ConditionName,
                    CategoryName = c.CategoryCondition.CategoryName ?? "Uncategorized",
                    Description = c.Description,
                    IsChronic = c.IsChronic,
                    IsActive = c.IsActive,
                    PatientCount = _context.PatientConditions.Where(pc => pc.ConditionId == c.ConditionId && pc.IsActive).Select(pc => pc.PatientId).Distinct().Count(),
                    CreatedDate = c.CreatedDate,
                    CreatedBy = c.CreatedBy,
                    UpdatedDate = c.UpdatedDate,
                    UpdatedBy = c.UpdatedBy
                })
                .OrderBy(c => c.ConditionName)
                .ToListAsync();

            return View(conditions);
        }

        [HttpGet]
        public async Task<IActionResult> CreateCondition()
        {
            var model = new CreateConditionViewModel
            {
                AvailableCategories = await _context.CategoryConditions
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .ToListAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCondition(CreateConditionViewModel model)
        {
            model.ConditionName = model.ConditionName?.Trim() ?? "";
            model.Description = model.Description?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryConditions.AnyAsync(c => c.CategoryConditionId == model.CategoryConditionId && c.IsActive))
                ModelState.AddModelError("CategoryConditionId", "Please select an active category.");

            if (ModelState.IsValid)
            {
                var existing = await _context.Conditions
                    .FirstOrDefaultAsync(c => c.ConditionName.Trim().ToUpper() == model.ConditionName.Trim().ToUpper());

                if (existing != null)
                {
                    ModelState.AddModelError("ConditionName", "This condition already exists. If inactive, reactivate it from the inactive records.");
                    model.AvailableCategories = await _context.CategoryConditions
                        .Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName)
                        .ToListAsync();
                    return View(model);
                }

                var condition = new Condition
                {
                    ConditionName = model.ConditionName,
                    CategoryConditionId = model.CategoryConditionId,
                    Description = model.Description ?? "",
                    IsChronic = model.IsChronic,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity.Name
                };

                _context.Conditions.Add(condition);
                if (!await CatalogueSave.TryAsync(_context, ModelState, "ConditionName"))
                {
                    model.AvailableCategories = await _context.CategoryConditions.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Condition '{model.ConditionName}' added successfully!";
                return RedirectToAction("ManageConditions", "Admin");
            }

            model.AvailableCategories = await _context.CategoryConditions
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryName)
                .ToListAsync();
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> EditCondition(int id)
        {
            var condition = await _context.Conditions.FindAsync(id);
            if (condition == null) return NotFound();

            var model = new EditConditionViewModel
            {
                ConditionId = condition.ConditionId,
                ConditionName = condition.ConditionName,
                CategoryConditionId = condition.CategoryConditionId,
                Description = condition.Description,
                IsChronic = condition.IsChronic,
                IsActive = condition.IsActive,
                AvailableCategories = await _context.CategoryConditions
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .ToListAsync()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCondition(int id, EditConditionViewModel model)
        {
            model.ConditionName = model.ConditionName?.Trim() ?? "";
            model.Description = model.Description?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryConditions.AnyAsync(c => c.CategoryConditionId == model.CategoryConditionId && c.IsActive))
                ModelState.AddModelError("CategoryConditionId", "Please select an active category.");
            if (id != model.ConditionId) return BadRequest("The condition identifiers do not match.");

            if (ModelState.IsValid)
            {
                var condition = await _context.Conditions.FindAsync(id);
                if (condition == null) return NotFound();

                var existing = await _context.Conditions
                    .FirstOrDefaultAsync(c => c.ConditionName.Trim().ToUpper() == model.ConditionName.Trim().ToUpper() && c.ConditionId != id);

                if (existing != null)
                {
                    ModelState.AddModelError("ConditionName", "This condition already exists. If inactive, reactivate it from the inactive records.");
                    model.AvailableCategories = await _context.CategoryConditions
                        .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                condition.ConditionName = model.ConditionName;
                condition.CategoryConditionId = model.CategoryConditionId;
                condition.Description = model.Description ?? "";
                condition.IsChronic = model.IsChronic;
                // Status changes are handled only by Delete and Restore.
                condition.UpdatedDate = DateTime.Now;
                condition.UpdatedBy = User.Identity.Name;

                if (!await CatalogueSave.TryAsync(_context, ModelState, "ConditionName"))
                {
                    model.AvailableCategories = await _context.CategoryConditions.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Condition '{model.ConditionName}' updated successfully!";
                return RedirectToAction("ManageConditions", "Admin");
            }

            model.AvailableCategories = await _context.CategoryConditions
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCondition(int id)
        {
            var condition = await _context.Conditions.FindAsync(id);
            if (condition == null) return NotFound();

            // Deactivate only the catalogue entry. Existing patient links remain intact.
            if (!condition.IsActive)
            {
                TempData["SuccessMessage"] = "This condition is already inactive.";
                return RedirectToAction(nameof(ManageConditions));
            }

            condition.IsActive = false;
            condition.UpdatedDate = DateTime.Now;
            condition.UpdatedBy = User.Identity?.Name ?? "Admin";

            await _context.SaveChangesAsync();

            _logger.LogInformation("Condition {ConditionId} deactivated by Admin: {User}",
                condition.ConditionId, User.Identity?.Name);
            TempData["SuccessMessage"] = $"Condition '{condition.ConditionName}' deactivated. Existing patient records have been kept. You can reactivate it from the inactive records.";
            return RedirectToAction(nameof(ManageConditions));
        }

        [HttpGet]
        public async Task<IActionResult> DeletedConditions()
        {
            var conditions = await _context.Conditions
                .Include(c => c.CategoryCondition)
                .Where(c => !c.IsActive)
                .Select(c => new ConditionListViewModel
                {
                    Id = c.ConditionId,
                    ConditionName = c.ConditionName,
                    CategoryName = c.CategoryCondition.CategoryName ?? "Uncategorized",
                    Description = c.Description,
                    IsChronic = c.IsChronic,
                    IsActive = c.IsActive,
                    PatientCount = _context.PatientConditions.Where(pc => pc.ConditionId == c.ConditionId && pc.IsActive).Select(pc => pc.PatientId).Distinct().Count(),
                    CreatedDate = c.CreatedDate,
                    CreatedBy = c.CreatedBy,
                    UpdatedDate = c.UpdatedDate,
                    UpdatedBy = c.UpdatedBy
                })
                .OrderBy(c => c.ConditionName)
                .ToListAsync();

            return View(conditions);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreCondition(int id)
        {
            var condition = await _context.Conditions.FindAsync(id);
            if (condition == null) return NotFound();

            if (!await _context.CategoryConditions.AnyAsync(c => c.CategoryConditionId == condition.CategoryConditionId && c.IsActive))
            {
                TempData["ErrorMessage"] = "Reactivate the category before reactivating this item.";
                return RedirectToAction("DeletedConditions");
            }
            condition.IsActive = true;
            condition.UpdatedDate = DateTime.Now;
            condition.UpdatedBy = User.Identity.Name;

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Condition '{condition.ConditionName}' restored by Admin: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Condition '{condition.ConditionName}' reactivated successfully!";
            return RedirectToAction(nameof(DeletedConditions));
        }

        // ============================================
        // ALLERGIES - CRUD
        // ============================================
        public async Task<IActionResult> Allergies()
        {
            var allergies = await _context.Allergies
                .Include(a => a.CategoryAllergy)
                .Where(a => a.IsActive)
                .Select(a => new AllergyListViewModel
                {
                    Id = a.AllergyId,
                    AllergyName = a.AllergyName,
                    CategoryName = a.CategoryAllergy.CategoryName ?? "Uncategorized",
                    Description = a.Description,
                    CommonReactions = a.CommonReactions,
                    IsActive = a.IsActive,
                    PatientCount = _context.PatientAllergies.Where(pa => pa.AllergyId == a.AllergyId && pa.IsActive).Select(pa => pa.PatientId).Distinct().Count(),
                    CreatedDate = a.CreatedDate,
                    CreatedBy = a.CreatedBy,
                    UpdatedDate = a.UpdatedDate,
                    UpdatedBy = a.UpdatedBy
                })
                .OrderBy(a => a.AllergyName)
                .ToListAsync();

            return View(allergies);
        }

        [HttpGet]
        public async Task<IActionResult> CreateAllergy()
        {
            var model = new CreateAllergyViewModel
            {
                AvailableCategories = await _context.CategoryAllergies
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .ToListAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAllergy(CreateAllergyViewModel model)
        {
            model.CommonReactions = model.CommonReactions?.Trim();
            model.AllergyName = model.AllergyName?.Trim() ?? "";
            model.Description = model.Description?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryAllergies.AnyAsync(c => c.CategoryAllergyId == model.CategoryAllergyId && c.IsActive))
                ModelState.AddModelError("CategoryAllergyId", "Please select an active category.");

            if (ModelState.IsValid)
            {
                var existing = await _context.Allergies
                    .FirstOrDefaultAsync(a => a.AllergyName.Trim().ToUpper() == model.AllergyName.Trim().ToUpper());

                if (existing != null)
                {
                    ModelState.AddModelError("AllergyName", "This allergy already exists. If inactive, reactivate it from the inactive records.");
                    model.AvailableCategories = await _context.CategoryAllergies
                        .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                var allergy = new Allergy
                {
                    AllergyName = model.AllergyName,
                    CategoryAllergyId = model.CategoryAllergyId,
                    Description = model.Description ?? "",
                    CommonReactions = model.CommonReactions,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity.Name
                };

                _context.Allergies.Add(allergy);
                if (!await CatalogueSave.TryAsync(_context, ModelState, "AllergyName"))
                {
                    model.AvailableCategories = await _context.CategoryAllergies.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Allergy '{model.AllergyName}' added successfully!";
                return RedirectToAction("ManageAllergies", "Admin");
            }

            model.AvailableCategories = await _context.CategoryAllergies
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> EditAllergy(int id)
        {
            var allergy = await _context.Allergies.FindAsync(id);
            if (allergy == null) return NotFound();

            var model = new EditAllergyViewModel
            {
                AllergyId = allergy.AllergyId,
                AllergyName = allergy.AllergyName,
                CategoryAllergyId = allergy.CategoryAllergyId,
                Description = allergy.Description,
                CommonReactions = allergy.CommonReactions,
                IsActive = allergy.IsActive,
                AvailableCategories = await _context.CategoryAllergies
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAllergy(EditAllergyViewModel model)
        {
            model.CommonReactions = model.CommonReactions?.Trim();
            model.AllergyName = model.AllergyName?.Trim() ?? "";
            model.Description = model.Description?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryAllergies.AnyAsync(c => c.CategoryAllergyId == model.CategoryAllergyId && c.IsActive))
                ModelState.AddModelError("CategoryAllergyId", "Please select an active category.");
            if (await _context.Allergies.AnyAsync(x => x.AllergyName.Trim().ToUpper() == model.AllergyName.ToUpper() && x.AllergyId != model.AllergyId))
                ModelState.AddModelError("AllergyName", "This allergy already exists. If inactive, reactivate it from the inactive records.");

            if (ModelState.IsValid)
            {
                var allergy = await _context.Allergies.FindAsync(model.AllergyId);
                if (allergy == null) return NotFound();

                allergy.AllergyName = model.AllergyName;
                allergy.CategoryAllergyId = model.CategoryAllergyId;
                allergy.Description = model.Description ?? "";
                allergy.CommonReactions = model.CommonReactions;
                // Status changes are handled only by Delete and Restore.
                allergy.UpdatedDate = DateTime.Now;
                allergy.UpdatedBy = User.Identity.Name;

                if (!await CatalogueSave.TryAsync(_context, ModelState, "AllergyName"))
                {
                    model.AvailableCategories = await _context.CategoryAllergies.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Allergy '{model.AllergyName}' updated successfully!";
                return RedirectToAction("ManageAllergies", "Admin");
            }

            model.AvailableCategories = await _context.CategoryAllergies
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAllergy(int id)
        {
            var allergy = await _context.Allergies.FindAsync(id);
            if (allergy == null) return NotFound();
            if (!allergy.IsActive)
            {
                TempData["SuccessMessage"] = "This allergy is already inactive.";
                return RedirectToAction(nameof(ManageAllergies));
            }
            // Keep patient links and medical history; deactivate only the catalogue entry.
            allergy.IsActive = false;
            allergy.UpdatedDate = DateTime.Now;
            allergy.UpdatedBy = User.Identity?.Name ?? "Admin";
            await _context.SaveChangesAsync();
            _logger.LogInformation("Allergy {Id} deactivated by {User}", id, User.Identity?.Name);
            TempData["SuccessMessage"] = $"Allergy '{allergy.AllergyName}' deactivated. Existing patient records have been kept. Reactivate it from the inactive records.";
            return RedirectToAction(nameof(ManageAllergies));
        }

        [HttpGet]
        public async Task<IActionResult> DeletedAllergies()
        {
            var allergies = await _context.Allergies
                .Include(a => a.CategoryAllergy)
                .Where(a => !a.IsActive)
                .Select(a => new AllergyListViewModel
                {
                    Id = a.AllergyId,
                    AllergyName = a.AllergyName,
                    CategoryName = a.CategoryAllergy.CategoryName ?? "Uncategorized",
                    Description = a.Description,
                    CommonReactions = a.CommonReactions,
                    IsActive = a.IsActive,
                    PatientCount = _context.PatientAllergies.Where(pa => pa.AllergyId == a.AllergyId && pa.IsActive).Select(pa => pa.PatientId).Distinct().Count(),
                    CreatedDate = a.CreatedDate,
                    CreatedBy = a.CreatedBy,
                    UpdatedDate = a.UpdatedDate,
                    UpdatedBy = a.UpdatedBy
                })
                .OrderBy(a => a.AllergyName)
                .ToListAsync();

            return View(allergies);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreAllergy(int id)
        {
            var allergy = await _context.Allergies.FindAsync(id);
            if (allergy == null) return NotFound();

            if (!await _context.CategoryAllergies.AnyAsync(c => c.CategoryAllergyId == allergy.CategoryAllergyId && c.IsActive))
            {
                TempData["ErrorMessage"] = "Reactivate the category before reactivating this item.";
                return RedirectToAction("DeletedAllergies");
            }
            allergy.IsActive = true;
            allergy.UpdatedDate = DateTime.Now;
            allergy.UpdatedBy = User.Identity.Name;

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Allergy '{allergy.AllergyName}' restored by Admin: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Allergy '{allergy.AllergyName}' reactivated successfully!";
            return RedirectToAction(nameof(DeletedAllergies));
        }

        // ============================================
        // MEDICATIONS - CRUD
        // ============================================
        public async Task<IActionResult> Medications()
        {
            var medications = await _context.Medications
                .Include(m => m.CategoryMedication)
                .Where(m => m.IsActive)
                .Select(m => new MedicationListViewModel
                {
                    Id = m.MedicationId,
                    MedicationName = m.MedicationName,
                    CategoryName = m.CategoryMedication.CategoryName ?? "Uncategorized",
                    Description = m.Description,
                    DosageForm = m.DosageForm,
                    Strength = m.Strength,
                    Frequency = m.Frequency,
                    Timing = m.Timing,
                    CommonSideEffects = m.CommonSideEffects,
                    IsActive = m.IsActive,
                    PatientCount = _context.PatientMedications.Where(pm => pm.MedicationId == m.MedicationId && pm.IsActive).Select(pm => pm.PatientId).Distinct().Count(),
                    CreatedDate = m.CreatedDate,
                    CreatedBy = m.CreatedBy,
                    UpdatedDate = m.UpdatedDate,
                    UpdatedBy = m.UpdatedBy
                })
                .OrderBy(m => m.MedicationName)
                .ToListAsync();

            return View(medications);
        }

        [HttpGet]
        public IActionResult CreateMedication()
        {
            var model = new CreateMedicationViewModel
            {
                AvailableCategories = _context.CategoryMedications
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .ToList()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateMedication(CreateMedicationViewModel model)
        {
            model.CommonSideEffects = model.CommonSideEffects?.Trim();
            model.MedicationName = model.MedicationName?.Trim() ?? "";
            model.Description = model.Description?.Trim();
            model.Strength = model.Strength?.Trim();
            model.DosageForm = model.DosageForm?.Trim();
            model.Frequency = model.Frequency?.Trim();
            model.Timing = model.Timing?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryMedications.AnyAsync(c => c.CategoryMedicationId == model.CategoryMedicationId && c.IsActive))
                ModelState.AddModelError("CategoryMedicationId", "Please select an active category.");

            if (ModelState.IsValid)
            {
                var existing = await _context.Medications
                    .FirstOrDefaultAsync(m => m.MedicationName.Trim().ToUpper() == model.MedicationName.Trim().ToUpper());

                if (existing != null)
                {
                    ModelState.AddModelError("MedicationName", "This medication already exists. If inactive, reactivate it from the inactive records.");
                    model.AvailableCategories = await _context.CategoryMedications
                        .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                var medication = new Medication
                {
                    MedicationName = model.MedicationName,
                    CategoryMedicationId = model.CategoryMedicationId,
                    Description = model.Description ?? "",
                    DosageForm = model.DosageForm ?? "",
                    Strength = model.Strength ?? "",
                    Frequency = model.Frequency ?? "",
                    Timing = model.Timing ?? "",
                    CommonSideEffects = model.CommonSideEffects,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity.Name
                };

                _context.Medications.Add(medication);
                if (!await CatalogueSave.TryAsync(_context, ModelState, "MedicationName"))
                {
                    model.AvailableCategories = await _context.CategoryMedications.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Medication '{model.MedicationName}' added successfully!";
                return RedirectToAction(nameof(ManageMedications), new { categoryId = model.CategoryMedicationId });
            }

            model.AvailableCategories = await _context.CategoryMedications
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> EditMedication(int id)
        {
            var medication = await _context.Medications.FindAsync(id);
            if (medication == null) return NotFound();

            var model = new EditMedicationViewModel
            {
                MedicationId = medication.MedicationId,
                MedicationName = medication.MedicationName,
                CategoryMedicationId = medication.CategoryMedicationId,
                Description = medication.Description,
                DosageForm = medication.DosageForm,
                Strength = medication.Strength,
                Frequency = medication.Frequency,
                Timing = medication.Timing,
                CommonSideEffects = medication.CommonSideEffects,
                IsActive = medication.IsActive,
                AvailableCategories = await _context.CategoryMedications
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditMedication(EditMedicationViewModel model)
        {
            model.CommonSideEffects = model.CommonSideEffects?.Trim();
            model.MedicationName = model.MedicationName?.Trim() ?? "";
            model.Description = model.Description?.Trim();
            model.Strength = model.Strength?.Trim();
            model.DosageForm = model.DosageForm?.Trim();
            model.Frequency = model.Frequency?.Trim();
            model.Timing = model.Timing?.Trim();

            ModelState.Remove("AvailableCategories");

            if (!await _context.CategoryMedications.AnyAsync(c => c.CategoryMedicationId == model.CategoryMedicationId && c.IsActive))
                ModelState.AddModelError("CategoryMedicationId", "Please select an active category.");
            if (await _context.Medications.AnyAsync(x => x.MedicationName.Trim().ToUpper() == model.MedicationName.ToUpper() && x.MedicationId != model.MedicationId))
                ModelState.AddModelError("MedicationName", "This medication already exists. If inactive, reactivate it from the inactive records.");

            if (ModelState.IsValid)
            {
                var medication = await _context.Medications.FindAsync(model.MedicationId);
                if (medication == null) return NotFound();

                medication.MedicationName = model.MedicationName;
                medication.CategoryMedicationId = model.CategoryMedicationId;
                medication.Description = model.Description ?? "";
                medication.DosageForm = model.DosageForm ?? "";
                medication.Strength = model.Strength ?? "";
                medication.Frequency = model.Frequency ?? "";
                medication.Timing = model.Timing ?? "";
                medication.CommonSideEffects = model.CommonSideEffects;
                // Status changes are handled only by Delete and Restore.
                medication.UpdatedDate = DateTime.Now;
                medication.UpdatedBy = User.Identity.Name;

                if (!await CatalogueSave.TryAsync(_context, ModelState, "MedicationName"))
                {
                    model.AvailableCategories = await _context.CategoryMedications.Where(c => c.IsActive)
                        .OrderBy(c => c.CategoryName).ToListAsync();
                    return View(model);
                }

                TempData["SuccessMessage"] = $"Medication '{model.MedicationName}' updated successfully!";
                return RedirectToAction(nameof(ManageMedications), new { categoryId = model.CategoryMedicationId });
            }

            model.AvailableCategories = await _context.CategoryMedications
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> DeletedMedications()
        {
            var medications = await _context.Medications
                .Include(m => m.CategoryMedication)
                .Where(m => !m.IsActive)
                .Select(m => new MedicationListViewModel
                {
                    Id = m.MedicationId,
                    MedicationName = m.MedicationName,
                    CategoryName = m.CategoryMedication.CategoryName ?? "Uncategorized",
                    Description = m.Description,
                    DosageForm = m.DosageForm,
                    Strength = m.Strength,
                    Frequency = m.Frequency,
                    Timing = m.Timing,
                    CommonSideEffects = m.CommonSideEffects,
                    IsActive = m.IsActive,
                    PatientCount = _context.PatientMedications.Where(pm => pm.MedicationId == m.MedicationId && pm.IsActive).Select(pm => pm.PatientId).Distinct().Count(),
                    CreatedDate = m.CreatedDate,
                    CreatedBy = m.CreatedBy,
                    UpdatedDate = m.UpdatedDate,
                    UpdatedBy = m.UpdatedBy
                })
                .OrderBy(m => m.MedicationName)
                .ToListAsync();

            return View(medications);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreMedication(int id)
        {
            var medication = await _context.Medications.FindAsync(id);
            if (medication == null) return NotFound();

            if (!await _context.CategoryMedications.AnyAsync(c => c.CategoryMedicationId == medication.CategoryMedicationId && c.IsActive))
            {
                TempData["ErrorMessage"] = "Reactivate the category before reactivating this item.";
                return RedirectToAction("DeletedMedications");
            }
            medication.IsActive = true;
            medication.UpdatedDate = DateTime.Now;
            medication.UpdatedBy = User.Identity.Name;

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Medication '{medication.MedicationName}' restored by Admin: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Medication '{medication.MedicationName}' reactivated successfully!";
            return RedirectToAction(nameof(DeletedMedications));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMedication(int id)
        {
            var medication = await _context.Medications.FindAsync(id);
            if (medication == null) return NotFound();
            if (!medication.IsActive)
            {
                TempData["SuccessMessage"] = "This medication is already inactive.";
                return RedirectToAction(nameof(ManageMedications));
            }
            // Keep patient links and medical history; deactivate only the catalogue entry.
            medication.IsActive = false;
            medication.UpdatedDate = DateTime.Now;
            medication.UpdatedBy = User.Identity?.Name ?? "Admin";
            await _context.SaveChangesAsync();
            _logger.LogInformation("Medication {Id} deactivated by {User}", id, User.Identity?.Name);
            TempData["SuccessMessage"] = $"Medication '{medication.MedicationName}' deactivated. Existing patient records have been kept. Reactivate it from the inactive records.";
            return RedirectToAction(nameof(ManageMedications));
        }

        // ============================================
        // PROFILE - Admin's Own Profile
        // ============================================
        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var claims = await _userManager.GetClaimsAsync(user);
            var model = new AdminProfileViewModel
            {
                FirstName = claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.GivenName)?.Value ?? "",
                LastName = claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.Surname)?.Value ?? "",
                Email = user.Email,
                UserName = user.UserName,
                PhoneNumber = user.PhoneNumber,
                IsEmailConfirmed = user.EmailConfirmed
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(AdminProfileViewModel model)
        {
            ModelState.Remove("UserName");
            ModelState.Remove("IsEmailConfirmed");
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            model.FirstName = model.FirstName.Trim();
            model.LastName = model.LastName.Trim();
            model.Email = model.Email.Trim();
            model.PhoneNumber = model.PhoneNumber.Trim();

            var emailOwner = await _userManager.FindByEmailAsync(model.Email);
            if (emailOwner != null && emailOwner.Id != user.Id)
            {
                ModelState.AddModelError("Email", "This email is already taken.");
                return View(model);
            }

            // Existing AspNetUserClaims stores names; no new table or Identity model.
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var givenType = System.Security.Claims.ClaimTypes.GivenName;
                var surnameType = System.Security.Claims.ClaimTypes.Surname;
                var nameClaims = await _context.UserClaims.Where(c => c.UserId == user.Id
                    && (c.ClaimType == givenType || c.ClaimType == surnameType)).ToListAsync();
                foreach (var item in new[] { (Type: givenType, Value: model.FirstName), (Type: surnameType, Value: model.LastName) })
                {
                    var matches = nameClaims.Where(c => c.ClaimType == item.Type).ToList();
                    if (matches.Count == 0)
                        _context.UserClaims.Add(new IdentityUserClaim<string> { UserId = user.Id, ClaimType = item.Type, ClaimValue = item.Value });
                    else
                    {
                        matches[0].ClaimValue = item.Value;
                        // Preserve one authoritative name/surname claim per account.
                        _context.UserClaims.RemoveRange(matches.Skip(1));
                    }
                }
                user.Email = model.Email;
                user.UserName = model.Email;
                user.PhoneNumber = model.PhoneNumber;
                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    foreach (var error in result.Errors) ModelState.AddModelError("", error.Description);
                    return View(model);
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Unable to save admin profile for {UserId}", user.Id);
                ModelState.AddModelError("", "Your profile could not be saved. Please try again.");
                return View(model);
            }
            await _signInManager.RefreshSignInAsync(user);
            TempData["SuccessMessage"] = "Profile updated successfully!";
            return RedirectToAction(nameof(Profile));
        }

    }
}