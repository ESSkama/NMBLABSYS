using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Models;

namespace NMHL.Controllers;

// Compiles as one ConsentController with the pre-existing selective test-consent actions.
public partial class ConsentController
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DecideMedicalHistoryConsent(int doctorId, string decision)
    {
        var patient = await PatientAsync();
        if (patient == null) return Forbid();
        if (decision is not ("Grant" or "Decline" or "Revoke")) return BadRequest();
        var consent = await _context.MedicalHistoryConsents
            .Include(c => c.Doctor)
            .FirstOrDefaultAsync(c => c.PatientId == patient.PatientId && c.DoctorId == doctorId);
        if (consent == null) return NotFound();
        if (decision == "Revoke" && consent.Status != "Granted") return BadRequest();
        if (decision is "Grant" or "Decline" && consent.Status != "Pending") return BadRequest();
        if (decision == "Grant" && !consent.Doctor.IsActive) return BadRequest();

        consent.Status = decision switch
        {
            "Grant" => "Granted",
            "Decline" => "Declined",
            _ => "Revoked"
        };
        consent.DecidedUtc = DateTime.UtcNow;
        if (decision == "Revoke") consent.RevokedUtc = DateTime.UtcNow;
        var pending = await _context.Notifications.Where(n =>
            n.PatientId == patient.PatientId && n.DoctorId == doctorId &&
            n.NotificationType == "MedicalHistoryConsentRequest" && n.Status == "Pending").ToListAsync();
        foreach (var n in pending) n.Status = consent.Status;
        _context.ConsentLogs.Add(new ConsentLog
        {
            PatientId = patient.PatientId,
            DoctorId = doctorId,
            Action = "MedicalHistory" + consent.Status,
            ActionDate = DateTime.Now,
            PerformedBy = User.Identity?.Name ?? "Patient",
            Details = "Patient explicitly " + consent.Status.ToLowerInvariant() +
                " access to previous medical history.",
            SharedTestDetails = "No test-result permissions changed"
        });
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = "Medical-history access " + consent.Status.ToLowerInvariant() + ".";
        return RedirectToAction(nameof(Index));
    }
}
