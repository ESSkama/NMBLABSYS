using NMHL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class LocationController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<LocationController> _logger;

        public LocationController(ApplicationDbContext context, ILogger<LocationController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private string GetCurrentUser()
        {
            return User?.Identity?.Name ?? "System";
        }

        private async Task PopulateCitiesAsync(int selectedCityId = 0, int provinceId = 0)
        {
            await PopulateProvincesAsync(provinceId);
            var cities = await _context.Cities.Include(c => c.Province)
                .Where(c => c.IsActive && c.Province.IsActive && c.ProvinceId == provinceId)
                .OrderBy(c => c.CityName).ToListAsync();
            ViewBag.Cities = new SelectList(cities, "CityId", "CityName", selectedCityId);
        }

        private async Task ValidateCityAsync(SuburbViewModel model)
        {
            await PopulateCitiesAsync(model.CityId, model.ProvinceId);
            if (!await _context.Cities.AnyAsync(c => c.CityId == model.CityId && c.ProvinceId == model.ProvinceId && c.IsActive
                && c.Province.IsActive))
                ModelState.AddModelError("CityId", "Select an active city or town.");
            model.SuburbName = model.SuburbName?.Trim() ?? "";
            if (!await _context.Provinces.AnyAsync(p => p.ProvinceId == model.ProvinceId && p.IsActive))
                ModelState.AddModelError("ProvinceId", "Select an active province.");
            var codes = LocationPostalCodes.Parse(model.PostalCodesText);
            model.PostalCode = codes.FirstOrDefault() ?? "";
            if (codes.Length == 0 || codes.Any(code => !System.Text.RegularExpressions.Regex.IsMatch(code, "^[0-9]{4}$")))
                ModelState.AddModelError("PostalCodesText", "Enter at least one four-digit postal code.");

        }

        [HttpGet]
        public async Task<IActionResult> Cities()
        {
            return View(await _context.Cities.Include(c => c.Province)
                .Where(c => c.IsActive)
                .OrderBy(c => c.CityName).ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> CreateCity()
        {
            await PopulateProvincesAsync();
            return View(new CityViewModel());
        }

        private async Task PopulateProvincesAsync(int selected = 0)
        {
            ViewBag.Provinces = new SelectList(await _context.Provinces.AsNoTracking()
                .Where(p => p.IsActive).OrderBy(p => p.ProvinceName).ToListAsync(),
                "ProvinceId", "ProvinceName", selected);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCity(CityViewModel model)
        {
            await PopulateProvincesAsync(model.ProvinceId);
            model.CityName = model.CityName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(model.CityName))
                ModelState.AddModelError("CityName", "City or town name is required.");
            var province = await _context.Provinces
                .FirstOrDefaultAsync(p => p.IsActive && p.ProvinceId == model.ProvinceId);
            if (province == null)
                ModelState.AddModelError("ProvinceId", "Select an active province.");
            if (province != null && await _context.Cities.AnyAsync(c => c.ProvinceId == province.ProvinceId
                && c.CityName.Trim().ToUpper() == model.CityName.ToUpper()))
                ModelState.AddModelError("CityName", "This city or town already exists in the selected province. If inactive, restore it from the inactive records.");
            if (!ModelState.IsValid) return View(model);
            try
            {
                _context.Cities.Add(new City
                {
                    CityName = model.CityName,
                    ProvinceId = province!.ProvinceId,
                    IsActive = true,
                    CreatedBy = GetCurrentUser(),
                    CreatedDate = DateTime.Now
                });
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "City or town added successfully. You can now add its suburbs.";
                return RedirectToAction(nameof(Cities));
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Unable to save city");
                ModelState.AddModelError("", "The city could not be saved. Please try again.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> EditCity(int id)
        {
            var city = await _context.Cities.AsNoTracking().Include(c => c.Province).FirstOrDefaultAsync(c => c.CityId == id
                && c.IsActive);
            if (city == null) return NotFound();
            await PopulateProvincesAsync(city.ProvinceId);
            return View(new CityViewModel { CityId = city.CityId, CityName = city.CityName, ProvinceId = city.ProvinceId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCity(CityViewModel model)
        {
            var city = await _context.Cities.Include(c => c.Province).FirstOrDefaultAsync(c => c.CityId == model.CityId
                && c.IsActive);
            if (city == null) return NotFound();
            await PopulateProvincesAsync(model.ProvinceId);
            model.CityName = model.CityName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(model.CityName))
                ModelState.AddModelError("CityName", "City or town name is required.");
            if (model.ProvinceId != city.ProvinceId)
                ModelState.AddModelError("ProvinceId", "A city cannot be moved to another province. Add a new city instead.");
            if (await _context.Cities.AnyAsync(c => c.CityId != city.CityId && c.ProvinceId == city.ProvinceId
                && c.CityName.Trim().ToUpper() == model.CityName.ToUpper()))
                ModelState.AddModelError("CityName", "This city or town already exists.");
            if (city.CityName != model.CityName && await _context.Patients.AnyAsync(p => p.City == city.CityName && p.Province == city.Province.ProvinceName))
                ModelState.AddModelError("", "This city is used by patients and cannot be renamed here.");
            if (!ModelState.IsValid) return View(model);
            city.CityName = model.CityName;
            city.UpdatedDate = DateTime.Now;
            city.UpdatedBy = GetCurrentUser();
            try
            {
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "City or town updated successfully.";
                return RedirectToAction(nameof(Cities));
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Unable to update city");
                ModelState.AddModelError("", "The city could not be updated. Please try again.");
                return View(model);
            }
        }

        [HttpGet]
        [ActionName("DeleteCity")]
        public async Task<IActionResult> ConfirmDeactivateCity(int id)
        {
            var city = await _context.Cities.AsNoTracking().Include(c => c.Province)
                .FirstOrDefaultAsync(c => c.CityId == id);
            if (city == null) return NotFound();
            return View("DeactivateCity", city);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCity(int id)
        {
            var city = await _context.Cities.Include(c => c.Province).FirstOrDefaultAsync(c => c.CityId == id && c.IsActive);
            if (city == null) return NotFound();
            // Keep suburbs and saved patient addresses; the city becomes unavailable for new selection.
            city.IsActive = false;
            city.UpdatedDate = DateTime.Now;
            city.UpdatedBy = GetCurrentUser();
            try
            {
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "City or town deactivated. Existing addresses are retained; its suburbs are unavailable for new selection until reactivation.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Unable to delete city");
                TempData["ErrorMessage"] = "The city could not be deactivated. Please try again.";
            }
            return RedirectToAction(nameof(Cities));
        }

        [HttpGet]
        public async Task<IActionResult> DeletedCities()
        {
            return View(await _context.Cities.AsNoTracking().Include(c => c.Province)
                .Where(c => !c.IsActive)
                .OrderBy(c => c.CityName).ToListAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreCity(int id)
        {
            var city = await _context.Cities.Include(c => c.Province).FirstOrDefaultAsync(c => c.CityId == id
                && !c.IsActive);
            if (city == null) return NotFound();
            if (!city.Province.IsActive)
            {
                TempData["ErrorMessage"] = "Reactivate the city’s province before reactivating this city.";
                return RedirectToAction(nameof(DeletedCities));
            }
            city.IsActive = true;
            city.UpdatedDate = DateTime.Now;
            city.UpdatedBy = GetCurrentUser();
            try
            {
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "City or town reactivated. Its inactive suburbs can now be reactivated separately.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Unable to restore city");
                TempData["ErrorMessage"] = "The city could not be reactivated. Please try again.";
            }
            return RedirectToAction(nameof(DeletedCities));
        }

        // ============================================
        // SUBURB MANAGEMENT (Admin)
        // ============================================
        // LIST — Active only
        public async Task<IActionResult> Index()
        {
            var suburbs = await _context.Suburbs
                .Include(s => s.City)
                .ThenInclude(c => c.Province)
                .Where(s => s.IsActive)   // Active only
                .OrderBy(s => s.SuburbName)
                .Select(s => new SuburbViewModel
                {
                    SuburbId = s.SuburbId,
                    SuburbName = s.SuburbName,
                    PostalCode = s.PostalCode,
                    PostalCodes = s.PostalCodes.Select(p => p.Code).ToList(),
                    ProvinceId = s.City.ProvinceId,
                    CityId = s.CityId,
                    CityName = s.City.CityName,
                    ProvinceName = s.City.Province.ProvinceName,
                    IsActive = s.IsActive,
                    UpdatedDate = s.UpdatedDate,
                    UpdatedBy = s.UpdatedBy,
                    PatientCount = _context.Patients.Count(p => p.Suburb == s.SuburbName && p.City == s.City.CityName && p.Province == s.City.Province.ProvinceName)
                })
                .ToListAsync();

            return View(suburbs);
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var model = new SuburbViewModel
            {
                IsActive = true
            };
            await PopulateCitiesAsync(model.CityId, model.ProvinceId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SuburbViewModel model)
        {
            await ValidateCityAsync(model);
            ModelState.Remove("CityName");
            ModelState.Remove("ProvinceName");
            ModelState.Remove("Status");

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var existing = await _context.Suburbs
                    .FirstOrDefaultAsync(s => s.SuburbName.Trim().ToUpper() == model.SuburbName.ToUpper() && s.CityId == model.CityId);

                if (existing != null)
                {
                    ModelState.AddModelError("SuburbName", "This suburb already exists in this city. If inactive, restore it from the inactive records.");
                    return View(model);
                }

                var suburb = new Suburb
                {
                    SuburbName = model.SuburbName,
                    PostalCode = model.PostalCode,
                    CityId = model.CityId,
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = GetCurrentUser()
                };

                foreach (var code in LocationPostalCodes.Parse(model.PostalCodesText))
                    suburb.PostalCodes.Add(new SuburbPostalCode { Code = code, Kind = "Street" });
                _context.Suburbs.Add(suburb);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Suburb '{model.SuburbName}' created successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating suburb");
                ModelState.AddModelError("", "The suburb could not be saved. Check whether it already exists in this city, including the inactive records.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var suburb = await _context.Suburbs.Include(s => s.PostalCodes).Include(s => s.City).ThenInclude(c => c.Province)
                .FirstOrDefaultAsync(s => s.SuburbId == id);
            if (suburb == null) return NotFound();

            var model = new SuburbViewModel
            {
                SuburbId = suburb.SuburbId,
                SuburbName = suburb.SuburbName,
                PostalCode = suburb.PostalCode,
                PostalCodesText = string.Join(", ", LocationPostalCodes.AllCodes(suburb)),
                ProvinceId = suburb.City.ProvinceId,
                CityId = suburb.CityId,
                IsActive = suburb.IsActive
            };

            await PopulateCitiesAsync(model.CityId, model.ProvinceId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(SuburbViewModel model)
        {
            await ValidateCityAsync(model);
            ModelState.Remove("CityName");
            ModelState.Remove("ProvinceName");
            ModelState.Remove("Status");
            ModelState.Remove("StatusColor");
            ModelState.Remove("PatientCount");

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var suburb = await _context.Suburbs.Include(s => s.PostalCodes).Include(s => s.City).ThenInclude(c => c.Province)
                    .FirstOrDefaultAsync(s => s.SuburbId == model.SuburbId);
                if (suburb == null) return NotFound();

                var existing = await _context.Suburbs
                    .FirstOrDefaultAsync(s => s.SuburbName.Trim().ToUpper() == model.SuburbName.ToUpper() &&
                                              s.CityId == model.CityId &&
                                              s.SuburbId != model.SuburbId);

                if (existing != null)
                {
                    ModelState.AddModelError("SuburbName", "This suburb already exists in this city. If inactive, restore it from the inactive records.");
                    return View(model);
                }

                if ((suburb.SuburbName != model.SuburbName || suburb.CityId != model.CityId)
                    && await _context.Patients.AnyAsync(p => p.Suburb == suburb.SuburbName && p.City == suburb.City.CityName && p.Province == suburb.City.Province.ProvinceName))
                {
                    ModelState.AddModelError("", "This location is used by patients. Add a new location instead of changing its address.");
                    return View(model);
                }
                var newStreet = LocationPostalCodes.Parse(model.PostalCodesText).ToHashSet();
                var removedStreet = LocationPostalCodes.AllCodes(suburb).Where(c => !newStreet.Contains(c)).ToArray();
                if (removedStreet.Length > 0 && await _context.Patients.AnyAsync(p =>
                    p.City == suburb.City.CityName && p.Province == suburb.City.Province.ProvinceName
                    && p.Suburb == suburb.SuburbName && removedStreet.Contains(p.PostalCode!)))
                {
                    ModelState.AddModelError("PostalCodesText", "A postal code is used by a patient and cannot be removed.");
                    return View(model);
                }
                // Existing kind values are retained internally; the interface presents one code list.
                // Keep at most one stored row per code without deleting and recreating retained rows.
                var retained = new HashSet<string>();
                foreach (var oldCode in suburb.PostalCodes.ToList())
                    if (!newStreet.Contains(oldCode.Code) || !retained.Add(oldCode.Code))
                        _context.SuburbPostalCodes.Remove(oldCode);
                foreach (var code in newStreet)
                    if (!retained.Contains(code))
                        suburb.PostalCodes.Add(new SuburbPostalCode { Code = code, Kind = "Street" });
                // Retain the existing compatibility code when it still belongs to this suburb.
                model.PostalCode = newStreet.Contains(suburb.PostalCode) ? suburb.PostalCode : newStreet.OrderBy(c => c).First();
                suburb.CityId = model.CityId;
                suburb.SuburbName = model.SuburbName;
                suburb.PostalCode = model.PostalCode;
                // Preserve status; use Delete or Restore to change it.
                suburb.UpdatedDate = DateTime.Now;
                suburb.UpdatedBy = GetCurrentUser();

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Suburb '{model.SuburbName}' updated successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating suburb");
                ModelState.AddModelError("", "The suburb could not be updated. Check for a duplicate name in this city and try again.");
                return View(model);
            }
        }

        // ============================================
        // DELETE - Soft delete (IsActive = false)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var suburb = await _context.Suburbs.Include(s => s.PostalCodes).Include(s => s.City).ThenInclude(c => c.Province)
                .FirstOrDefaultAsync(s => s.SuburbId == id);
            if (suburb == null) return NotFound();

            // Existing patient addresses are retained when this suburb is deactivated.
            // Soft delete — flip the flag instead of removing
            suburb.IsActive = false;
            suburb.UpdatedDate = DateTime.Now;
            suburb.UpdatedBy = GetCurrentUser();

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Suburb '{suburb.SuburbName}' deactivated by {GetCurrentUser()}");
            TempData["SuccessMessage"] = $"Suburb '{suburb.SuburbName}' deactivated. Existing patient addresses are retained.";
            return RedirectToAction(nameof(Index));
        }

        // ============================================
        // DELETED SUBURBS - View Recycle Bin
        // ============================================
        [HttpGet]
        public async Task<IActionResult> DeletedSuburbs()
        {
            var suburbs = await _context.Suburbs
                .Include(s => s.City)
                .ThenInclude(c => c.Province)
                .Where(s => !s.IsActive)   //  Only soft-deleted
                .OrderBy(s => s.SuburbName)
                .Select(s => new SuburbViewModel
                {
                    SuburbId = s.SuburbId,
                    SuburbName = s.SuburbName,
                    PostalCode = s.PostalCode,
                    PostalCodes = s.PostalCodes.Select(p => p.Code).ToList(),
                    ProvinceId = s.City.ProvinceId,
                    CityId = s.CityId,
                    CityName = s.City.CityName,
                    ProvinceName = s.City.Province.ProvinceName,
                    IsActive = s.IsActive,
                    UpdatedDate = s.UpdatedDate,
                    UpdatedBy = s.UpdatedBy,
                    PatientCount = _context.Patients.Count(p => p.Suburb == s.SuburbName && p.City == s.City.CityName && p.Province == s.City.Province.ProvinceName)
                })
                .ToListAsync();

            return View(suburbs);
        }

        // ============================================
        // RESTORE SUBURB - Flip flag back
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreSuburb(int id)
        {
            var suburb = await _context.Suburbs.Include(s => s.PostalCodes).Include(s => s.City).ThenInclude(c => c.Province)
                .FirstOrDefaultAsync(s => s.SuburbId == id);
            if (suburb == null) return NotFound();

            if (!suburb.City.IsActive || !suburb.City.Province.IsActive)
            {
                TempData["ErrorMessage"] = "Reactivate the province and city before reactivating this suburb.";
                return RedirectToAction(nameof(DeletedSuburbs));
            }

            suburb.IsActive = true;
            suburb.UpdatedDate = DateTime.Now;
            suburb.UpdatedBy = GetCurrentUser();

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Suburb '{suburb.SuburbName}' restored by {GetCurrentUser()}");
            TempData["SuccessMessage"] = $"Suburb '{suburb.SuburbName}' reactivated successfully!";
            return RedirectToAction(nameof(DeletedSuburbs));
        }

        // ============================================
        // AJAX HELPERS
        // ============================================

    }
}