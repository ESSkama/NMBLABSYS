using NMHL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;
using System.Collections.Concurrent;
using System.Security.Claims;

namespace NMHL.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IEmailService _emailService;
        private readonly ILogger<AccountController> _logger;
        private readonly ApplicationDbContext _context;

        // ── Simple in-memory throttle for password reset requests ──
        // key: email (lowercased), value: last request UTC + count
        private static readonly ConcurrentDictionary<string, (DateTime LastSent, int Count)> _resetThrottle
            = new();

        private static readonly TimeSpan ResetCooldown = TimeSpan.FromSeconds(60);

        public AccountController(
            UserManager<IdentityUser> userManager,
            SignInManager<IdentityUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            IEmailService emailService,
            ILogger<AccountController> logger,
            ApplicationDbContext context)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _emailService = emailService;
            _logger = logger;
            _context = context;
        }

        [Authorize(Roles = "Doctor")]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();
            if (await UserMustChangePassword(user))
                return RedirectToAction(nameof(FirstLoginChangePassword));
            var doctor = await _context.Doctors.AsNoTracking()
                .FirstOrDefaultAsync(d => d.IdentityUserId == user.Id && d.IsActive);
            if (doctor == null) return NotFound();
            return View(doctor);
        }

        // ============================================
        // LOGIN
        // ============================================
        [HttpGet]
        public IActionResult Login(string returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (TempData.ContainsKey("SuccessMessage"))
            {
                TempData.Remove("SuccessMessage");
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
    LoginViewModel model,
    string returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
                return View(model);

            var result = await _signInManager.PasswordSignInAsync(
                model.Email,
                model.Password,
                model.RememberMe,
                lockoutOnFailure: true);

            if (result.IsLockedOut)
                return RedirectToAction(nameof(Lockout));

            if (!result.Succeeded)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Invalid login attempt.");

                return View(model);
            }

            var user =
                await _userManager.FindByEmailAsync(model.Email);

            if (user == null)
            {
                await _signInManager.SignOutAsync();

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to locate the user account.");

                return View(model);
            }

            var roles =
                await _userManager.GetRolesAsync(user);

            _logger.LogInformation(
                "User {Email} logged in. Roles: {Roles}",
                model.Email,
                string.Join(", ", roles));

            if (await UserMustChangePassword(user))
            {
                _logger.LogInformation(
                    "User {Email} must change password on first login.",
                    model.Email);

                return RedirectToAction(
                    nameof(FirstLoginChangePassword));
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) &&
                Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return await RedirectToRoleDashboardAsync(user);
        }

        private async Task<bool> UserMustChangePassword(IdentityUser user)
        {
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.IdentityUserId == user.Id);
            if (patient != null) return patient.MustChangePassword;

            var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.IdentityUserId == user.Id);
            if (doctor != null) return doctor.MustChangePassword;

            var technician = await _context.Technicians.FirstOrDefaultAsync(t => t.IdentityUserId == user.Id);
            if (technician != null) return technician.MustChangePassword;

            return false;
        }

        // ============================================
        // FIRST LOGIN CHANGE PASSWORD
        // ============================================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> FirstLoginChangePassword()
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
                return RedirectToAction(nameof(Login));

            // ADDED:
            // Do not leave the forced-change page accessible once the flag
            // has already been cleared.
            if (!await UserMustChangePassword(user))
                return await RedirectToRoleDashboardAsync(user);

            var model = new FirstLoginChangePasswordViewModel
            {
                Email = user.Email
            };

            return View(model);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FirstLoginChangePassword(
            FirstLoginChangePasswordViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
                return RedirectToAction(nameof(Login));

            // Keep the email display populated if validation fails.
            model.Email = user.Email;

            // ADDED:
            // If the first-login flag is already false, there is nothing left
            // to force. Send the user to the correct subsystem.
            if (!await UserMustChangePassword(user))
                return await RedirectToRoleDashboardAsync(user);

            if (!ModelState.IsValid)
                return View(model);

            var isPasswordValid =
                await _userManager.CheckPasswordAsync(
                    user,
                    model.CurrentPassword);

            if (!isPasswordValid)
            {
                ModelState.AddModelError(
                    nameof(model.CurrentPassword),
                    "Current password is incorrect.");

                return View(model);
            }

            // Prevent the new password from matching the temporary/current one.
            if (await _userManager.CheckPasswordAsync(
                    user,
                    model.NewPassword))
            {
                ModelState.AddModelError(
                    nameof(model.NewPassword),
                    "Your new password must be different from your current password.");

                return View(model);
            }

            var result =
                await _userManager.ChangePasswordAsync(
                    user,
                    model.CurrentPassword,
                    model.NewPassword);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(
                        string.Empty,
                        error.Description);

                return View(model);
            }

            // IMPORTANT:
            // Only clear MustChangePassword AFTER Identity confirms that the
            // password was successfully changed.
            await SetMustChangePasswordFlag(
                user.Id,
                false);

            await _signInManager.RefreshSignInAsync(user);

            _logger.LogInformation(
                "User {Email} changed password on first login.",
                user.Email);

            try
            {
                await _emailService.SendEmailAsync(
                    user.Email,
                    "Password Changed Successfully",
                    "<h2>Password Changed</h2><p>Your password has been changed successfully. You can now access all features of the NMHL Medical System.</p>");
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Password-changed email failed for {Email}",
                    user.Email);
            }

            // Force a fresh login using the new password.
            await _signInManager.SignOutAsync();

            TempData["SuccessMessage"] =
                "Your password has been changed successfully. Please log in using your new password.";

            return RedirectToAction(nameof(Login));
        }

        private async Task SetMustChangePasswordFlag(string identityUserId, bool mustChange)
        {
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.IdentityUserId == identityUserId);
            if (patient != null)
            {
                patient.MustChangePassword = mustChange;
                await _context.SaveChangesAsync();
                return;
            }

            var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.IdentityUserId == identityUserId);
            if (doctor != null)
            {
                doctor.MustChangePassword = mustChange;
                await _context.SaveChangesAsync();
                return;
            }

            var technician = await _context.Technicians.FirstOrDefaultAsync(t => t.IdentityUserId == identityUserId);
            if (technician != null)
            {
                technician.MustChangePassword = mustChange;
                await _context.SaveChangesAsync();
                return;
            }
        }

        // ============================================
        // PATIENT REGISTRATION
        // ============================================
        private async Task PopulateRegistrationLocationsAsync(PatientRegisterViewModel model)
        {
            ViewBag.Provinces = new SelectList(await _context.Provinces.AsNoTracking()
                .Where(p => p.IsActive).OrderBy(p => p.ProvinceName).ToListAsync(),
                "ProvinceId", "ProvinceName", model.ProvinceId);
            var cities = await _context.Cities.AsNoTracking().Include(c => c.Province)
                .Where(c => c.IsActive && c.Province.IsActive && c.ProvinceId == model.ProvinceId)
                .OrderBy(c => c.CityName).ToListAsync();
            ViewBag.Cities = new SelectList(cities, "CityId", "CityName", model.CityId);
            var suburbs = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes)
                .Where(x => x.IsActive && x.CityId == model.CityId && x.City.IsActive
                    && x.City.Province.IsActive && x.City.ProvinceId == model.ProvinceId)
                .OrderBy(x => x.SuburbName).ToListAsync();
            ViewBag.Suburbs = new SelectList(suburbs, "SuburbId", "SuburbName", model.SuburbId);
            ViewBag.PostalCodes = new SelectList(LocationPostalCodes.AllCodes(
                suburbs.FirstOrDefault(s => s.SuburbId == model.SuburbId)), model.PostalCode);
            model.CityName = cities.FirstOrDefault(c => c.CityId == model.CityId)?.CityName ?? "";
            model.ProvinceName = cities.FirstOrDefault(c => c.CityId == model.CityId)?.Province.ProvinceName ?? "";
        }



        [HttpGet]
        public async Task<IActionResult> Register()
        {
            var model = new PatientRegisterViewModel();
            await PopulateRegistrationLocationsAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(PatientRegisterViewModel model)
        {
            // Display values and postal codes come from stored locations, never from the submitted form.
            ModelState.Remove(nameof(model.CityName));
            ModelState.Remove(nameof(model.ProvinceName));
            ModelState.Remove(nameof(model.PostalCode));
            await PopulateRegistrationLocationsAsync(model);
            if (!await _context.Provinces.AnyAsync(p => p.ProvinceId == model.ProvinceId && p.IsActive))
                ModelState.AddModelError("ProvinceId", "Please select an active province.");
            var city = await _context.Cities.AsNoTracking().Include(c => c.Province).FirstOrDefaultAsync(c => c.CityId == model.CityId
                && c.IsActive && c.Province.IsActive && c.ProvinceId == model.ProvinceId);
            if (city == null) ModelState.AddModelError("CityId", "Please select an active city or town.");
            var suburb = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes).FirstOrDefaultAsync(x => x.SuburbId == model.SuburbId
                && x.IsActive && x.CityId == model.CityId && x.City.IsActive && x.City.Province.IsActive && x.City.ProvinceId == model.ProvinceId);
            if (suburb == null) ModelState.AddModelError("SuburbId", "Please select an active suburb belonging to your city.");
            model.PostalCode = LocationPostalCodes.Select(suburb, model.PostalCode);
            if (suburb != null && string.IsNullOrEmpty(model.PostalCode))
                ModelState.AddModelError("PostalCode", "Select a postal code belonging to your suburb.");
            if (ModelState.IsValid)
            {
                if (!IsValidSouthAfricanID(model.IDNumber))
                {
                    ModelState.AddModelError("IDNumber", "Invalid South African ID number.");
                    return View(model);
                }

                try
                {
                    model.DOB = ExtractDateOfBirthFromID(model.IDNumber);
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("IDNumber", $"Unable to extract date of birth: {ex.Message}");
                    return View(model);
                }

                var existingUser = await _userManager.FindByEmailAsync(model.Email);
                if (existingUser != null)
                {
                    ModelState.AddModelError("Email", "This email is already registered.");
                    return View(model);
                }

                var existingPhone = await _context.Patients.FirstOrDefaultAsync(p => p.PhoneNumber == model.PhoneNumber);
                if (existingPhone != null)
                {
                    ModelState.AddModelError("PhoneNumber", "This phone number is already registered.");
                    return View(model);
                }
                var existingPatient = await _context.Patients.FirstOrDefaultAsync(p => p.IDNumber == model.IDNumber);
                if (existingPatient != null)
                {
                    ModelState.AddModelError("IDNumber", "A patient with this ID number already exists.");
                    return View(model);
                }

                var user = new IdentityUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    EmailConfirmed = true
                };

                // Identity and the patient use the same SQL Server context. Commit both or neither.
                await using var registrationTransaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var result = await _userManager.CreateAsync(user, model.Password);

                    if (result.Succeeded)
                    {
                        var roleResult = await _userManager.AddToRoleAsync(user, "Patient");
                        if (!roleResult.Succeeded)
                        {
                            foreach (var error in roleResult.Errors) ModelState.AddModelError("", error.Description);
                            return View(model);
                        }


                        var patient = new Patient
                        {
                            IdentityUserId = user.Id,
                            FirstName = model.FirstName,
                            LastName = model.LastName,
                            Email = model.Email,
                            IDNumber = model.IDNumber,
                            DOB = model.DOB,
                            PhoneNumber = model.PhoneNumber,
                            StreetAddress = model.AddressLine1 + (string.IsNullOrEmpty(model.AddressLine2) ? "" : ", " + model.AddressLine2),
                            Suburb = suburb!.SuburbName,
                            PostalCode = model.PostalCode,
                            City = city!.CityName,
                            Province = model.ProvinceName,
                            Country = "South Africa",
                            RegistrationDate = DateTime.Now,
                            MustChangePassword = false
                        };

                        _context.Patients.Add(patient);
                        await _context.SaveChangesAsync();
                        await registrationTransaction.CommitAsync();

                        try
                        {
                            await _emailService.SendWelcomeEmailAsync(user.Email, model.FirstName, model.LastName);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Welcome email failed for {Email}", user.Email);
                        }

                        _logger.LogInformation($"Patient {user.Email} registered successfully");
                        TempData["SuccessMessage"] = "Account created successfully! Please login with your credentials.";

                        return RedirectToAction("Login", "Account");
                    }

                    foreach (var error in result.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);
                }
                catch (DbUpdateException ex)
                {
                    await registrationTransaction.RollbackAsync();
                    _logger.LogError(ex, "Patient registration could not be saved");
                    ModelState.AddModelError("", "Registration could not be saved. Check your details and try again.");
                }
            }

            return View(model);
        }

        // ============================================
        // ADD DOCTOR
        // ============================================
        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public IActionResult AddDoctor()
        {
            return View();
        }

        [HttpPost]
        [Authorize(Policy = "ManagerOnly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddDoctor(AddDoctorViewModel model)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (ModelState.IsValid)
            {
                var existingUser = await _userManager.FindByEmailAsync(model.Email);
                if (existingUser != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "Email", message = "This email is already registered" });

                    ModelState.AddModelError("Email", "This email is already registered.");
                    return View(model);
                }

                var existingDoctor = await _context.Doctors
                    .FirstOrDefaultAsync(d => d.HPCSANumber.ToLower() == model.HPCSANumber.ToLower());
                if (existingDoctor != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "HPCSANumber", message = "A doctor with this HPCSA number already exists" });

                    ModelState.AddModelError("HPCSANumber", "A doctor with this HPCSA number already exists.");
                    return View(model);
                }
                var existingPhone = await _context.Doctors
    .FirstOrDefaultAsync(d => d.PhoneNumber == model.PhoneNumber);
                if (existingPhone != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "PhoneNumber", message = "This contact number is already registered to another doctor" });

                    ModelState.AddModelError("PhoneNumber", "This contact number is already registered."); return View(model);
                }
                var tempPassword = model.GeneratedPassword;
                if (string.IsNullOrEmpty(tempPassword))
                    tempPassword = GenerateTemporaryPassword();

                var user = new IdentityUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    EmailConfirmed = true
                };

                var result = await _userManager.CreateAsync(user, tempPassword);

                if (result.Succeeded)
                {
                    await _userManager.AddToRoleAsync(user, "Doctor");

                    var doctor = new Doctor
                    {
                        IdentityUserId = user.Id,
                        FirstName = model.FirstName,
                        LastName = model.LastName,
                        Email = model.Email,
                        HPCSANumber = model.HPCSANumber,
                        PhoneNumber = model.PhoneNumber,
                        CreatedDate = DateTime.Now,
                        CreatedBy = User.Identity.Name,
                        IsActive = true,
                        MustChangePassword = true
                    };

                    _context.Doctors.Add(doctor);
                    await _context.SaveChangesAsync();

                    _logger.LogInformation($"Doctor {user.Email} added by Manager: {User.Identity.Name}");

                    bool emailSent = true;
                    string emailError = "";

                    try
                    {
                        await _emailService.SendDoctorAccountCreatedEmailAsync(
                            user.Email,
                            model.FirstName,
                            model.LastName,
                            tempPassword,
                            model.HPCSANumber
                        );
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send doctor welcome email to {Email}", user.Email);
                    }

                    var successModel = new DoctorCreatedViewModel
                    {
                        DoctorId = doctor.DoctorId,
                        FirstName = doctor.FirstName,
                        LastName = doctor.LastName,
                        Email = doctor.Email,
                        HPCSANumber = doctor.HPCSANumber,
                        TempPassword = tempPassword,
                        EmailSent = emailSent,
                        EmailError = emailError
                    };

                    if (isAjax)
                        return PartialView("DoctorCreated", successModel);

                    return View("DoctorCreated", successModel);
                }

                foreach (var error in result.Errors)
                {
                    if (isAjax)
                        return Json(new { success = false, message = error.Description });

                    ModelState.AddModelError(string.Empty, error.Description);
                }
            }

            if (isAjax)
                return Json(new { success = false, message = "Please check the form for errors." });

            return View(model);
        }

        // ============================================
        // ADD TECHNICIAN
        // ============================================
        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public IActionResult AddTechnician()
        {
            ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
            return View();
        }

        [HttpPost]
        [Authorize(Policy = "ManagerOnly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddTechnician(AddTechnicianViewModel model)
        {
            ModelState.Remove("SelectedTestTypeIds");

            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (!ModelState.IsValid)
            {
                if (isAjax)
                {
                    var firstError = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault();
                    return Json(new { success = false, message = firstError ?? "Please check the form for errors." });
                }
                ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                return View(model);
            }

            try
            {
                var existingUser = await _userManager.FindByEmailAsync(model.Email);
                if (existingUser != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "Email", message = "This email is already registered" });

                    ModelState.AddModelError("Email", "This email is already registered.");
                    ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                    return View(model);
                }

                var existingId = await _context.Technicians
                    .FirstOrDefaultAsync(t => t.IDNumber == model.IDNumber);
                if (existingId != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "IDNumber", message = "A technician with this ID number already exists" });

                    ModelState.AddModelError("IDNumber", "A technician with this ID number already exists.");
                    ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                    return View(model);
                }
                var existingPhone = await _context.Technicians
                    .FirstOrDefaultAsync(t => t.ContactNumber == model.PhoneNumber);
                if (existingPhone != null)
                {
                    if (isAjax)
                        return Json(new { success = false, field = "PhoneNumber", message = "This contact number is already registered to another technician" });

                    ModelState.AddModelError("PhoneNumber", "This contact number is already registered to another technician.");
                    ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                    return View(model);
                }

                var tempPassword = GenerateTemporaryPassword();

                var user = new IdentityUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    EmailConfirmed = true
                };

                var result = await _userManager.CreateAsync(user, tempPassword);

                if (!result.Succeeded)
                {
                    if (isAjax)
                    {
                        var errs = string.Join(", ", result.Errors.Select(e => e.Description));
                        return Json(new { success = false, message = errs });
                    }
                    foreach (var error in result.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);

                    ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                    return View(model);
                }

                await _userManager.AddToRoleAsync(user, "Technician");

                var technician = new Technician
                {
                    IdentityUserId = user.Id,
                    FirstName = model.FirstName,
                    LastName = model.LastName,
                    Email = model.Email,
                    IDNumber = model.IDNumber,
                    EmployeeNumber = model.EmployeeNumber,
                    ContactNumber = model.PhoneNumber,
                    CreatedDate = DateTime.Now,
                    CreatedBy = User.Identity.Name,
                    IsActive = true,
                    MustChangePassword = true
                };

                _context.Technicians.Add(technician);
                await _context.SaveChangesAsync();

                if (model.SelectedTestTypeIds != null && model.SelectedTestTypeIds.Any())
                {
                    foreach (var testTypeId in model.SelectedTestTypeIds)
                    {
                        _context.TechnicianTestTypes.Add(new TechnicianTestType
                        {
                            TechnicianId = technician.TechnicianId,
                            TestTypeId = testTypeId,
                            AssignedDate = DateTime.Now
                        });
                    }
                    await _context.SaveChangesAsync();
                }

                bool emailSent = true;
                string emailError = "";

                try
                {
                    await _emailService.SendTechnicianAccountCreatedEmailAsync(
                        user.Email,
                        model.FirstName,
                        model.LastName,
                        tempPassword,
                        model.EmployeeNumber
                    );
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send technician welcome email to {Email}", user.Email);
                }

                var successModel = new TechnicianCreatedViewModel
                {
                    TechnicianId = technician.TechnicianId,
                    FirstName = technician.FirstName,
                    LastName = technician.LastName,
                    Email = technician.Email,
                    IDNumber = technician.IDNumber,
                    EmployeeNumber = technician.EmployeeNumber,
                    TempPassword = tempPassword,
                    EmailSent = emailSent,
                    EmailError = emailError
                };

                if (isAjax)
                    return PartialView("TechnicianCreated", successModel);

                return View("TechnicianCreated", successModel);
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError(dbEx, "Database error adding technician");
                if (isAjax)
                    return Json(new { success = false, message = dbEx.InnerException?.Message ?? dbEx.Message });

                ModelState.AddModelError(string.Empty, $"Database error: {dbEx.InnerException?.Message ?? dbEx.Message}");
                ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                return View(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding technician");
                if (isAjax)
                    return Json(new { success = false, message = ex.Message });

                ModelState.AddModelError(string.Empty, $"Error: {ex.Message}");
                ViewBag.TestTypes = _context.TestTypes.OrderBy(t => t.TestName).ToList();
                return View(model);
            }
        }

        // ============================================
        // LOGOUT
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            _logger.LogInformation("User logged out");
            return RedirectToAction("Index", "Home");
        }

        // ============================================
        // FORGOT PASSWORD
        // ============================================
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            // Fresh GET — ensure no stale state
            ViewData["Submitted"] = false;
            ViewData["SubmittedEmail"] = null;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // ── Throttle check (per email) ──
            var key = (model.Email ?? string.Empty).Trim().ToLowerInvariant();
            var now = DateTime.UtcNow;

            if (!string.IsNullOrEmpty(key) && _resetThrottle.TryGetValue(key, out var last))
            {
                if (now - last.LastSent < ResetCooldown)
                {
                    // Silently ignore — don't reveal throttle to prevent enumeration
                    _logger.LogWarning("Password reset throttled for {Email}", model.Email);
                    return ShowSubmittedState(model.Email);
                }
            }

            var user = await _userManager.FindByEmailAsync(model.Email);

            if (user != null)
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var resetLink = Url.Action("ResetPassword", "Account",
                    new { token = token, email = user.Email },
                    protocol: HttpContext.Request.Scheme);

                try
                {
                    await _emailService.SendPasswordResetEmailAsync(user.Email, resetLink);
                    _logger.LogInformation("Password reset email sent to {Email}", user.Email);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Password reset email failed for {Email}", user.Email);
                }
            }
            else
            {
                _logger.LogInformation("Password reset requested for unknown email {Email}", model.Email);
            }

            // Record throttle timestamp
            if (!string.IsNullOrEmpty(key))
            {
                _resetThrottle.AddOrUpdate(
                    key,
                    _ => (now, 1),
                    (_, old) => (now, old.Count + 1));
            }

            // Always show the success state — prevents email enumeration
            return ShowSubmittedState(model.Email);
        }

        private IActionResult ShowSubmittedState(string email)
        {
            ViewData["Submitted"] = true;
            ViewData["SubmittedEmail"] = email;
            return View(new ForgotPasswordViewModel { Email = email });
        }

        // ============================================
        // RESEND RESET LINK (AJAX)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendResetLink([FromForm] string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Json(new { success = false, message = "Email is required." });

            var key = email.Trim().ToLowerInvariant();
            var now = DateTime.UtcNow;

            if (_resetThrottle.TryGetValue(key, out var last)
                && now - last.LastSent < ResetCooldown)
            {
                var wait = (int)Math.Ceiling((ResetCooldown - (now - last.LastSent)).TotalSeconds);
                return Json(new
                {
                    success = false,
                    message = $"Please wait {wait} second(s) before requesting another link."
                });
            }

            var user = await _userManager.FindByEmailAsync(email);
            if (user != null)
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var resetLink = Url.Action("ResetPassword", "Account",
                    new { token = token, email = user.Email },
                    protocol: HttpContext.Request.Scheme);

                try
                {
                    await _emailService.SendPasswordResetEmailAsync(user.Email, resetLink);
                    _logger.LogInformation("Resent password reset email to {Email}", user.Email);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Resend password reset email failed for {Email}", user.Email);
                    return Json(new { success = false, message = "We couldn't send the email. Please try again later." });
                }
            }

            _resetThrottle.AddOrUpdate(
                key,
                _ => (now, 1),
                (_, old) => (now, old.Count + 1));

            return Json(new { success = true, message = "Reset link sent." });
        }

        // Kept for backward compatibility — old links/bookmarks redirect to new page
        [HttpGet]
        public IActionResult ForgotPasswordConfirmation()
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        // ============================================
        // RESET PASSWORD
        // ============================================
        [HttpGet]
        public IActionResult ResetPassword(string token, string email)
        {
            if (token == null || email == null)
                return BadRequest("Invalid password reset request");

            var model = new ResetPasswordViewModel
            {
                Token = token,
                Email = email
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email);
            if (user == null)
                return RedirectToAction("ResetPasswordConfirmation");

            // ── Prevent the new password from matching the current one ──
            if (await _userManager.CheckPasswordAsync(user, model.Password))
            {
                ModelState.AddModelError("Password",
                    "Your new password must be different from your current password.");
                return View(model);
            }

            var result = await _userManager.ResetPasswordAsync(user, model.Token, model.Password);
            if (result.Succeeded)
            {
                // UPDATED:
                // A successful password reset also replaces any temporary
                // first-login password, so clear the flag if this account
                // belongs to a Patient, Doctor or Technician.
                if (await UserMustChangePassword(user))
                {
                    await SetMustChangePasswordFlag(
                        user.Id,
                        false);
                }

                _logger.LogInformation(
                    "Password reset for user: {Email}",
                    model.Email);

                return RedirectToAction(
                    "ResetPasswordConfirmation");
            }

            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(model);
        }

        [HttpGet]
        public IActionResult ResetPasswordConfirmation()
        {
            return View();
        }

        // ============================================
        // CHANGE PASSWORD
        // ============================================
        [HttpGet]
        [Authorize]
        public IActionResult ChangePassword()
        {
            return View();
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return RedirectToAction("Login");

            // ── Prevent the new password from matching the current one ──
            var isSameAsCurrent = await _userManager.CheckPasswordAsync(user, model.NewPassword);
            if (isSameAsCurrent)
            {
                ModelState.AddModelError("NewPassword",
                    "Your new password must be different from your current password.");
                return View(model);
            }

            var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
            if (result.Succeeded)
            {
                // UPDATED:
                // If the account was still carrying the first-login flag,
                // a successful manual password change satisfies that requirement.
                if (await UserMustChangePassword(user))
                {
                    await SetMustChangePasswordFlag(
                        user.Id,
                        false);
                }

                await _signInManager.RefreshSignInAsync(user);
                _logger.LogInformation("User {Email} changed their password", user.Email);

                try
                {
                    await _emailService.SendEmailAsync(user.Email,
                        "Password Changed",
                        "<h2>Password Changed</h2><p>Your password was successfully changed.</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Password-changed email failed for {Email}", user.Email);
                }

                TempData["SuccessMessage"] = "Your password has been changed successfully.";
                return RedirectToAction("ChangePasswordConfirmation");
            }

            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(model);
        }

        [HttpGet]
        public IActionResult ChangePasswordConfirmation()
        {
            return View();
        }

        // ============================================
        // CHANGE USERNAME/EMAIL
        // ============================================
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> ChangeUsername()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login");
            var model = new ChangeUsernameViewModel
            {
                CurrentEmail = user.Email
            };
            return View(model);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeUsername(ChangeUsernameViewModel model)
        {
            ModelState.Remove(nameof(model.CurrentEmail));
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return RedirectToAction("Login");

            model.CurrentEmail = user.Email ?? "";
            if (!await _userManager.CheckPasswordAsync(user, model.Password))
            {
                ModelState.AddModelError("Password", "Your current password is incorrect.");
                return View(model);
            }

            var existingUser = await _userManager.FindByEmailAsync(model.NewEmail);
            if (existingUser != null && existingUser.Id != user.Id)
            {
                ModelState.AddModelError("NewEmail", "This email is already taken.");
                return View(model);
            }

            await using var emailTransaction = await _context.Database.BeginTransactionAsync();
            user.Email = model.NewEmail;
            user.UserName = model.NewEmail;

            var result = await _userManager.UpdateAsync(user);
            if (result.Succeeded)
            {
                var patient = await _context.Patients.FirstOrDefaultAsync(x => x.IdentityUserId == user.Id);
                var doctor = await _context.Doctors.FirstOrDefaultAsync(x => x.IdentityUserId == user.Id);
                var technician = await _context.Technicians.FirstOrDefaultAsync(x => x.IdentityUserId == user.Id);
                if (patient != null) patient.Email = user.Email!;
                if (doctor != null) doctor.Email = user.Email!;
                if (technician != null) technician.Email = user.Email!;
                await _context.SaveChangesAsync();
                await emailTransaction.CommitAsync();
                await _signInManager.RefreshSignInAsync(user);

                try
                {
                    await _emailService.SendEmailAsync(user.Email,
                        "Email Changed",
                        $"<h2>Email Changed</h2><p>Your email was changed to {user.Email}.</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Email-changed notification failed for {Email}", user.Email);
                }

                TempData["SuccessMessage"] = "Your email has been changed successfully.";
                return RedirectToAction("ChangeUsernameConfirmation");
            }

            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return View(model);
        }

        [HttpGet]
        public IActionResult ChangeUsernameConfirmation()
        {
            return View();
        }

        // ============================================
        // ACCESS DENIED & LOCKOUT
        // ============================================
        [HttpGet]
        public IActionResult AccessDenied() => View();

        [HttpGet]
        public IActionResult Lockout() => View();

        // ============================================
        // HELPER METHODS
        // ============================================
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> CheckEmailExists(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Json(new { exists = false });
            var user = await _userManager.FindByEmailAsync(email);
            return Json(new { exists = user != null });
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> CheckIdNumberExists(string idNumber)
        {
            if (string.IsNullOrWhiteSpace(idNumber) || idNumber.Length != 13)
                return Json(new { exists = false });
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.IDNumber == idNumber);
            return Json(new { exists = patient != null });
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> CheckPhoneExists(string phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Length != 10)
                return Json(new { exists = false });
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.PhoneNumber == phoneNumber);
            return Json(new { exists = patient != null });
        }
        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public async Task<IActionResult> CheckDoctorPhoneExists(string phoneNumber, int? excludeDoctorId = null)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Length != 10)
                return Json(new { exists = false });

            var query = _context.Doctors.Where(d => d.PhoneNumber == phoneNumber);
            if (excludeDoctorId.HasValue)
                query = query.Where(d => d.DoctorId != excludeDoctorId.Value);

            var exists = await query.AnyAsync();
            return Json(new { exists });
        }

        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public async Task<IActionResult> CheckTechnicianPhoneExists(string phoneNumber, int? excludeTechnicianId = null)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || phoneNumber.Length != 10)
                return Json(new { exists = false });

            var query = _context.Technicians.Where(t => t.ContactNumber == phoneNumber);
            if (excludeTechnicianId.HasValue)
                query = query.Where(t => t.TechnicianId != excludeTechnicianId.Value);

            var exists = await query.AnyAsync();
            return Json(new { exists });
        }
        private bool IsValidSouthAfricanID(string idNumber)
        {
            if (string.IsNullOrWhiteSpace(idNumber)) return false;
            if (idNumber.Length != 13) return false;
            if (!idNumber.All(char.IsDigit)) return false;

            try
            {
                ExtractDateOfBirthFromID(idNumber);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private DateOnly ExtractDateOfBirthFromID(string idNumber)
        {
            if (string.IsNullOrWhiteSpace(idNumber) || idNumber.Length < 6)
                throw new ArgumentException("Invalid ID number format");

            string dobString = idNumber.Substring(0, 6);
            int year = int.Parse(dobString.Substring(0, 2));
            int month = int.Parse(dobString.Substring(2, 2));
            int day = int.Parse(dobString.Substring(4, 2));

            int currentYear = DateTime.Now.Year % 100;
            int century = (year <= currentYear) ? 2000 : 1900;
            int fullYear = century + year;

            if (month < 1 || month > 12)
                throw new ArgumentException("Invalid month in ID number");

            if (day < 1 || day > DateTime.DaysInMonth(fullYear, month))
                throw new ArgumentException("Invalid day in ID number");

            var dob = new DateOnly(fullYear, month, day);
            if (dob > DateOnly.FromDateTime(DateTime.Now))
                throw new ArgumentException("Date of birth cannot be in the future");

            return dob;
        }

        private string GenerateTemporaryPassword()
        {
            var upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            var lower = "abcdefghijklmnopqrstuvwxyz";
            var digits = "0123456789";
            var special = "!@#$%^&*";

            var password = new char[12];

            password[0] = upper[System.Security.Cryptography.RandomNumberGenerator.GetInt32(upper.Length)];
            password[1] = lower[System.Security.Cryptography.RandomNumberGenerator.GetInt32(lower.Length)];
            password[2] = digits[System.Security.Cryptography.RandomNumberGenerator.GetInt32(digits.Length)];
            password[3] = special[System.Security.Cryptography.RandomNumberGenerator.GetInt32(special.Length)];

            var all = upper + lower + digits + special;
            for (int i = 4; i < 12; i++)
                password[i] = all[System.Security.Cryptography.RandomNumberGenerator.GetInt32(all.Length)];

            for (int i = password.Length - 1; i > 0; i--)
            {
                int j = System.Security.Cryptography.RandomNumberGenerator.GetInt32(i + 1);
                var temp = password[i];
                password[i] = password[j];
                password[j] = temp;
            }

            return new string(password);
        }

        // ============================================
        // HELPER: REDIRECT USER TO THEIR SUBSYSTEM
        // ============================================
        private async Task<IActionResult> RedirectToRoleDashboardAsync(
            IdentityUser user)
        {
            if (await _userManager.IsInRoleAsync(user, "Patient"))
                return RedirectToAction("Dashboard", "Patient");

            if (await _userManager.IsInRoleAsync(user, "Admin"))
                return RedirectToAction("Dashboard", "Admin");

            if (await _userManager.IsInRoleAsync(user, "Doctor"))
                return RedirectToAction("Dashboard", "Doctor");

            if (await _userManager.IsInRoleAsync(user, "Manager"))
                return RedirectToAction("Dashboard", "Manager");

            if (await _userManager.IsInRoleAsync(user, "Technician"))
                return RedirectToAction("Dashboard", "Technician");

            return RedirectToAction("Index", "Home");
        }

        private IActionResult RedirectToLocal(string returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }
    }
}