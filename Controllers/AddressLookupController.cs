using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Services;

namespace NMHL.Controllers
{
    // Public catalogue data used by registration as well as signed-in forms.
    [AllowAnonymous]
    public class AddressLookupController : Controller
    {
        private readonly ApplicationDbContext _context;
        public AddressLookupController(ApplicationDbContext context) => _context = context;

        [HttpGet]
        public async Task<IActionResult> Cities(int provinceId)
        {
            return Json(await _context.Cities.AsNoTracking()
                .Where(c => c.ProvinceId == provinceId && c.IsActive && c.Province.IsActive)
                .OrderBy(c => c.CityName)
                .Select(c => new { id = c.CityId, name = c.CityName }).ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> Suburbs(int provinceId, int cityId)
        {
            var suburbs = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes)
                .Where(s => s.CityId == cityId && s.City.ProvinceId == provinceId
                    && s.IsActive && s.City.IsActive && s.City.Province.IsActive)
                .OrderBy(s => s.SuburbName).ToListAsync();
            return Json(suburbs.Select(s => new {
                id = s.SuburbId, name = s.SuburbName, postalCodes = LocationPostalCodes.AllCodes(s)
            }));
        }
    }
}
