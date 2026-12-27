using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class ProvinceController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ProvinceController> _logger;

        public ProvinceController(ApplicationDbContext context, ILogger<ProvinceController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private string CurrentUser => User.Identity?.Name ?? "Admin";

        [HttpGet]
        public async Task<IActionResult> Index(bool inactive = false)
        {
            ViewBag.ShowInactive = inactive;
            return View(await _context.Provinces.AsNoTracking().Include(p => p.Cities)
                .Where(p => p.IsActive != inactive).OrderBy(p => p.ProvinceName).ToListAsync());
        }

        private async Task ValidateProvinceAsync(ProvinceFormViewModel model)
        {
            model.ProvinceName = (model.ProvinceName ?? "").Trim();
            model.ProvinceCode = (model.ProvinceCode ?? "").Trim().ToUpperInvariant();
            // Validate the normalised values rather than the original form strings.
            ModelState.Remove(nameof(model.ProvinceName));
            ModelState.Remove(nameof(model.ProvinceCode));
            TryValidateModel(model);
            var nameKey = model.ProvinceName.ToUpperInvariant();
            var codeKey = model.ProvinceCode;
            if (await _context.Provinces.AnyAsync(p => p.ProvinceId != model.ProvinceId
                && p.ProvinceName.Trim().ToUpper() == nameKey))
                ModelState.AddModelError(nameof(model.ProvinceName),
                    "This province already exists. If it is inactive, reactivate it from Inactive Provinces.");
            if (await _context.Provinces.AnyAsync(p => p.ProvinceId != model.ProvinceId
                && p.ProvinceCode.Trim().ToUpper() == codeKey))
                ModelState.AddModelError(nameof(model.ProvinceCode), "This province code already exists.");
        }

        [HttpGet]
        public IActionResult Create() => View(new ProvinceFormViewModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ProvinceFormViewModel model)
        {
            model.ProvinceId = 0;
            // Serialize duplicate checks with the insert; concurrent requests cannot
            // both successfully insert the same name through this controller.
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                await ValidateProvinceAsync(model);
                if (!ModelState.IsValid) return View(model);
                _context.Provinces.Add(new Province
                {
                    ProvinceName = model.ProvinceName,
                    ProvinceCode = model.ProvinceCode,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = CurrentUser
                });
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                TempData["SuccessMessage"] = "Province added. You can now add its cities and suburbs.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is DbUpdateException || ex is Microsoft.Data.SqlClient.SqlException)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Unable to create province");
                ModelState.AddModelError("", "The province could not be saved. Another administrator may have updated the list; check for an existing entry and try again.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var province = await _context.Provinces.AsNoTracking().FirstOrDefaultAsync(p => p.ProvinceId == id);
            if (province == null) return NotFound();
            return View(new ProvinceFormViewModel
            {
                ProvinceId = province.ProvinceId,
                ProvinceName = province.ProvinceName,
                ProvinceCode = province.ProvinceCode
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ProvinceFormViewModel model)
        {
            if (id != model.ProvinceId) return BadRequest();
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var province = await _context.Provinces.FirstOrDefaultAsync(p => p.ProvinceId == id);
                if (province == null) return NotFound();
                await ValidateProvinceAsync(model);
                if (province.ProvinceName != model.ProvinceName
                    && await _context.Patients.AnyAsync(p => p.Province != null
                        && p.Province.Trim().ToUpper() == province.ProvinceName.Trim().ToUpper()))
                    ModelState.AddModelError(nameof(model.ProvinceName),
                        "This province is used in patient addresses. Its name cannot be changed here. You can still edit its code or deactivate it.");
                if (!ModelState.IsValid) return View(model);
                province.ProvinceName = model.ProvinceName;
                province.ProvinceCode = model.ProvinceCode;
                province.UpdatedDate = DateTime.Now;
                province.UpdatedBy = CurrentUser;
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                TempData["SuccessMessage"] = "Province updated.";
                return RedirectToAction(nameof(Index), new { inactive = !province.IsActive });
            }
            catch (Exception ex) when (ex is DbUpdateException || ex is Microsoft.Data.SqlClient.SqlException)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Unable to update province {ProvinceId}", id);
                ModelState.AddModelError("", "The province could not be updated. Check for an existing name or code and try again.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Deactivate(int id)
        {
            var province = await _context.Provinces.AsNoTracking().FirstOrDefaultAsync(p => p.ProvinceId == id);
            if (province == null) return NotFound();
            return View(province);
        }

        [HttpPost, ActionName("Deactivate")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeactivateConfirmed(int id) => SetStatusAsync(id, false);

        [HttpGet]
        public async Task<IActionResult> Reactivate(int id)
        {
            var province = await _context.Provinces.AsNoTracking().FirstOrDefaultAsync(p => p.ProvinceId == id);
            if (province == null) return NotFound();
            return View(province);
        }

        [HttpPost, ActionName("Reactivate")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ReactivateConfirmed(int id) => SetStatusAsync(id, true);

        private async Task<IActionResult> SetStatusAsync(int id, bool active)
        {
            var province = await _context.Provinces.FindAsync(id);
            if (province == null) return NotFound();
            if (province.IsActive == active)
            {
                TempData["SuccessMessage"] = active ? "Province is already active." : "Province is already inactive.";
                return RedirectToAction(nameof(Index), new { inactive = !active });
            }
            province.IsActive = active;
            province.UpdatedDate = DateTime.Now;
            province.UpdatedBy = CurrentUser;
            try
            {
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = active
                    ? "Province reactivated. Individually inactive cities and suburbs remain inactive."
                    : "Province deactivated. Existing patient addresses, cities and suburbs have been kept.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Unable to change province status {ProvinceId}", id);
                TempData["ErrorMessage"] = "Province status could not be updated. Please try again.";
            }
            return RedirectToAction(nameof(Index), new { inactive = !active });
        }
    }
}
