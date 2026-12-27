using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;

namespace NMHL.Controllers;
[Authorize(Roles = "Doctor,Patient")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AppointmentsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailService _email;
    private readonly ILogger<AppointmentsController> _logger;
    public AppointmentsController(ApplicationDbContext context, IEmailService email, ILogger<AppointmentsController> logger)
    { _context = context; _email = email; _logger = logger; }
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var mustChange = (User.IsInRole("Patient") && await _context.Patients.AnyAsync(p => p.IdentityUserId == UserId && p.MustChangePassword))
            || (User.IsInRole("Doctor") && await _context.Doctors.AnyAsync(d => d.IdentityUserId == UserId && d.MustChangePassword));
        if (mustChange) { context.Result = new RedirectToActionResult("FirstLoginChangePassword", "Account", null); return; }
        await next();
    }
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    private IQueryable<ConsultationRequest> Visible() => _context.ConsultationRequests
        .Where(a => a.DoctorId == a.TestRequest.DoctorId)
        .Where(a => (User.IsInRole("Doctor") && a.Doctor.IdentityUserId == UserId && a.Doctor.IsActive)
            || (User.IsInRole("Patient") && a.TestRequest.Patient.IdentityUserId == UserId));

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await Visible().AsNoTracking().Include(a => a.Doctor)
            .Include(a => a.TestRequest).ThenInclude(r => r.Patient)
            .Include(a => a.Options).OrderByDescending(a => a.CreatedUtc).ToListAsync());
    }

    private Task<TestRequest?> OwnedRequest(int id) => _context.TestRequests
        .Include(r => r.Patient).Include(r => r.Doctor)
        .FirstOrDefaultAsync(r => r.TestRequestId == id && r.Doctor.IdentityUserId == UserId && r.Doctor.IsActive);

    [HttpGet, Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Create(int id)
    {
        var request = await OwnedRequest(id);
        if (request == null) return NotFound();
        if (request.Status == TestRequestStatus.Cancelled) return BadRequest("This test request was cancelled.");
        return View(new OfferConsultationViewModel
        {
            TestRequestId = id,
            PatientName = request.Patient.FirstName + " " + request.Patient.LastName,
            RequestNumber = request.RequestNumber
        });
    }

    [HttpPost, Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OfferConsultationViewModel model)
    {
        var request = await OwnedRequest(model.TestRequestId);
        if (request == null) return NotFound();
        model.PatientName = request.Patient.FirstName + " " + request.Patient.LastName;
        model.RequestNumber = request.RequestNumber;
        if (request.Status == TestRequestStatus.Cancelled)
            ModelState.AddModelError("", "This test request was cancelled.");
        var proposed = model.ProposedDates ?? new List<DateTime?>();
        if (proposed.Count > 3) ModelState.AddModelError("", "Offer up to three appointment options.");
        var dates = new List<DateTime>();
        foreach (var value in proposed.Where(d => d.HasValue))
        {
            try { dates.Add(ConsultationTime.ToUtc(value!.Value)); }
            catch (ArgumentException) { ModelState.AddModelError("", "Enter a valid appointment date and time."); }
        }
        if (dates.Count == 0 || dates.Any(d => d <= DateTime.UtcNow) || dates.Distinct().Count() != dates.Count)
            ModelState.AddModelError("", "Offer at least one future appointment, with no duplicate dates and times.");
        if (await _context.ConsultationRequests.AnyAsync(a => a.TestRequestId == request.TestRequestId && a.Status == ConsultationStatus.Pending))
            ModelState.AddModelError("", "This request already has a pending appointment offer. Cancel it before offering new dates.");
        if (await _context.ConsultationRequests.AnyAsync(a => a.DoctorId == request.DoctorId && a.ConfirmedStartUtc != null && dates.Contains(a.ConfirmedStartUtc.Value)))
            ModelState.AddModelError("", "One of those times is already booked. Choose another time.");
        if (!ModelState.IsValid) return View(model);
        var appointment = new ConsultationRequest
        {
            TestRequestId = request.TestRequestId,
            DoctorId = request.DoctorId,
            PatientMessage = model.PatientMessage.Trim(),
            CreatedUtc = DateTime.UtcNow,
            Status = ConsultationStatus.Pending,
            Options = dates.OrderBy(d => d).Select(d => new ConsultationOption { StartUtc = d }).ToList()
        };
        _context.ConsultationRequests.Add(appointment);
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("", "The appointment offer could not be saved. Refresh and try again.");
            return View(model);
        }
        TempData["SuccessMessage"] = "Appointment options sent. Results have not been released by this action.";
        await Notify(request.Patient.Email, "Appointment options available", "Your doctor has offered dates to discuss your tests. Sign in and open Appointments to select an option.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize(Roles = "Patient"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(int id, int optionId)
    {
        var appointment = await _context.ConsultationRequests.Include(a => a.Options).Include(a => a.Doctor)
            .Include(a => a.TestRequest).ThenInclude(r => r.Patient)
            .FirstOrDefaultAsync(a => a.ConsultationRequestId == id && a.TestRequest.Patient.IdentityUserId == UserId
                && a.DoctorId == a.TestRequest.DoctorId);
        if (appointment == null) return NotFound();
        var option = appointment.Options.FirstOrDefault(o => o.ConsultationOptionId == optionId);
        if (appointment.Status != ConsultationStatus.Pending || option == null || option.StartUtc <= DateTime.UtcNow
            || !appointment.Doctor.IsActive || appointment.TestRequest.Status == TestRequestStatus.Cancelled)
        { TempData["ErrorMessage"] = "Select an available future option from this appointment offer."; return RedirectToAction(nameof(Index)); }
        if (await _context.ConsultationRequests.AnyAsync(a => a.DoctorId == appointment.DoctorId && a.ConfirmedStartUtc == option.StartUtc))
        { TempData["ErrorMessage"] = "That time has been booked. Choose another option or contact your doctor."; return RedirectToAction(nameof(Index)); }
        appointment.Status = ConsultationStatus.Confirmed;
        appointment.SelectedOptionId = optionId;
        appointment.ConfirmedStartUtc = option.StartUtc;
        appointment.RespondedUtc = DateTime.UtcNow;
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateException) { TempData["ErrorMessage"] = "The offer changed or the time was booked. Refresh and choose an available option."; return RedirectToAction(nameof(Index)); }
        TempData["SuccessMessage"] = "Appointment confirmed for " + ConsultationTime.Display(option.StartUtc) + ".";
        await Notify(appointment.Doctor.Email, "Patient appointment confirmed", "Your patient selected " + ConsultationTime.Display(option.StartUtc) + ". Sign in to view the appointment.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize(Roles = "Patient"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(int id) => await CancelForUser(id, true);
    [HttpPost, Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id) => await CancelForUser(id, false);

    private async Task<IActionResult> CancelForUser(int id, bool patient)
    {
        var appointment = await _context.ConsultationRequests.Include(a => a.Doctor)
            .Include(a => a.TestRequest).ThenInclude(r => r.Patient)
            .FirstOrDefaultAsync(a => a.ConsultationRequestId == id && a.DoctorId == a.TestRequest.DoctorId
                && (patient ? a.TestRequest.Patient.IdentityUserId == UserId : a.Doctor.IdentityUserId == UserId && a.Doctor.IsActive));
        if (appointment == null) return NotFound();
        if (appointment.Status == ConsultationStatus.Cancelled) return RedirectToAction(nameof(Index));
        appointment.Status = ConsultationStatus.Cancelled;
        appointment.ConfirmedStartUtc = null;
        appointment.RespondedUtc = DateTime.UtcNow;
        try { await _context.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { TempData["ErrorMessage"] = "The appointment changed. Refresh and try again."; return RedirectToAction(nameof(Index)); }
        TempData["SuccessMessage"] = patient ? "Your doctor has been notified. Ask for different dates if none suit you." : "Appointment offer cancelled.";
        await Notify(patient ? appointment.Doctor.Email : appointment.TestRequest.Patient.Email,
            "Appointment update", patient ? "The patient declined or cancelled this appointment. Sign in to review and offer different dates." : "Your doctor cancelled an appointment offer. Sign in to view your appointments.");
        return RedirectToAction(nameof(Index));
    }

    private async Task Notify(string email, string subject, string message)
    {
        try { await _email.SendEmailAsync(email, subject, "<p>" + System.Net.WebUtility.HtmlEncode(message) + "</p>"); }
        catch (Exception ex) { _logger.LogError(ex, "Appointment notification failed"); TempData["ErrorMessage"] = "The appointment change was saved, but its email could not be sent. It is visible on the Appointments page."; }
    }
}
