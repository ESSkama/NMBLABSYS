using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
namespace NMHL.Controllers;

[Authorize(Roles = "Doctor,Technician,Manager")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ProfileEditorController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _users;
    private readonly SignInManager<IdentityUser> _signIn;
    public ProfileEditorController(ApplicationDbContext context, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn)
    { _context = context; _users = users; _signIn = signIn; }

    private async Task<(Doctor? doctor, Technician? technician)> Records(IdentityUser user)
    {
        Doctor? doctor = null; Technician? technician = null;
        if (User.IsInRole("Doctor"))
            doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.IdentityUserId == user.Id && d.IsActive);
        else if (User.IsInRole("Technician"))
            technician = await _context.Technicians.FirstOrDefaultAsync(t => t.IdentityUserId == user.Id && t.IsActive);
        return (doctor, technician);
    }
    private void Configure(EditableStaffProfileViewModel model)
    {
        model.ShowHpcsa = User.IsInRole("Doctor");
        // The HPCSA number is shown to doctors but can only be set by a manager.
        model.HpcsaReadOnly = model.ShowHpcsa;
        model.ShowEmployee = !model.ShowHpcsa && User.IsInRole("Technician");
        model.ShowName = model.ShowHpcsa || model.ShowEmployee;
        model.DashboardController = model.ShowHpcsa ? "Doctor" : model.ShowEmployee ? "Technician" : "Manager";
    }
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        var (doctor, technician) = await Records(user);
        if ((User.IsInRole("Doctor") && doctor == null) ||
            (!User.IsInRole("Doctor") && User.IsInRole("Technician") && technician == null)) return NotFound();
        if (doctor?.MustChangePassword == true || technician?.MustChangePassword == true)
            return RedirectToAction("FirstLoginChangePassword", "Account");
        var model = new EditableStaffProfileViewModel
        {
            FirstName = doctor?.FirstName ?? technician?.FirstName,
            LastName = doctor?.LastName ?? technician?.LastName,
            Email = user.Email ?? "",
            PhoneNumber = doctor?.PhoneNumber ?? technician?.ContactNumber ?? user.PhoneNumber ?? "",
            HPCSANumber = doctor?.HPCSANumber,
            EmployeeNumber = technician?.EmployeeNumber
        };
        Configure(model); return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(EditableStaffProfileViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        var (doctor, technician) = await Records(user);
        Configure(model);
        if ((model.ShowHpcsa && doctor == null) || (model.ShowEmployee && technician == null)) return NotFound();
        if (doctor?.MustChangePassword == true || technician?.MustChangePassword == true)
            return RedirectToAction("FirstLoginChangePassword", "Account");

        // HPCSA number is read-only for doctors: whatever was posted is discarded
        // and the stored value is used, so it can't be changed by editing the form.
        if (doctor != null)
        {
            model.HPCSANumber = doctor.HPCSANumber;
            ModelState.Remove(nameof(model.HPCSANumber));
        }

        if (!model.ShowName) { ModelState.Remove(nameof(model.FirstName)); ModelState.Remove(nameof(model.LastName)); }
        if (!model.ShowHpcsa) ModelState.Remove(nameof(model.HPCSANumber));
        if (!model.ShowEmployee) ModelState.Remove(nameof(model.EmployeeNumber));
        if (model.ShowName)
        {
            if (string.IsNullOrWhiteSpace(model.FirstName)) ModelState.AddModelError(nameof(model.FirstName), "First name is required.");
            if (string.IsNullOrWhiteSpace(model.LastName)) ModelState.AddModelError(nameof(model.LastName), "Last name is required.");
        }
        if (model.ShowEmployee && string.IsNullOrWhiteSpace(model.EmployeeNumber)) ModelState.AddModelError(nameof(model.EmployeeNumber), "Employee number is required.");
        model.Email = (model.Email ?? "").Trim();
        var existing = await _users.FindByEmailAsync(model.Email);
        if (existing != null && existing.Id != user.Id) ModelState.AddModelError(nameof(model.Email), "This email is already registered.");
        if (technician != null && await _context.Technicians.AnyAsync(t => t.TechnicianId != technician.TechnicianId && t.EmployeeNumber == model.EmployeeNumber))
            ModelState.AddModelError(nameof(model.EmployeeNumber), "This employee number is already registered.");
        if (!ModelState.IsValid) return View("Index", model);

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var emailChanged = !string.Equals(user.Email, model.Email, StringComparison.OrdinalIgnoreCase);
        var phoneChanged = user.PhoneNumber != model.PhoneNumber;
        user.Email = model.Email; user.UserName = model.Email; user.PhoneNumber = model.PhoneNumber;
        if (emailChanged) user.EmailConfirmed = false;
        if (phoneChanged) user.PhoneNumberConfirmed = false;
        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return View("Index", model);
        }
        if (doctor != null)
        {
            // HPCSANumber is intentionally not updated here.
            doctor.FirstName = model.FirstName!.Trim(); doctor.LastName = model.LastName!.Trim();
            doctor.Email = model.Email; doctor.PhoneNumber = model.PhoneNumber;
        }
        if (technician != null)
        {
            technician.FirstName = model.FirstName!.Trim(); technician.LastName = model.LastName!.Trim();
            technician.EmployeeNumber = model.EmployeeNumber!.Trim(); technician.Email = model.Email; technician.ContactNumber = model.PhoneNumber;
        }
        await _context.SaveChangesAsync(); await transaction.CommitAsync();
        await _signIn.RefreshSignInAsync(user);
        TempData["SuccessMessage"] = "Profile updated successfully.";
        return RedirectToAction(nameof(Index));
    }
}