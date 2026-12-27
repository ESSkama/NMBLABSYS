using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace NMHL.Controllers;

public partial class DoctorController
{
    // =========================================================
    // REGENERATE PATIENT TEMPORARY PASSWORD
    // Only the doctor who created the patient's account may do this,
    // and only while the patient is still on a temporary password
    // (MustChangePassword). Once the patient has set their own
    // password a doctor can no longer overwrite it.
    // =========================================================
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegeneratePatientPassword(int patientId)
    {
        var doctor = await GetCurrentDoctorAsync();
        if (doctor == null) return Forbid();

        var patient = await _context.Patients
            .FirstOrDefaultAsync(p => p.PatientId == patientId);
        if (patient == null) return NotFound();

        if (patient.CreatedByDoctorId != doctor.DoctorId)
            return NotFound();

        if (!patient.MustChangePassword)
        {
            TempData["WarningMessage"] =
                "This patient has already set their own password, so it " +
                "can't be regenerated. Ask the patient to use \"Forgot password\".";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        var identityUser = string.IsNullOrWhiteSpace(patient.IdentityUserId)
            ? null
            : await _userManager.FindByIdAsync(patient.IdentityUserId);
        if (identityUser == null)
        {
            TempData["WarningMessage"] =
                "This patient doesn't have a login account to reset.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        var temporaryPassword = GenerateTemporaryPassword();

        var token = await _userManager.GeneratePasswordResetTokenAsync(identityUser);
        var result = await _userManager.ResetPasswordAsync(
            identityUser, token, temporaryPassword);

        if (!result.Succeeded)
        {
            TempData["WarningMessage"] =
                "The temporary password could not be regenerated. Please try again.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // Clear any lockout caused by failed attempts with the old password.
        await _userManager.SetLockoutEndDateAsync(identityUser, null);
        await _userManager.ResetAccessFailedCountAsync(identityUser);

        patient.MustChangePassword = true;
        await _context.SaveChangesAsync();

        try
        {
            await _emailService.SendPatientAccountCreatedEmailAsync(
                patient.Email,
                patient.FirstName,
                patient.LastName,
                temporaryPassword);

            TempData["SuccessMessage"] =
                $"A new temporary password was emailed to {patient.FirstName} {patient.LastName}.";
        }
        catch
        {
            // The old password no longer works, so make that clear.
            TempData["WarningMessage"] =
                "The password was regenerated but the email could not be sent. " +
                "Use Regenerate again to retry sending it.";
        }

        return RedirectToAction(nameof(PatientDetails), new { id = patientId });
    }
}