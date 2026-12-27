using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Services;
using NMHL.Models;

namespace NMHL.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class CategoryAllergyController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<CategoryAllergyController> _logger;

        public CategoryAllergyController(ApplicationDbContext context, ILogger<CategoryAllergyController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private string GetCurrentUser()
        {
            return User?.Identity?.Name ?? "System";
        }

        // ============================================
        // LIST (Active only)
        // ============================================
        public async Task<IActionResult> Index()
        {
            var categories = await _context.CategoryAllergies
                .Include(c => c.Allergies)
                .Where(c => c.IsActive)   //Only active categories
                .OrderBy(c => c.CategoryName)
                .ToListAsync();
            return View(categories);
        }

        // ============================================
        // CREATE - GET
        // ============================================
        [HttpGet]
        public IActionResult Create()
        {
            return View();
        }

        // ============================================
        // CREATE - POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CategoryAllergy model)
        {
            model.CategoryName = model.CategoryName?.Trim() ?? "";
            model.Description = model.Description?.Trim() ?? "";
            ModelState.Remove("Allergies");
            ModelState.Remove("CreatedBy");
            ModelState.Remove("UpdatedBy");

            if (ModelState.IsValid)
            {
                var existing = await _context.CategoryAllergies
                    .FirstOrDefaultAsync(c => c.CategoryName.Trim().ToUpper() == model.CategoryName.Trim().ToUpper());

                if (existing != null)
                {
                    ModelState.AddModelError("CategoryName", "This category already exists. If inactive, reactivate it from the inactive records.");
                    return View(model);
                }

                var category = new CategoryAllergy
                {
                    CategoryName = model.CategoryName,
                    Description = model.Description,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = GetCurrentUser()
                };

                _context.CategoryAllergies.Add(category);
                if (!await CatalogueSave.TryAsync(_context, ModelState, "CategoryName")) return View(model);

                TempData["SuccessMessage"] = $"Category '{model.CategoryName}' created successfully!";
                return RedirectToAction("ManageAllergies", "Admin");
            }
            return View(model);
        }

        // ============================================
        // EDIT - GET
        // ============================================
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var category = await _context.CategoryAllergies.FindAsync(id);
            if (category == null) return NotFound();
            return View(category);
        }

        // ============================================
        // EDIT - POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(CategoryAllergy model)
        {
            model.CategoryName = model.CategoryName?.Trim() ?? "";
            model.Description = model.Description?.Trim() ?? "";
            ModelState.Remove("Allergies");
            ModelState.Remove("CreatedBy");
            ModelState.Remove("UpdatedBy");

            if (ModelState.IsValid)
            {
                var category = await _context.CategoryAllergies.FindAsync(model.CategoryAllergyId);
                if (category == null) return NotFound();

                var existing = await _context.CategoryAllergies
                    .FirstOrDefaultAsync(c => c.CategoryName.Trim().ToUpper() == model.CategoryName.Trim().ToUpper() &&
                                              c.CategoryAllergyId != model.CategoryAllergyId);

                if (existing != null)
                {
                    ModelState.AddModelError("CategoryName", "This category already exists. If inactive, reactivate it from the inactive records.");
                    return View(model);
                }


                category.CategoryName = model.CategoryName;
                category.Description = model.Description;
                // Preserve status; Delete and Restore handle lifecycle changes.
                category.UpdatedDate = DateTime.Now;
                category.UpdatedBy = GetCurrentUser();

                if (!await CatalogueSave.TryAsync(_context, ModelState, "CategoryName")) return View(model);

                TempData["SuccessMessage"] = $"Category '{model.CategoryName}' updated successfully!";
                return RedirectToAction("ManageAllergies", "Admin");
            }
            return View(model);
        }

        // ============================================
        // DELETE - Soft delete (IsActive = false)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var category = await _context.CategoryAllergies
                .Include(c => c.Allergies)
                .FirstOrDefaultAsync(c => c.CategoryAllergyId == id);

            if (category == null) return NotFound();

            // Keep child records and patient links intact. Active-category filters
            // prevent new selection until this category is reactivated.
            category.IsActive = false;
            category.UpdatedDate = DateTime.Now;
            category.UpdatedBy = GetCurrentUser();

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Category '{category.CategoryName}' deactivated by {GetCurrentUser()}");
            TempData["SuccessMessage"] = $"Category '{category.CategoryName}' deactivated. Existing patient records are retained; its entries are unavailable for new selection until the category is reactivated.";
            return RedirectToAction("ManageAllergies", "Admin");
        }

        // ============================================
        // DELETED CATEGORIES - View Recycle Bin
        // ============================================
        [HttpGet]
        public async Task<IActionResult> DeletedCategories()
        {
            var categories = await _context.CategoryAllergies
                .Include(c => c.Allergies)
                .Where(c => !c.IsActive)   // Only soft-deleted records
                .OrderBy(c => c.CategoryName)
                .ToListAsync();

            return View(categories);
        }

        // ============================================
        // RESTORE CATEGORY - Flip flag back
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreCategory(int id)
        {
            var category = await _context.CategoryAllergies.FindAsync(id);
            if (category == null) return NotFound();

            category.IsActive = true;
            category.UpdatedDate = DateTime.Now;
            category.UpdatedBy = GetCurrentUser();

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Category '{category.CategoryName}' restored by {GetCurrentUser()}");
            TempData["SuccessMessage"] = $"Category '{category.CategoryName}' reactivated successfully!";
            return RedirectToAction(nameof(DeletedCategories));
        }
    }
}