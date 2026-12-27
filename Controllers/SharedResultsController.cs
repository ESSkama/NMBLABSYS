using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
namespace NMHL.Controllers;
[Authorize(Roles = "Doctor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SharedResultsController : Controller
{
    private readonly ApplicationDbContext _context; private readonly UserManager<IdentityUser> _users;
    public SharedResultsController(ApplicationDbContext context, UserManager<IdentityUser> users) { _context = context; _users = users; }
    public async Task<IActionResult> Index()
    {
        var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.IdentityUserId == _users.GetUserId(User) && d.IsActive);
        if (doctor == null) return Forbid();
        var rows = await _context.TestRequestAccesses.AsNoTracking()
            .Where(a => a.DoctorId == doctor.DoctorId && a.Status == AccessStatus.Active && a.TestRequestDetailId != null
                && a.PatientId == a.TestRequest.PatientId && a.TestRequestDetail!.TestRequestId == a.TestRequestId
                && a.TestRequestDetail.ReleasedToPatient && a.TestRequestDetail.VerificationStatus == VerificationStatus.Verified
                && a.TestRequestDetail.TestRequestDetailStatus == TestRequestDetailStatus.Completed)
            .Include(a => a.Patient).Include(a => a.TestRequestDetail!).ThenInclude(d => d.TestType)
            .OrderBy(a => a.Patient.LastName).ThenBy(a => a.TestRequestDetail!.TestType.TestName).ToListAsync();
        return View(rows);
    }
}
