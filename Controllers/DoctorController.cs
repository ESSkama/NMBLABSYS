using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;
using System.Security.Cryptography;

namespace NMHL.Controllers
{
    [Authorize(Roles = "Doctor")]
    public partial class DoctorController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IEmailService _emailService;
        private readonly DoctorResultsPdfService _doctorResultsPdfService;
        private readonly DoctorRequestsReportPdfService _doctorRequestsReportPdfService;

        public DoctorController(ApplicationDbContext context,
            UserManager<IdentityUser> userManager,
            IEmailService emailService,
            DoctorResultsPdfService doctorResultsPdfService,
            DoctorRequestsReportPdfService doctorRequestsReportPdfService)
        {
            _context = context;
            _userManager = userManager;
            _emailService = emailService;
            _doctorResultsPdfService = doctorResultsPdfService;
            _doctorRequestsReportPdfService = doctorRequestsReportPdfService;
        }

        // ============================================================
        // DOCTOR DASHBOARD
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var doctorId = doctor.DoctorId;

            var activeRequests = await _context.TestRequests.AsNoTracking().CountAsync(r =>
                r.DoctorId == doctorId && r.Status != TestRequestStatus.Cancelled &&
                r.Status != TestRequestStatus.ReleasedbyDoctor);

            var readyForReview = await _context.TestRequests.AsNoTracking().CountAsync(r =>
                r.DoctorId == doctorId && r.Status == TestRequestStatus.Completed &&
                r.TestRequestDetails.Any() &&
                r.TestRequestDetails.All(d => d.VerificationStatus == VerificationStatus.Verified));

            var fiveDaysAgo = DateTime.Today.AddDays(-4);
            var abnormalAlerts = await _context.TestRequestDetails.AsNoTracking().CountAsync(d =>
                d.TestRequest.DoctorId == doctorId && d.IsAbnormal == true &&
                d.DoctorAlertViewedUtc == null && d.VerificationStatus == VerificationStatus.Verified &&
                d.VerificationDateTime.HasValue && d.VerificationDateTime.Value >= fiveDaysAgo &&
                d.TestRequest.Status != TestRequestStatus.Cancelled);

            // Keep this identical to the My Patients relationship filter.
            // Exact-ID verification alone must not count as a relationship.
            var totalPatients = await _context.Patients.AsNoTracking().CountAsync(p =>
                p.CreatedByDoctorId == doctorId ||
                p.TestRequests.Any(r => r.DoctorId == doctorId) ||
                p.Notifications.Any(n => n.DoctorId == doctorId &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending") ||
                p.AccessGrants.Any(a => a.DoctorId == doctorId &&
                    a.Status == AccessStatus.Active && a.TestRequestDetailId != null) ||
                _context.MedicalHistoryConsents.Any(c => c.PatientId == p.PatientId && c.DoctorId == doctorId) ||
                _context.ConsentLogs.Any(l => l.PatientId == p.PatientId &&
                    l.DoctorId == doctorId && l.Action == "Requested") ||
                _context.DoctorClinicalEntries.Any(e => e.PatientId == p.PatientId && e.DoctorId == doctorId));

            var recentRequests = await _context.TestRequests.AsNoTracking()
                .Where(r => r.DoctorId == doctorId)
                .OrderByDescending(r => r.RequestDate).Take(5)
                .Select(r => new DoctorDashboardRequestViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    PatientName = r.Patient.FirstName + " " + r.Patient.LastName,
                    RequestDate = r.RequestDate,
                    Urgency = r.Urgency,
                    Status = r.Status
                }).ToListAsync();

            var bannerSeenTicks = 0L;
            if (long.TryParse(Request.Cookies[AlertsBannerCookieName(doctorId)], out var ticks) &&
                ticks > 0 && ticks <= DateTime.MaxValue.Ticks)
                bannerSeenTicks = ticks;
            var bannerSeen = new DateTime(bannerSeenTicks);

            var recentAlerts = await _context.TestRequestDetails.AsNoTracking()
                .Where(d => d.TestRequest.DoctorId == doctorId && d.IsAbnormal == true &&
                    d.DoctorAlertViewedUtc == null && d.VerificationDateTime.HasValue &&
                    d.VerificationDateTime.Value > bannerSeen &&
                    d.VerificationStatus == VerificationStatus.Verified &&
                    d.VerificationDateTime.Value >= fiveDaysAgo &&
                    d.TestRequest.Status != TestRequestStatus.Cancelled)
                .OrderByDescending(d => d.VerificationDateTime).Take(3)
                .Select(d => new DoctorDashboardAlertViewModel
                {
                    TestRequestId = d.TestRequestId,
                    RequestNumber = d.TestRequest.RequestNumber,
                    PatientName = d.TestRequest.Patient.FirstName + " " + d.TestRequest.Patient.LastName,
                    TestName = d.TestType.TestName,
                    ResultValue = d.ResultValue,
                    UnitsOfMeasurement = d.TestType.UnitsOfMeasurement,
                    ResultFlag = d.ResultFlag,
                    VerificationDate = d.VerificationDateTime!.Value
                }).ToListAsync();

            return View(new DoctorDashboardViewModel
            {
                DoctorName = $"Dr. {doctor.FirstName} {doctor.LastName}",
                HPCSANumber = doctor.HPCSANumber,
                ActiveRequests = activeRequests,
                ReadyForReview = readyForReview,
                AbnormalAlerts = abnormalAlerts,
                TotalPatients = totalPatients,
                RecentRequests = recentRequests,
                RecentAlerts = recentAlerts
            });
        }

        private static string AlertsBannerCookieName(object doctorId) =>
            $"nmhl_alerts_banner_seen_{doctorId}";

        private async Task<Doctor?> GetCurrentDoctorAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            return user == null ? null : await _context.Doctors
                .FirstOrDefaultAsync(d => d.IdentityUserId == user.Id && d.IsActive);
        }

        private string GenerateTemporaryPassword()
        {
            const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string lower = "abcdefghijkmnopqrstuvwxyz";
            const string digits = "23456789";
            const string special = "!@#$%";
            const string all = upper + lower + digits + special;
            var chars = new List<char>
            {
                upper[RandomNumberGenerator.GetInt32(upper.Length)],
                lower[RandomNumberGenerator.GetInt32(lower.Length)],
                digits[RandomNumberGenerator.GetInt32(digits.Length)],
                special[RandomNumberGenerator.GetInt32(special.Length)]
            };
            while (chars.Count < 10) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
            for (var i = chars.Count - 1; i > 0; i--)
            {
                var j = RandomNumberGenerator.GetInt32(i + 1);
                (chars[i], chars[j]) = (chars[j], chars[i]);
            }
            return new string(chars.ToArray());
        }

        private bool TryGetDateOfBirthFromIdNumber(string idNumber, out DateOnly dateOfBirth)
        {
            dateOfBirth = default;
            if (string.IsNullOrWhiteSpace(idNumber) || idNumber.Length != 13 ||
                !idNumber.All(char.IsDigit)) return false;
            if (!int.TryParse(idNumber.Substring(0, 2), out var year) ||
                !int.TryParse(idNumber.Substring(2, 2), out var month) ||
                !int.TryParse(idNumber.Substring(4, 2), out var day)) return false;
            var today = DateOnly.FromDateTime(DateTime.Today);
            var fullYear = today.Year / 100 * 100 + year;
            try
            {
                var candidate = new DateOnly(fullYear, month, day);
                if (candidate > today) candidate = new DateOnly(fullYear - 100, month, day);
                dateOfBirth = candidate;
                return true;
            }
            catch { return false; }
        }

        private async Task PopulateMedicalListsAsync(DoctorCreatePatientViewModel model)
        {
            model.AvailableConditions = await _context.Conditions.AsNoTracking()
                .Where(c => c.IsActive).OrderBy(c => c.ConditionName).ToListAsync();
            model.AvailableAllergies = await _context.Allergies.AsNoTracking()
                .Where(a => a.IsActive).OrderBy(a => a.AllergyName).ToListAsync();
            model.AvailableMedications = await _context.Medications.AsNoTracking()
                .Where(m => m.IsActive).OrderBy(m => m.MedicationName).ToListAsync();
        }

        private async Task<bool> CanManagePatientAsync(int patientId, int doctorId) =>
            await _context.Patients.AsNoTracking().AnyAsync(p =>
                p.PatientId == patientId && (p.CreatedByDoctorId == doctorId ||
                p.TestRequests.Any(r => r.DoctorId == doctorId)));

        // ============================================================
        // MY PATIENTS / NAME, SURNAME AND SA ID SEARCH
        // Name and partial-ID searches are limited to patients already
        // associated with the logged-in doctor. An unrelated patient may
        // only be located by their COMPLETE 13-digit SA ID number.
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Patients(string? search)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();

            var doctorId = doctor.DoctorId;
            var isSearch = !string.IsNullOrWhiteSpace(search);
            search = isSearch
                ? string.Join(" ", search!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                : null;
            var isExactIdSearch = isSearch && search!.Length == 13 && search.All(char.IsDigit);

            // Keep the established My Patients relationship policy. Simply
            // looking up an unrelated patient does not add them to this list.
            var myPatients = _context.Patients.AsNoTracking().Where(p =>
                p.CreatedByDoctorId == doctorId ||
                p.TestRequests.Any(r => r.DoctorId == doctorId) ||
                p.Notifications.Any(n => n.DoctorId == doctorId &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending") ||
                p.AccessGrants.Any(a => a.DoctorId == doctorId &&
                    a.Status == AccessStatus.Active && a.TestRequestDetailId != null) ||
                _context.MedicalHistoryConsents.Any(c =>
                    c.PatientId == p.PatientId && c.DoctorId == doctorId) ||
                _context.ConsentLogs.Any(l => l.PatientId == p.PatientId &&
                    l.DoctorId == doctorId && l.Action == "Requested") ||
                _context.DoctorClinicalEntries.Any(e =>
                    e.PatientId == p.PatientId && e.DoctorId == doctorId));

            IQueryable<Patient> query;
            if (!isSearch)
            {
                // Default view: all patients associated with this doctor.
                query = myPatients;
            }
            else if (search!.Length > 100)
            {
                ViewBag.SearchValidationMessage = "Search text cannot exceed 100 characters.";
                query = myPatients.Where(p => false);
            }
            else if (isExactIdSearch)
            {
                // Preserve the existing exact-ID lookup for other patients.
                // Previous medical history and test results remain consent-gated.
                query = _context.Patients.AsNoTracking()
                    .Where(p => p.IDNumber == search);
            }
            else
            {
                // Case matching follows the database collation (SQL Server's
                // normal case-insensitive collation accepts any letter case).
                // Also supports partial ID numbers for *own* patients only.
                query = myPatients.Where(p =>
                    p.FirstName.Contains(search!) ||
                    p.LastName.Contains(search!) ||
                    (p.FirstName + " " + p.LastName).Contains(search!) ||
                    (p.LastName + " " + p.FirstName).Contains(search!) ||
                    p.IDNumber.Contains(search!));
            }

            var patients = await query.OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
                .Select(p => new DoctorPatientListViewModel
                {
                    PatientId = p.PatientId,
                    FullName = p.FirstName + " " + p.LastName,
                    IDNumber = p.IDNumber,
                    DOB = p.DOB,
                    PhoneNumber = p.PhoneNumber,
                    Email = p.Email,
                    ConditionCount = _context.MedicalHistoryConsents.Any(c => c.PatientId == p.PatientId &&
                        c.DoctorId == doctorId && c.Status == "Granted")
                        ? p.PatientConditions.Count(x => x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.RecordType == "Condition" && e.IsActive)
                        : p.PatientConditions.Count(x => x.CreatedBy == doctor.Email && x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.DoctorId == doctorId && e.RecordType == "Condition" && e.IsActive),
                    AllergyCount = _context.MedicalHistoryConsents.Any(c => c.PatientId == p.PatientId &&
                        c.DoctorId == doctorId && c.Status == "Granted")
                        ? p.PatientAllergies.Count(x => x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.RecordType == "Allergy" && e.IsActive)
                        : p.PatientAllergies.Count(x => x.CreatedBy == doctor.Email && x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.DoctorId == doctorId && e.RecordType == "Allergy" && e.IsActive),
                    MedicationCount = _context.MedicalHistoryConsents.Any(c => c.PatientId == p.PatientId &&
                        c.DoctorId == doctorId && c.Status == "Granted")
                        ? p.PatientMedications.Count(x => x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.RecordType == "Medication" && e.IsActive)
                        : p.PatientMedications.Count(x => x.CreatedBy == doctor.Email && x.IsActive) +
                            _context.DoctorClinicalEntries.Count(e => e.PatientId == p.PatientId &&
                                e.DoctorId == doctorId && e.RecordType == "Medication" && e.IsActive),
                    IsRelatedToCurrentDoctor = p.CreatedByDoctorId == doctorId ||
                        p.TestRequests.Any(r => r.DoctorId == doctorId) ||
                        _context.DoctorClinicalEntries.Any(e => e.PatientId == p.PatientId && e.DoctorId == doctorId),
                    IsExternalSearchResult = isExactIdSearch && p.CreatedByDoctorId != doctorId &&
                        !p.TestRequests.Any(r => r.DoctorId == doctorId)
                }).ToListAsync();

            ViewBag.PendingConsentPatientIds = (await _context.Notifications.AsNoTracking()
                .Where(n => n.DoctorId == doctorId && n.PatientId.HasValue &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending")
                .Select(n => n.PatientId!.Value).Distinct().ToListAsync()).ToHashSet();
            ViewBag.ActiveConsentPatientIds = (await _context.TestRequestAccesses.AsNoTracking()
                .Where(a => a.DoctorId == doctorId && a.Status == AccessStatus.Active &&
                    a.TestRequestDetailId != null)
                .Select(a => a.PatientId).Distinct().ToListAsync()).ToHashSet();
            ViewBag.Search = search;
            ViewBag.IsExactIdSearch = isExactIdSearch;
            ViewBag.IsPatientSearch = isSearch;
            return View(patients);
        }

        [HttpGet]
        public async Task<IActionResult> CreatePatient()
        {
            if (await GetCurrentDoctorAsync() == null) return Forbid();
            var model = new DoctorCreatePatientViewModel();
            await PopulateMedicalListsAsync(model);
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePatient(DoctorCreatePatientViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            DateOnly derivedDOB = default;
            if (!string.IsNullOrWhiteSpace(model.IDNumber))
            {
                if (!TryGetDateOfBirthFromIdNumber(model.IDNumber.Trim(), out derivedDOB))
                    ModelState.AddModelError(nameof(model.IDNumber),
                        "The South African ID number contains an invalid date of birth.");
                if (await _context.Patients.AnyAsync(p => p.IDNumber == model.IDNumber.Trim()))
                    ModelState.AddModelError(nameof(model.IDNumber),
                        "A patient with this South African ID number already exists.");
            }
            if (!string.IsNullOrWhiteSpace(model.Email))
            {
                var email = model.Email.Trim();
                if (await _userManager.FindByEmailAsync(email) != null ||
                    await _context.Patients.AnyAsync(p => p.Email == email))
                    ModelState.AddModelError(nameof(model.Email),
                        "An account with this email address already exists.");
            }
            if (!ModelState.IsValid)
            {
                await PopulateMedicalListsAsync(model);
                return View(model);
            }
            var temporaryPassword = GenerateTemporaryPassword();
            var identityUser = new IdentityUser
            {
                UserName = model.Email.Trim(),
                Email = model.Email.Trim(),
                PhoneNumber = model.PhoneNumber.Trim(),
                EmailConfirmed = true
            };
            var createResult = await _userManager.CreateAsync(identityUser, temporaryPassword);
            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                await PopulateMedicalListsAsync(model);
                return View(model);
            }
            var roleResult = await _userManager.AddToRoleAsync(identityUser, "Patient");
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(identityUser);
                foreach (var error in roleResult.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                await PopulateMedicalListsAsync(model);
                return View(model);
            }
            var patient = new Patient
            {
                FirstName = model.FirstName.Trim(),
                LastName = model.LastName.Trim(),
                IDNumber = model.IDNumber.Trim(),
                DOB = derivedDOB,
                PhoneNumber = model.PhoneNumber.Trim(),
                Email = model.Email.Trim(),
                IdentityUserId = identityUser.Id,
                CreatedByDoctorId = doctor.DoctorId,
                RegistrationDate = DateTime.Now,
                MustChangePassword = true
            };
            try
            {
                _context.Patients.Add(patient);
                await _context.SaveChangesAsync();
                foreach (var conditionId in model.SelectedConditionIds.Distinct())
                {
                    if (!await _context.Conditions.AnyAsync(c => c.ConditionId == conditionId && c.IsActive))
                        continue;
                    _context.PatientConditions.Add(new PatientCondition
                    {
                        PatientId = patient.PatientId,
                        ConditionId = conditionId,
                        DiagnosisDate = DateTime.Now,
                        IsActive = true,
                        DiagnosedBy = $"Dr. {doctor.FirstName} {doctor.LastName}",
                        CreatedDate = DateTime.Now,
                        CreatedBy = doctor.Email
                    });
                }
                await _context.SaveChangesAsync();
            }
            catch
            {
                await _userManager.DeleteAsync(identityUser);
                ModelState.AddModelError(string.Empty, "The patient account could not be created.");
                await PopulateMedicalListsAsync(model);
                return View(model);
            }
            try
            {
                await _emailService.SendPatientAccountCreatedEmailAsync(patient.Email,
                    patient.FirstName, patient.LastName, temporaryPassword);
                TempData["SuccessMessage"] = $"Patient {patient.FirstName} {patient.LastName} was created successfully. " +
                    "Their temporary password was sent by email.";
            }
            catch
            {
                TempData["WarningMessage"] = $"Patient {patient.FirstName} {patient.LastName} was created successfully, " +
                    "but the account email could not be sent.";
            }
            return RedirectToAction(nameof(PatientDetails), new { id = patient.PatientId });
        }

        // ============================================================
        // PATIENT DETAILS: only own, consented, and RELEASED request data.
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> PatientDetails(int id, string? idNumber = null)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var doctorId = doctor.DoctorId;
            var patient = await _context.Patients.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PatientId == id);
            if (patient == null) return NotFound();

            var isCreatedByCurrentDoctor = patient.CreatedByDoctorId == doctorId;
            var hasCurrentDoctorRequests = await _context.TestRequests.AsNoTracking()
                .AnyAsync(r => r.PatientId == id && r.DoctorId == doctorId);
            var hasActiveConsent = await _context.TestRequestAccesses.AsNoTracking()
                .AnyAsync(a => a.PatientId == id && a.DoctorId == doctorId && a.Status == AccessStatus.Active);
            var hasPendingConsentRequest = await _context.Notifications.AsNoTracking()
                .AnyAsync(n => n.PatientId == id && n.DoctorId == doctorId &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending");
            if (!isCreatedByCurrentDoctor && !hasCurrentDoctorRequests && !hasActiveConsent &&
                !hasPendingConsentRequest &&
                !await _context.MedicalHistoryConsents.AsNoTracking().AnyAsync(c =>
                    c.PatientId == id && c.DoctorId == doctorId) &&
                !await _context.DoctorClinicalEntries.AsNoTracking().AnyAsync(e =>
                    e.PatientId == id && e.DoctorId == doctorId) &&
                !await _context.VerifiedDoctorPatientAccesses.AsNoTracking().AnyAsync(v =>
                    v.PatientId == id && v.DoctorId == doctorId) &&
                !await _context.PatientConditions.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && x.CreatedBy == doctor.Email) &&
                !await _context.PatientAllergies.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && x.CreatedBy == doctor.Email) &&
                !await _context.PatientMedications.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && x.CreatedBy == doctor.Email) &&
                (string.IsNullOrWhiteSpace(idNumber) ||
                    !string.Equals(patient.IDNumber, idNumber.Trim(), StringComparison.Ordinal)))
                return NotFound();

            // Preserves the add-care permissions; does NOT count as My Patients.
            if (!string.IsNullOrWhiteSpace(idNumber) &&
                string.Equals(patient.IDNumber, idNumber.Trim(), StringComparison.Ordinal))
                await RecordVerifiedDoctorPatientAsync(id, doctorId);

            var medicalHistoryConsent = await _context.MedicalHistoryConsents.AsNoTracking()
                .FirstOrDefaultAsync(c => c.PatientId == id && c.DoctorId == doctorId);
            var canViewPriorHistory = medicalHistoryConsent?.Status == "Granted";

            var conditions = await _context.PatientConditions.AsNoTracking()
                .Where(pc => pc.PatientId == id && (canViewPriorHistory || pc.CreatedBy == doctor.Email))
                .Include(pc => pc.Condition).ThenInclude(c => c.CategoryCondition)
                .OrderByDescending(pc => pc.IsActive).ThenByDescending(pc => pc.DiagnosisDate)
                .Select(pc => new PatientConditionViewModel
                {
                    PatientConditionId = pc.PatientConditionId,
                    PatientId = pc.PatientId,
                    ConditionId = pc.ConditionId,
                    ConditionName = pc.Condition.ConditionName,
                    Category = pc.Condition.CategoryCondition.CategoryName,
                    Description = pc.Condition.Description,
                    DiagnosisDate = pc.DiagnosisDate,
                    IsActive = pc.IsActive,
                    DiagnosedBy = pc.DiagnosedBy,
                    Notes = pc.Notes
                }).ToListAsync();
            var allergies = await _context.PatientAllergies.AsNoTracking()
                .Where(pa => pa.PatientId == id && (canViewPriorHistory || pa.CreatedBy == doctor.Email))
                .Include(pa => pa.Allergy).ThenInclude(a => a.CategoryAllergy)
                .OrderByDescending(pa => pa.IsActive).ThenByDescending(pa => pa.CreatedDate)
                .Select(pa => new PatientAllergyViewModel
                {
                    PatientAllergyId = pa.PatientAllergyId,
                    PatientId = pa.PatientId,
                    AllergyId = pa.AllergyId,
                    AllergyName = pa.Allergy.AllergyName,
                    Category = pa.Allergy.CategoryAllergy.CategoryName,
                    Description = pa.Allergy.Description,
                    Severity = pa.Severity,
                    ReactionDescription = pa.ReactionDescription,
                    FirstReactionDate = pa.FirstReactionDate,
                    IsActive = pa.IsActive,
                    DiagnosedBy = pa.DiagnosedBy
                }).ToListAsync();
            var medications = await _context.PatientMedications.AsNoTracking()
                .Where(pm => pm.PatientId == id && (canViewPriorHistory || pm.CreatedBy == doctor.Email))
                .Include(pm => pm.Medication).ThenInclude(m => m.CategoryMedication)
                .OrderByDescending(pm => pm.IsActive).ThenByDescending(pm => pm.StartDate)
                .Select(pm => new PatientMedicationViewModel
                {
                    PatientMedicationId = pm.PatientMedicationId,
                    PatientId = pm.PatientId,
                    MedicationId = pm.MedicationId,
                    MedicationName = pm.Medication.MedicationName,
                    Category = pm.Medication.CategoryMedication.CategoryName,
                    Description = pm.Medication.Description,
                    Dosage = pm.Dosage,
                    Frequency = pm.Frequency,
                    Timing = pm.Timing,
                    StartDate = pm.StartDate,
                    EndDate = pm.EndDate,
                    PrescribedBy = pm.PrescribedBy,
                    IsActive = pm.IsActive,
                    Notes = pm.Notes
                }).ToListAsync();

            // Event/course provenance is filtered before materializing.
            var historyEvents = await _context.PatientClinicalHistoryEvents.AsNoTracking()
                .Where(e => e.PatientId == id && (canViewPriorHistory || e.DoctorId == doctorId))
                .OrderByDescending(e => e.OccurredUtc).ToListAsync();
            var courseRows = await _context.PatientMedicationCourses.AsNoTracking()
                .Where(c => c.PatientId == id &&
                    (canViewPriorHistory || c.PrescribedByDoctorId == doctorId))
                .OrderByDescending(c => c.StartDate)
                .ThenByDescending(c => c.PatientMedicationCourseId).ToListAsync();

            foreach (var condition in conditions)
            {
                var createdBy = await _context.PatientConditions.AsNoTracking()
                    .Where(x => x.PatientId == id && x.ConditionId == condition.ConditionId)
                    .Select(x => x.CreatedBy).FirstOrDefaultAsync();
                condition.CanEditOriginal = OriginalAuthor(createdBy, doctor);
                condition.History = historyEvents
                    .Where(e => e.RecordType == "Condition" && e.CatalogueItemId == condition.ConditionId)
                    .Select(e => new DoctorClinicalEventViewModel
                    {
                        EventType = e.EventType,
                        ActorName = e.ActorName,
                        OccurredUtc = e.OccurredUtc,
                        EffectiveDate = e.EffectiveDate,
                        Reason = e.Reason,
                        Details = ExtractClinicalEventDetails(e)
                    }).ToList();
            }
            foreach (var allergy in allergies)
            {
                var createdBy = await _context.PatientAllergies.AsNoTracking()
                    .Where(x => x.PatientId == id && x.AllergyId == allergy.AllergyId)
                    .Select(x => x.CreatedBy).FirstOrDefaultAsync();
                allergy.CanEditOriginal = OriginalAuthor(createdBy, doctor);
                allergy.History = historyEvents
                    .Where(e => e.RecordType == "Allergy" && e.CatalogueItemId == allergy.AllergyId)
                    .Select(e => new DoctorClinicalEventViewModel
                    {
                        EventType = e.EventType,
                        ActorName = e.ActorName,
                        OccurredUtc = e.OccurredUtc,
                        EffectiveDate = e.EffectiveDate,
                        Reason = e.Reason,
                        Details = ExtractClinicalEventDetails(e)
                    }).ToList();
            }
            foreach (var medication in medications)
            {
                var courses = courseRows.Where(c => c.MedicationId == medication.MedicationId).ToList();
                var current = courses.FirstOrDefault(c => c.IsCurrent);
                var createdBy = await _context.PatientMedications.AsNoTracking()
                    .Where(x => x.PatientId == id && x.MedicationId == medication.MedicationId)
                    .Select(x => x.CreatedBy).FirstOrDefaultAsync();
                medication.CanEditCurrentCourse = current != null && medication.IsActive &&
                    !medication.IsPast &&
                    (current.PrescribedByDoctorId == doctorId ||
                     (current.PrescribedByDoctorId == null && OriginalAuthor(createdBy, doctor)));
                medication.Courses = courses.Select(c => new DoctorMedicationCourseViewModel
                {
                    PrescribedByName = c.PrescribedByName,
                    Dosage = c.Dosage,
                    Frequency = c.Frequency,
                    Timing = c.Timing,
                    StartDate = c.StartDate,
                    EndDate = c.EndDate,
                    DoctorNote = c.DoctorNote,
                    IsCurrent = c.IsCurrent,
                    IsDiscontinued = c.IsDiscontinued,
                    DiscontinuedUtc = c.DiscontinuedUtc,
                    DiscontinuedReason = c.DiscontinuedReason
                }).ToList();
                medication.History = historyEvents
                    .Where(e => e.RecordType == "Medication" && e.CatalogueItemId == medication.MedicationId)
                    .Select(e => new DoctorClinicalEventViewModel
                    {
                        EventType = e.EventType,
                        ActorName = e.ActorName,
                        OccurredUtc = e.OccurredUtc,
                        EffectiveDate = e.EffectiveDate,
                        Reason = e.Reason,
                        Details = ExtractClinicalEventDetails(e)
                    }).ToList();
            }

            var clinicalEntries = await GetVisibleClinicalEntriesAsync(id, doctorId, canViewPriorHistory);
            var hasHiddenProtectedRecords = !canViewPriorHistory && (
                await _context.PatientConditions.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && (x.CreatedBy == null || x.CreatedBy != doctor.Email)) ||
                await _context.PatientAllergies.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && (x.CreatedBy == null || x.CreatedBy != doctor.Email)) ||
                await _context.PatientMedications.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && (x.CreatedBy == null || x.CreatedBy != doctor.Email)) ||
                await _context.DoctorClinicalEntries.AsNoTracking().AnyAsync(x =>
                    x.PatientId == id && x.DoctorId != doctorId));

            // Accessible request rows: owned requests and explicitly shared
            // individual completed, verified, released details only.
            var pastRequests = await _context.TestRequests.AsNoTracking()
                .Where(r => r.PatientId == id &&
                    (r.DoctorId == doctorId ||
                     r.TestRequestDetails.Any(d => d.ReleasedToPatient &&
                         d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                         d.VerificationStatus == VerificationStatus.Verified &&
                         r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                             a.Status == AccessStatus.Active &&
                             a.TestRequestDetailId == d.TestRequestDetailId))))
                .OrderByDescending(r => r.RequestDate)
                .Select(r => new DoctorPatientPastRequestViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    RequestingDoctorName = "Dr. " + r.Doctor.FirstName + " " + r.Doctor.LastName,
                    Status = r.Status,
                    Urgency = r.Urgency,
                    IsOwnRequest = r.DoctorId == doctorId,
                    TestNames = r.TestRequestDetails
                        .Where(d => r.DoctorId == doctorId ||
                            (d.ReleasedToPatient &&
                             d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                             d.VerificationStatus == VerificationStatus.Verified &&
                             r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                                 a.Status == AccessStatus.Active &&
                                 a.TestRequestDetailId == d.TestRequestDetailId)))
                        .OrderBy(d => d.TestType.TestName)
                        .Select(d => d.TestType.TestName).ToList(),
                    CanViewResults = r.DoctorId == doctorId
                        ? r.TestRequestDetails.Any(d =>
                            d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            d.VerificationStatus == VerificationStatus.Verified)
                        : r.TestRequestDetails.Any(d => d.ReleasedToPatient &&
                            d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            d.VerificationStatus == VerificationStatus.Verified &&
                            r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                                a.Status == AccessStatus.Active &&
                                a.TestRequestDetailId == d.TestRequestDetailId)),
                    CanTrackRequest = r.DoctorId == doctorId &&
                        r.Status != TestRequestStatus.Cancelled &&
                        r.Status != TestRequestStatus.ReleasedbyDoctor
                }).ToListAsync();

            // Newly submitted or unreleased requests do not appear here.
            // Include PARTLY shared requests for their still-locked details.
            var restrictedPastRequests = await _context.TestRequests.AsNoTracking()
                .Where(r => r.PatientId == id && r.DoctorId != doctorId &&
                    r.TestRequestDetails.Any(d => d.ReleasedToPatient &&
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        !r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                            a.Status == AccessStatus.Active &&
                            a.TestRequestDetailId == d.TestRequestDetailId)))
                .OrderByDescending(r => r.RequestDate)
                .Select(r => new DoctorPatientPastRequestViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    IsOwnRequest = false
                }).ToListAsync();
            var hasRestrictedPastRequests = restrictedPastRequests.Count != 0;
            var hasAnyPastRequests = pastRequests.Any() || hasRestrictedPastRequests;

            // Unlike the old patient-wide flags, these are keyed by TestRequestId.
            var restrictedRequestIds = restrictedPastRequests.Select(r => r.TestRequestId).Distinct().ToList();
            var pendingResultConsentIds = await _context.Notifications.AsNoTracking()
                .Where(n => n.PatientId == id && n.DoctorId == doctorId &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending" &&
                    n.TestRequestId.HasValue && restrictedRequestIds.Contains(n.TestRequestId.Value))
                .Select(n => n.TestRequestId!.Value).Distinct().ToListAsync();
            var recentResultConsentIds = await _context.ConsentLogs.AsNoTracking()
                .Where(l => l.PatientId == id && l.DoctorId == doctorId &&
                    l.Action == "Requested" && l.ActionDate >= DateTime.Now.AddHours(-24) &&
                    l.TestRequestId.HasValue && restrictedRequestIds.Contains(l.TestRequestId.Value) &&
                    !_context.ConsentLogs.Any(c => c.PatientId == l.PatientId &&
                        c.DoctorId == l.DoctorId && c.TestRequestId == l.TestRequestId &&
                        c.Action == "Cancelled" && c.ActionDate >= l.ActionDate))
                .Select(l => l.TestRequestId!.Value).Distinct().ToListAsync();

            ViewBag.PendingResultConsentRequestIds = pendingResultConsentIds;
            ViewBag.RecentResultConsentRequestIds = recentResultConsentIds;
            ViewBag.HasAnyPastRequests = hasAnyPastRequests;
            ViewBag.HasRestrictedPastRequests = hasRestrictedPastRequests;
            ViewBag.RestrictedPastRequests = restrictedPastRequests;
            ViewBag.HasPendingConsentRequest = hasPendingConsentRequest;
            ViewBag.HasRecentConsentRequest = await _context.ConsentLogs.AsNoTracking()
                .AnyAsync(l => l.PatientId == id && l.DoctorId == doctorId &&
                    l.Action == "Requested" && l.ActionDate >= DateTime.Now.AddHours(-24));
            ViewBag.CanRegeneratePatientPassword = isCreatedByCurrentDoctor && patient.MustChangePassword;

            return View(new DoctorPatientDetailsViewModel
            {
                Patient = patient,
                CanRecordNewCare = true,
                CanViewPreviousMedicalHistory = canViewPriorHistory,
                HasHiddenProtectedRecords = hasHiddenProtectedRecords,
                MedicalHistoryConsentStatus = medicalHistoryConsent?.Status ?? "NotRequested",
                ClinicalEntries = clinicalEntries,
                Conditions = conditions,
                Allergies = allergies,
                Medications = medications,
                IsCreatedByCurrentDoctor = isCreatedByCurrentDoctor,
                HasCurrentDoctorRequests = hasCurrentDoctorRequests,
                HasActiveConsent = hasActiveConsent,
                HasHiddenReleasedRequests = hasRestrictedPastRequests,
                PastTestRequests = pastRequests
            });
        }

        // ============================================================
        // REQUEST CONSENT FOR ONE SPECIFIC RELEASED REQUEST
        // ============================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestPatientConsent(
            int patientId, string? idNumber, int testRequestId)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.PatientId == patientId);
            if (patient == null) return NotFound();

            var related = patient.CreatedByDoctorId == doctor.DoctorId ||
                await _context.TestRequests.AsNoTracking().AnyAsync(r =>
                    r.PatientId == patientId && r.DoctorId == doctor.DoctorId);
            var hasExistingGrant = await _context.TestRequestAccesses.AsNoTracking()
                .AnyAsync(a => a.PatientId == patientId && a.DoctorId == doctor.DoctorId &&
                    a.Status == AccessStatus.Active && a.TestRequestDetailId != null);
            var verified = await _context.VerifiedDoctorPatientAccesses.AsNoTracking()
                .AnyAsync(v => v.PatientId == patientId && v.DoctorId == doctor.DoctorId);
            if (!related && !hasExistingGrant && !verified &&
                (string.IsNullOrWhiteSpace(idNumber) || patient.IDNumber != idNumber.Trim()))
                return NotFound();
            IActionResult Back() => RedirectToAction(nameof(PatientDetails),
                new { id = patientId, idNumber = patient.IDNumber });

            // Enforced server side: correct patient, other doctor, at least one
            // released/completed/verified result which is NOT already shared.
            var target = await _context.TestRequests.AsNoTracking()
                .Where(r => r.TestRequestId == testRequestId &&
                    r.PatientId == patientId && r.DoctorId != doctor.DoctorId &&
                    r.TestRequestDetails.Any(d => d.ReleasedToPatient &&
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        !r.AccessGrants.Any(a => a.DoctorId == doctor.DoctorId &&
                            a.Status == AccessStatus.Active &&
                            a.TestRequestDetailId == d.TestRequestDetailId)))
                .Select(r => new { r.TestRequestId, r.RequestNumber }).FirstOrDefaultAsync();
            if (target == null)
            {
                TempData["WarningMessage"] =
                    "No additional released results from this request are available for consent.";
                return Back();
            }

            // Requests/cooldown apply to this request only, not the whole patient.
            var pending = await _context.Notifications.AsNoTracking().AnyAsync(n =>
                n.PatientId == patientId && n.DoctorId == doctor.DoctorId &&
                n.TestRequestId == testRequestId &&
                n.NotificationType == "ConsentRequest" && n.Status == "Pending");
            if (pending)
            {
                TempData["WarningMessage"] = "Consent for this request is awaiting the patient's response.";
                return Back();
            }
            var recentlyRequested = await _context.ConsentLogs.AsNoTracking().AnyAsync(l =>
                l.PatientId == patientId && l.DoctorId == doctor.DoctorId &&
                l.TestRequestId == testRequestId && l.Action == "Requested" &&
                l.ActionDate >= DateTime.Now.AddHours(-24) &&
                !_context.ConsentLogs.Any(c => c.PatientId == l.PatientId &&
                    c.DoctorId == l.DoctorId && c.TestRequestId == l.TestRequestId &&
                    c.Action == "Cancelled" && c.ActionDate >= l.ActionDate));
            if (recentlyRequested)
            {
                TempData["WarningMessage"] = "Consent was already requested for this request within 24 hours.";
                return Back();
            }

            var note = $"Dr. {doctor.FirstName} {doctor.LastName} requested permission " +
                $"to see released results from request {target.RequestNumber}.";
            _context.Notifications.Add(new Notification
            {
                PatientId = patientId,
                DoctorId = doctor.DoctorId,
                TestRequestId = testRequestId,
                NotificationType = "ConsentRequest",
                Status = "Pending",
                DoctorsNote = note,
                DateSent = DateTime.Now
            });
            _context.ConsentLogs.Add(new ConsentLog
            {
                PatientId = patientId,
                DoctorId = doctor.DoctorId,
                TestRequestId = testRequestId,
                Action = "Requested",
                Details = note,
                ActionDate = DateTime.Now,
                PerformedBy = doctor.Email,
                SharedTestDetails = "No tests shared; awaiting patient consent"
            });
            await _context.SaveChangesAsync();

            try
            {
                var patientName = System.Net.WebUtility.HtmlEncode(patient.FirstName + " " + patient.LastName);
                var doctorName = System.Net.WebUtility.HtmlEncode("Dr. " + doctor.FirstName + " " + doctor.LastName);
                var requestNumber = System.Net.WebUtility.HtmlEncode(target.RequestNumber);
                var emailBody = $"""
                    <h2>Doctor consent request</h2>
                    <p>Dear {patientName},</p>
                    <p>{doctorName} has requested access to released results from request
                       <strong>{requestNumber}</strong>.</p>
                    <p>Sign in and open <strong>Doctor Access &amp; Consent</strong> to choose
                       which completed, verified and released results to share.</p>
                    <p>No results have been shared automatically. You can decline the request.</p>
                    """;
                await _emailService.SendEmailAsync(patient.Email,
                    $"Doctor consent request - {target.RequestNumber}", emailBody);
                TempData["SuccessMessage"] = $"Consent requested for {target.RequestNumber}. The patient was notified.";
            }
            catch
            {
                TempData["WarningMessage"] = "Consent saved in the patient app, but its email could not be sent.";
            }
            return Back();
        }

        // ============================================================
        // CANCEL A PENDING CONSENT REQUEST FOR ONE TEST REQUEST.
        // Cancel the request, NOT any result access already granted.
        // ============================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelPatientConsent(int patientId, int testRequestId)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();

            var request = await _context.TestRequests.AsNoTracking()
                .Where(r => r.TestRequestId == testRequestId &&
                    r.PatientId == patientId && r.DoctorId != doctor.DoctorId)
                .Select(r => new { r.RequestNumber })
                .FirstOrDefaultAsync();
            if (request == null) return NotFound();

            // Only this doctor's still-PENDING consent notifications for
            // this exact request can be cancelled. Other doctors and
            // other test requests must be unaffected.
            var pending = await _context.Notifications
                .Where(n => n.PatientId == patientId && n.DoctorId == doctor.DoctorId &&
                    n.TestRequestId == testRequestId &&
                    n.NotificationType == "ConsentRequest" && n.Status == "Pending")
                .ToListAsync();
            if (pending.Count == 0)
            {
                TempData["WarningMessage"] =
                    "There is no pending consent request to cancel. The patient may have already responded.";
                return RedirectToAction(nameof(PatientDetails), new { id = patientId });
            }

            foreach (var notification in pending)
                notification.Status = "Cancelled";

            // Preserve the audit history; do not delete notifications,
            // previous Requested logs or patient-approved access grants.
            _context.ConsentLogs.Add(new ConsentLog
            {
                PatientId = patientId,
                DoctorId = doctor.DoctorId,
                TestRequestId = testRequestId,
                Action = "Cancelled",
                Details = $"Dr. {doctor.FirstName} {doctor.LastName} cancelled the pending " +
                          $"consent request for {request.RequestNumber}.",
                ActionDate = DateTime.Now,
                PerformedBy = doctor.Email,
                SharedTestDetails = "Consent request cancelled; existing grants unchanged"
            });
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] =
                $"Consent request for {request.RequestNumber} was cancelled.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // ============================================================
        // CANCEL PENDING MEDICAL-HISTORY CONSENT
        // The Pending row is removed; a separate ConsentLog retains
        // the audit event. This does not delete previously granted access.
        // ============================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelProtectedRecordsConsent(int patientId)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();

            var patientExists = await _context.Patients.AsNoTracking()
                .AnyAsync(p => p.PatientId == patientId);
            if (!patientExists) return NotFound();

            var logger = HttpContext.RequestServices
                .GetRequiredService<ILogger<DoctorController>>();

            try
            {
                // Keep cancellation, notification closure and the audit log
                // atomic. Never change a patient-approved consent record.
                await using var transaction =
                    await _context.Database.BeginTransactionAsync();

                // The school's CK_MHC_Status constraint rejects the earlier
                // stored value "NotRequested" (and may reject "Declined").
                // Absence of an unanswered consent row is already represented
                // as "NotRequested" by PatientDetails(), so remove ONLY the
                // pending row; record the cancellation in ConsentLogs below.
                // The conditional DELETE also protects approvals that happen
                // between page loading and the doctor's cancellation click.
                var removed = await _context.MedicalHistoryConsents
                    .Where(c => c.PatientId == patientId &&
                                c.DoctorId == doctor.DoctorId &&
                                c.Status == "Pending")
                    .ExecuteDeleteAsync();

                if (removed == 0)
                {
                    await transaction.RollbackAsync();
                    TempData["WarningMessage"] =
                        "There is no pending medical-history consent request to cancel. " +
                        "The patient may have already responded.";
                    return RedirectToAction(nameof(PatientDetails), new { id = patientId });
                }

                // Never cancel lab-result consent notifications, which are
                // managed separately by the request-specific cancellation.
                var historyNotifications = await _context.Notifications
                    .Where(n => n.PatientId == patientId &&
                                n.DoctorId == doctor.DoctorId &&
                                n.TestRequestId == null &&
                                n.Status == "Pending" &&
                                (n.NotificationType == "MedicalHistoryConsentRequest" ||
                                 n.NotificationType == "MedicalHistoryConsent" ||
                                 n.NotificationType == "MedicalHistoryRequest" ||
                                 n.NotificationType == "MedicalHistoryAccessRequest" ||
                                 n.NotificationType == "ProtectedRecordsConsentRequest" ||
                                 n.NotificationType == "ProtectedRecordsConsent"))
                    .ToListAsync();

                foreach (var notification in historyNotifications)
                    notification.Status = "Cancelled";

                // Keep the audit event although the pending request row is
                // removed. No patient-granted access is created or revoked.
                _context.ConsentLogs.Add(new ConsentLog
                {
                    PatientId = patientId,
                    DoctorId = doctor.DoctorId,
                    TestRequestId = null,
                    Action = "Cancelled",
                    Details = $"Dr. {doctor.FirstName} {doctor.LastName} withdrew " +
                              "an unanswered medical-history consent request.",
                    ActionDate = DateTime.Now,
                    PerformedBy = doctor.Email,
                    SharedTestDetails = "Medical-history request withdrawn; no records shared"
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    "The pending medical-history consent request was cancelled.";
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Medical-history consent cancellation failed for DoctorId {DoctorId}, PatientId {PatientId}",
                    doctor.DoctorId, patientId);
                TempData["WarningMessage"] =
                    "The consent request could not be cancelled. " +
                    "Please contact the system administrator to check the application logs.";
            }

            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // ============================================================
        // EDIT PATIENT
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> EditPatient(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanManagePatientAsync(id, doctor.DoctorId)) return Forbid();
            var patient = await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.PatientId == id);
            if (patient == null) return NotFound();
            var model = new DoctorCreatePatientViewModel
            {
                FirstName = patient.FirstName,
                LastName = patient.LastName,
                IDNumber = patient.IDNumber,
                PhoneNumber = patient.PhoneNumber,
                Email = patient.Email
            };
            await PopulateMedicalListsAsync(model);
            ViewBag.PatientId = id;
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPatient(int id, DoctorCreatePatientViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanManagePatientAsync(id, doctor.DoctorId)) return Forbid();
            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.PatientId == id);
            if (patient == null) return NotFound();
            DateOnly dateOfBirth = default;
            if (!string.IsNullOrWhiteSpace(model.IDNumber))
            {
                if (!TryGetDateOfBirthFromIdNumber(model.IDNumber.Trim(), out dateOfBirth))
                    ModelState.AddModelError(nameof(model.IDNumber),
                        "The South African ID number contains an invalid date of birth.");
                if (await _context.Patients.AnyAsync(p => p.PatientId != id &&
                    p.IDNumber == model.IDNumber.Trim()))
                    ModelState.AddModelError(nameof(model.IDNumber),
                        "Another patient already uses this South African ID number.");
            }
            if (!string.IsNullOrWhiteSpace(model.Email) &&
                await _context.Patients.AnyAsync(p => p.PatientId != id &&
                    p.Email == model.Email.Trim()))
                ModelState.AddModelError(nameof(model.Email),
                    "Another patient already uses this email address.");
            if (!ModelState.IsValid)
            {
                await PopulateMedicalListsAsync(model);
                ViewBag.PatientId = id;
                return View(model);
            }
            var user = await _userManager.FindByIdAsync(patient.IdentityUserId);
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, "The patient's login account could not be found.");
                await PopulateMedicalListsAsync(model);
                ViewBag.PatientId = id;
                return View(model);
            }
            var newEmail = model.Email.Trim();
            if (!string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
            {
                var existingUser = await _userManager.FindByEmailAsync(newEmail);
                if (existingUser != null && existingUser.Id != user.Id)
                {
                    ModelState.AddModelError(nameof(model.Email),
                        "An account with this email address already exists.");
                    await PopulateMedicalListsAsync(model);
                    ViewBag.PatientId = id;
                    return View(model);
                }
                user.Email = newEmail;
                user.UserName = newEmail;
                user.NormalizedEmail = _userManager.NormalizeEmail(newEmail);
                user.NormalizedUserName = _userManager.NormalizeName(newEmail);
                var emailUpdate = await _userManager.UpdateAsync(user);
                if (!emailUpdate.Succeeded)
                {
                    foreach (var error in emailUpdate.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);
                    await PopulateMedicalListsAsync(model);
                    ViewBag.PatientId = id;
                    return View(model);
                }
            }
            user.PhoneNumber = model.PhoneNumber.Trim();
            var phoneUpdate = await _userManager.UpdateAsync(user);
            if (!phoneUpdate.Succeeded)
            {
                foreach (var error in phoneUpdate.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                await PopulateMedicalListsAsync(model);
                ViewBag.PatientId = id;
                return View(model);
            }
            patient.FirstName = model.FirstName.Trim();
            patient.LastName = model.LastName.Trim();
            patient.IDNumber = model.IDNumber.Trim();
            patient.DOB = dateOfBirth;
            patient.PhoneNumber = model.PhoneNumber.Trim();
            patient.Email = newEmail;
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Patient details were updated successfully.";
            return RedirectToAction(nameof(PatientDetails), new { id });
        }

        // ============================================================
        // CONDITION: category-first selection and authored care
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> AddCondition(int patientId, string? idNumber = null)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(patientId, doctor.DoctorId, idNumber)) return Forbid();
            if (!string.IsNullOrWhiteSpace(idNumber) &&
                await _context.Patients.AsNoTracking().AnyAsync(x =>
                    x.PatientId == patientId && x.IDNumber == idNumber.Trim()))
                await RecordVerifiedDoctorPatientAsync(patientId, doctor.DoctorId);
            if (!await _context.Patients.AnyAsync(p => p.PatientId == patientId)) return NotFound();
            ViewBag.ConditionCategories = await _context.CategoryConditions.AsNoTracking()
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            ViewBag.Conditions = new List<Condition>();
            return View(new DoctorAddPatientConditionViewModel
            {
                PatientId = patientId,
                PatientIdNumber = idNumber,
                DiagnosisDate = DateTime.Today
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetConditionsByCategory(int categoryId)
        {
            var conditions = await _context.Conditions.AsNoTracking()
                .Where(c => c.CategoryConditionId == categoryId && c.IsActive &&
                    c.CategoryCondition.IsActive)
                .OrderBy(c => c.ConditionName)
                .Select(c => new { id = c.ConditionId, name = c.ConditionName }).ToListAsync();
            return Json(conditions);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AddCondition(DoctorAddPatientConditionViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(model.PatientId, doctor.DoctorId, model.PatientIdNumber))
                return Forbid();
            if (!await _context.Patients.AnyAsync(p => p.PatientId == model.PatientId)) return NotFound();
            if (model.CategoryConditionId.HasValue &&
                !await _context.CategoryConditions.AnyAsync(c =>
                    c.CategoryConditionId == model.CategoryConditionId.Value && c.IsActive))
                ModelState.AddModelError(nameof(model.CategoryConditionId),
                    "Please select a valid condition category.");
            if (model.CategoryConditionId.HasValue && model.ConditionId.HasValue &&
                !await _context.Conditions.AnyAsync(c => c.ConditionId == model.ConditionId.Value &&
                    c.CategoryConditionId == model.CategoryConditionId.Value &&
                    c.IsActive && c.CategoryCondition.IsActive))
                ModelState.AddModelError(nameof(model.ConditionId),
                    "Please select a valid condition from the selected category.");
            if (model.ConditionId.HasValue &&
                (await OwnActiveEntryExistsAsync(model.PatientId, doctor.DoctorId, "Condition", model.ConditionId.Value) ||
                 await OwnLegacyItemExistsAsync(model.PatientId, doctor, "Condition", model.ConditionId.Value)))
                ModelState.AddModelError(nameof(model.ConditionId),
                    "An entry for this condition is already recorded in your accessible records. Open Patient Details to reactivate it or add a clinical update.");
            if (model.DiagnosisDate > DateTime.Today)
                ModelState.AddModelError(nameof(model.DiagnosisDate), "Diagnosis date cannot be in the future.");
            if (!ModelState.IsValid)
            {
                ViewBag.ConditionCategories = await _context.CategoryConditions.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                ViewBag.Conditions = model.CategoryConditionId.HasValue
                    ? await _context.Conditions.AsNoTracking().Where(c =>
                        c.CategoryConditionId == model.CategoryConditionId.Value &&
                        c.IsActive && c.CategoryCondition.IsActive).OrderBy(c => c.ConditionName).ToListAsync()
                    : new List<Condition>();
                return View(model);
            }
            return await RecordOwnClinicalEntryAsync(new DoctorClinicalEntry
            {
                RecordType = "Condition",
                CatalogueItemId = model.ConditionId!.Value,
                PatientId = model.PatientId,
                EffectiveDate = model.DiagnosisDate.Date,
                Notes = model.Notes?.Trim()
            }, doctor, model.PatientIdNumber);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeactivateCondition(int patientId, int conditionId, string? reason)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            {
                TempData["WarningMessage"] = "Enter a reason (maximum 1,000 characters).";
                return RedirectToAction(nameof(PatientDetails), new { id = patientId });
            }
            var condition = await _context.PatientConditions.FirstOrDefaultAsync(pc =>
                pc.PatientId == patientId && pc.ConditionId == conditionId && pc.IsActive);
            if (condition == null) return NotFound();
            if (!await CanViewLegacyItemAsync(patientId, doctor, "Condition", conditionId)) return NotFound();
            var before = JsonSerializer.Serialize(condition);
            condition.IsActive = false;
            condition.DiscontinuedDate = DateTime.Now;
            condition.DiscontinuedReason = reason;
            condition.UpdatedDate = DateTime.UtcNow;
            condition.UpdatedBy = doctor.Email;
            _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(patientId, "Condition",
                condition.ConditionId, "Deactivated", doctor, before,
                JsonSerializer.Serialize(condition), DateTime.Today, reason.Trim()));
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Medical condition was marked inactive.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // ============================================================
        // ALLERGY: category-first selection and authored care
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> AddAllergy(int patientId, string? idNumber = null)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(patientId, doctor.DoctorId, idNumber)) return Forbid();
            if (!string.IsNullOrWhiteSpace(idNumber) &&
                await _context.Patients.AsNoTracking().AnyAsync(x =>
                    x.PatientId == patientId && x.IDNumber == idNumber.Trim()))
                await RecordVerifiedDoctorPatientAsync(patientId, doctor.DoctorId);
            if (!await _context.Patients.AnyAsync(p => p.PatientId == patientId)) return NotFound();
            ViewBag.AllergyCategories = await _context.CategoryAllergies.AsNoTracking()
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            ViewBag.Allergies = new List<Allergy>();
            return View(new DoctorAddPatientAllergyViewModel { PatientId = patientId });
        }

        [HttpGet]
        public async Task<IActionResult> GetAllergiesByCategory(int categoryId)
        {
            var allergies = await _context.Allergies.AsNoTracking()
                .Where(a => a.CategoryAllergyId == categoryId && a.IsActive && a.CategoryAllergy.IsActive)
                .OrderBy(a => a.AllergyName)
                .Select(a => new { id = a.AllergyId, name = a.AllergyName }).ToListAsync();
            return Json(allergies);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AddAllergy(DoctorAddPatientAllergyViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(model.PatientId, doctor.DoctorId, model.PatientIdNumber))
                return Forbid();
            if (!await _context.Patients.AnyAsync(p => p.PatientId == model.PatientId)) return NotFound();
            if (model.CategoryAllergyId.HasValue &&
                !await _context.CategoryAllergies.AnyAsync(c =>
                    c.CategoryAllergyId == model.CategoryAllergyId.Value && c.IsActive))
                ModelState.AddModelError(nameof(model.CategoryAllergyId), "Please select a valid allergy category.");
            if (model.CategoryAllergyId.HasValue && model.AllergyId.HasValue &&
                !await _context.Allergies.AnyAsync(a => a.AllergyId == model.AllergyId.Value &&
                    a.CategoryAllergyId == model.CategoryAllergyId.Value &&
                    a.IsActive && a.CategoryAllergy.IsActive))
                ModelState.AddModelError(nameof(model.AllergyId),
                    "Please select a valid allergy from the selected category.");
            if (model.AllergyId.HasValue &&
                (await OwnActiveEntryExistsAsync(model.PatientId, doctor.DoctorId, "Allergy", model.AllergyId.Value) ||
                 await OwnLegacyItemExistsAsync(model.PatientId, doctor, "Allergy", model.AllergyId.Value)))
                ModelState.AddModelError(nameof(model.AllergyId),
                    "An entry for this allergy is already recorded in your accessible records. Open Patient Details to reactivate it or add a clinical update.");
            if (model.FirstReactionDate.HasValue && model.FirstReactionDate.Value.Date > DateTime.Today)
                ModelState.AddModelError(nameof(model.FirstReactionDate), "First reaction date cannot be in the future.");
            if (!ModelState.IsValid)
            {
                ViewBag.AllergyCategories = await _context.CategoryAllergies.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                ViewBag.Allergies = model.CategoryAllergyId.HasValue
                    ? await _context.Allergies.AsNoTracking().Where(a =>
                        a.CategoryAllergyId == model.CategoryAllergyId.Value &&
                        a.IsActive && a.CategoryAllergy.IsActive).OrderBy(a => a.AllergyName).ToListAsync()
                    : new List<Allergy>();
                return View(model);
            }
            return await RecordOwnClinicalEntryAsync(new DoctorClinicalEntry
            {
                RecordType = "Allergy",
                CatalogueItemId = model.AllergyId!.Value,
                PatientId = model.PatientId,
                EffectiveDate = model.FirstReactionDate?.Date ?? DateTime.Today,
                Severity = model.Severity,
                ReactionDescription = model.ReactionDescription?.Trim(),
                FirstReactionDate = model.FirstReactionDate
            }, doctor, model.PatientIdNumber);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeactivateAllergy(int patientId, int allergyId, string? reason)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            {
                TempData["WarningMessage"] = "Enter a reason (maximum 1,000 characters).";
                return RedirectToAction(nameof(PatientDetails), new { id = patientId });
            }
            var allergy = await _context.PatientAllergies.FirstOrDefaultAsync(pa =>
                pa.PatientId == patientId && pa.AllergyId == allergyId && pa.IsActive);
            if (allergy == null) return NotFound();
            if (!await CanViewLegacyItemAsync(patientId, doctor, "Allergy", allergyId)) return NotFound();
            var before = JsonSerializer.Serialize(allergy);
            allergy.IsActive = false;
            allergy.DeactivatedDate = DateTime.Now;
            allergy.DeactivatedReason = reason;
            allergy.UpdatedDate = DateTime.UtcNow;
            allergy.UpdatedBy = doctor.Email;
            _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(patientId, "Allergy",
                allergy.AllergyId, "Deactivated", doctor, before,
                JsonSerializer.Serialize(allergy), DateTime.Today, reason.Trim()));
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Patient allergy was marked inactive.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // ============================================================
        // MEDICATION: category-first selection and authored care
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> AddMedication(
            int patientId, string? idNumber = null, long? restartEntryId = null)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(patientId, doctor.DoctorId, idNumber)) return Forbid();
            if (!string.IsNullOrWhiteSpace(idNumber) &&
                await _context.Patients.AsNoTracking().AnyAsync(x =>
                    x.PatientId == patientId && x.IDNumber == idNumber.Trim()))
                await RecordVerifiedDoctorPatientAsync(patientId, doctor.DoctorId);
            if (!await _context.Patients.AnyAsync(p => p.PatientId == patientId)) return NotFound();
            ViewBag.MedicationCategories = await _context.CategoryMedications.AsNoTracking()
                .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
            ViewBag.Medications = new List<Medication>();
            var model = new DoctorAddPatientMedicationViewModel
            {
                PatientId = patientId,
                PatientIdNumber = idNumber,
                StartDate = DateTime.Today
            };
            if (restartEntryId.HasValue)
            {
                var previous = await _context.DoctorClinicalEntries.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.DoctorClinicalEntryId == restartEntryId.Value &&
                        e.PatientId == patientId &&
                        (e.DoctorId == doctor.DoctorId ||
                         _context.MedicalHistoryConsents.Any(mc => mc.PatientId == patientId &&
                             mc.DoctorId == doctor.DoctorId && mc.Status == "Granted")) &&
                        e.RecordType == "Medication" &&
                        (!e.IsActive || (e.EndDate.HasValue && e.EndDate.Value.Date < DateTime.Today)));
                if (previous == null) return NotFound();
                var medication = await _context.Medications.AsNoTracking()
                    .FirstOrDefaultAsync(m => m.MedicationId == previous.CatalogueItemId && m.IsActive);
                if (medication == null) return NotFound();
                model.MedicationId = medication.MedicationId;
                model.CategoryMedicationId = medication.CategoryMedicationId;
                model.Dosage = previous.Dosage ?? "";
                model.Frequency = previous.Frequency ?? "";
                model.Timing = previous.Timing;
                model.StartDate = DateTime.Today;
                model.EndDate = null;
                model.Notes = null;
                ViewBag.Medications = await _context.Medications.AsNoTracking()
                    .Where(m => m.CategoryMedicationId == medication.CategoryMedicationId && m.IsActive)
                    .OrderBy(m => m.MedicationName).ToListAsync();
                ViewBag.RestartFromOwnEntry = true;
            }
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetMedicationsByCategory(int categoryId)
        {
            var medications = await _context.Medications.AsNoTracking()
                .Where(m => m.CategoryMedicationId == categoryId && m.IsActive && m.CategoryMedication.IsActive)
                .OrderBy(m => m.MedicationName)
                .Select(m => new { id = m.MedicationId, name = m.MedicationName }).ToListAsync();
            return Json(medications);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMedication(DoctorAddPatientMedicationViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanRecordCareForPatientAsync(model.PatientId, doctor.DoctorId, model.PatientIdNumber))
                return Forbid();
            if (!await _context.Patients.AnyAsync(p => p.PatientId == model.PatientId)) return NotFound();
            if (model.CategoryMedicationId.HasValue &&
                !await _context.CategoryMedications.AnyAsync(c =>
                    c.CategoryMedicationId == model.CategoryMedicationId.Value && c.IsActive))
                ModelState.AddModelError(nameof(model.CategoryMedicationId),
                    "Please select a valid medication category.");
            if (model.CategoryMedicationId.HasValue && model.MedicationId.HasValue &&
                !await _context.Medications.AnyAsync(m => m.MedicationId == model.MedicationId.Value &&
                    m.CategoryMedicationId == model.CategoryMedicationId.Value &&
                    m.IsActive && m.CategoryMedication.IsActive))
                ModelState.AddModelError(nameof(model.MedicationId),
                    "Please select a valid medication from the selected category.");
            if (model.MedicationId.HasValue &&
                (await OwnActiveEntryExistsAsync(model.PatientId, doctor.DoctorId, "Medication", model.MedicationId.Value) ||
                 await OwnLegacyItemExistsAsync(model.PatientId, doctor, "Medication", model.MedicationId.Value)))
                ModelState.AddModelError(nameof(model.MedicationId),
                    "An entry for this medication is already recorded in your accessible records. Use Restart Medication if the prior course has ended.");
            if (model.EndDate.HasValue && model.EndDate.Value < model.StartDate)
                ModelState.AddModelError(nameof(model.EndDate), "End date cannot be earlier than the start date.");
            if (!ModelState.IsValid)
            {
                ViewBag.MedicationCategories = await _context.CategoryMedications.AsNoTracking()
                    .Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
                ViewBag.Medications = model.CategoryMedicationId.HasValue
                    ? await _context.Medications.AsNoTracking().Where(m =>
                        m.CategoryMedicationId == model.CategoryMedicationId.Value &&
                        m.IsActive && m.CategoryMedication.IsActive).OrderBy(m => m.MedicationName).ToListAsync()
                    : new List<Medication>();
                return View(model);
            }
            return await RecordOwnClinicalEntryAsync(new DoctorClinicalEntry
            {
                RecordType = "Medication",
                CatalogueItemId = model.MedicationId!.Value,
                PatientId = model.PatientId,
                EffectiveDate = model.StartDate.Date,
                StartDate = model.StartDate.Date,
                EndDate = model.EndDate?.Date,
                Dosage = model.Dosage?.Trim(),
                Frequency = model.Frequency?.Trim(),
                Timing = model.Timing?.Trim(),
                Notes = model.Notes?.Trim()
            }, doctor, model.PatientIdNumber);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DiscontinueMedication(int patientId, int medicationId, string? reason)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            if (!await CanManageHistoricalPatientAsync(patientId, doctor.DoctorId)) return Forbid();
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            {
                TempData["WarningMessage"] = "Enter a reason (maximum 1,000 characters).";
                return RedirectToAction(nameof(PatientDetails), new { id = patientId });
            }
            var medication = await _context.PatientMedications.FirstOrDefaultAsync(pm =>
                pm.PatientId == patientId && pm.MedicationId == medicationId && pm.IsActive &&
                pm.StartDate.Date <= DateTime.Today &&
                (!pm.EndDate.HasValue || pm.EndDate.Value.Date >= DateTime.Today));
            if (medication == null) return NotFound();
            if (!await CanViewLegacyItemAsync(patientId, doctor, "Medication", medicationId)) return NotFound();
            var before = JsonSerializer.Serialize(medication);
            medication.IsActive = false;
            medication.EndDate = DateTime.Now;
            medication.DiscontinuedDate = DateTime.Now;
            medication.DiscontinuedReason = reason;
            var course = await _context.PatientMedicationCourses.SingleOrDefaultAsync(c =>
                c.PatientId == patientId && c.MedicationId == medicationId && c.IsCurrent);
            if (course == null)
            {
                TempData["ErrorMessage"] = "The current medication course is missing. " +
                    "Ask an administrator to verify the clinical-history database setup; no changes were saved.";
                return RedirectToAction(nameof(PatientDetails), new { id = patientId });
            }
            course.IsDiscontinued = true;
            course.DiscontinuedUtc = DateTime.UtcNow;
            course.DiscontinuedByDoctorId = doctor.DoctorId;
            course.DiscontinuedReason = reason.Trim();
            medication.UpdatedDate = DateTime.UtcNow;
            medication.UpdatedBy = doctor.Email;
            _context.PatientClinicalHistoryEvents.Add(NewHistoryEvent(patientId, "Medication",
                medication.MedicationId, "Discontinued", doctor, before,
                JsonSerializer.Serialize(medication), DateTime.Today, reason.Trim()));
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Medication was discontinued successfully.";
            return RedirectToAction(nameof(PatientDetails), new { id = patientId });
        }

        // ============================================================
        // TEST REQUEST PATIENT CONTEXT (never leak ungranted history)
        // ============================================================
        private async Task<DoctorTestRequestPatientContextViewModel?>
            BuildTestRequestPatientContextAsync(int patientId, int doctorId)
        {
            var patient = await _context.Patients.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PatientId == patientId);
            if (patient == null) return null;
            var mayViewHistory = await CanViewPriorMedicalHistoryAsync(patientId, doctorId);
            var ownEmail = await _context.Doctors.AsNoTracking()
                .Where(d => d.DoctorId == doctorId).Select(d => d.Email).FirstOrDefaultAsync();

            var legacyConditions = await _context.PatientConditions.AsNoTracking()
                .Where(pc => pc.PatientId == patientId && pc.IsActive &&
                    (mayViewHistory || (ownEmail != null && pc.CreatedBy == ownEmail)))
                .Select(pc => pc.Condition.ConditionName).ToListAsync();
            var episodeConditions = await _context.DoctorClinicalEntries.AsNoTracking()
                .Where(e => e.PatientId == patientId && (mayViewHistory || e.DoctorId == doctorId) &&
                    e.RecordType == "Condition" && e.IsActive)
                .Join(_context.Conditions, e => e.CatalogueItemId, c => c.ConditionId,
                    (e, c) => c.ConditionName).ToListAsync();
            var conditions = legacyConditions.Concat(episodeConditions).Distinct().OrderBy(x => x).ToList();

            var legacyAllergyRows = await _context.PatientAllergies.AsNoTracking()
                .Where(a => a.PatientId == patientId && a.IsActive &&
                    (mayViewHistory || (ownEmail != null && a.CreatedBy == ownEmail)))
                .Select(a => new { Name = a.Allergy.AllergyName, a.Severity }).ToListAsync();
            var episodeAllergyRows = await _context.DoctorClinicalEntries.AsNoTracking()
                .Where(e => e.PatientId == patientId && e.RecordType == "Allergy" && e.IsActive &&
                    (mayViewHistory || e.DoctorId == doctorId))
                .Join(_context.Allergies, e => e.CatalogueItemId, a => a.AllergyId,
                    (e, a) => new { Name = a.AllergyName, e.Severity }).ToListAsync();
            var allergies = legacyAllergyRows.Select(a => new DoctorTestRequestAllergySummary
            {
                Name = a.Name,
                Severity = a.Severity.ToString()
            }).Concat(episodeAllergyRows.Select(a => new DoctorTestRequestAllergySummary
            {
                Name = a.Name,
                Severity = a.Severity?.ToString() ?? "Unknown"
            })).GroupBy(a => new { a.Name, a.Severity }).Select(g => g.First())
                .OrderBy(a => a.Name).ToList();

            var today = DateTime.Today;
            var legacyMedicationRows = await _context.PatientMedications.AsNoTracking()
                .Where(m => m.PatientId == patientId && m.IsActive &&
                    (m.EndDate == null || m.EndDate >= today) &&
                    (mayViewHistory || (ownEmail != null && m.CreatedBy == ownEmail)))
                .Select(m => new { Name = m.Medication.MedicationName, m.Dosage, m.Frequency }).ToListAsync();
            var episodeMedicationRows = await _context.DoctorClinicalEntries.AsNoTracking()
                .Where(e => e.PatientId == patientId && e.RecordType == "Medication" && e.IsActive &&
                    (e.EndDate == null || e.EndDate >= today) &&
                    (mayViewHistory || e.DoctorId == doctorId))
                .Join(_context.Medications, e => e.CatalogueItemId, m => m.MedicationId,
                    (e, m) => new { Name = m.MedicationName, e.Dosage, e.Frequency }).ToListAsync();
            var medications = legacyMedicationRows.Select(m => new DoctorTestRequestMedicationSummary
            {
                Name = m.Name,
                Dosage = m.Dosage ?? "",
                Frequency = m.Frequency ?? ""
            }).Concat(episodeMedicationRows.Select(m => new DoctorTestRequestMedicationSummary
            {
                Name = m.Name,
                Dosage = m.Dosage ?? "",
                Frequency = m.Frequency ?? ""
            })).GroupBy(m => new { m.Name, m.Dosage, m.Frequency }).Select(g => g.First())
                .OrderBy(m => m.Name).ToList();

            var pastRequests = await _context.TestRequests.AsNoTracking()
                .Where(r => r.PatientId == patientId &&
                    (r.DoctorId == doctorId ||
                     r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                         a.Status == AccessStatus.Active &&
                         a.TestRequestDetailId != null &&
                         a.TestRequestDetail!.ReleasedToPatient &&
                         a.TestRequestDetail.VerificationStatus == VerificationStatus.Verified &&
                         a.TestRequestDetail.TestRequestDetailStatus == TestRequestDetailStatus.Completed)))
                .OrderByDescending(r => r.RequestDate)
                .Select(r => new DoctorPatientPastRequestViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    RequestingDoctorName = "Dr. " + r.Doctor.FirstName + " " + r.Doctor.LastName,
                    Status = r.Status,
                    Urgency = r.Urgency,
                    IsOwnRequest = r.DoctorId == doctorId,
                    CanTrackRequest = r.DoctorId == doctorId &&
                        r.Status != TestRequestStatus.Cancelled &&
                        r.Status != TestRequestStatus.ReleasedbyDoctor,
                    TestNames = r.TestRequestDetails
                        .Where(d => r.DoctorId == doctorId ||
                            (d.ReleasedToPatient &&
                             d.VerificationStatus == VerificationStatus.Verified &&
                             d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                             r.AccessGrants.Any(a => a.DoctorId == doctorId &&
                                 a.Status == AccessStatus.Active &&
                                 a.TestRequestDetailId == d.TestRequestDetailId)))
                        .OrderBy(d => d.TestType.TestName).Select(d => d.TestType.TestName).ToList(),
                    AvailableResultNames = r.TestRequestDetails
                        .Where(d => d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            d.VerificationStatus == VerificationStatus.Verified &&
                            (r.DoctorId == doctorId ||
                             (d.ReleasedToPatient && r.AccessGrants.Any(a =>
                                 a.DoctorId == doctorId && a.Status == AccessStatus.Active &&
                                 a.TestRequestDetailId == d.TestRequestDetailId))))
                        .OrderBy(d => d.TestType.TestName).Select(d => d.TestType.TestName).ToList(),
                    VerifiedResultCount = r.TestRequestDetails.Count(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        (r.DoctorId == doctorId ||
                         (d.ReleasedToPatient && r.AccessGrants.Any(a =>
                             a.DoctorId == doctorId && a.Status == AccessStatus.Active &&
                             a.TestRequestDetailId == d.TestRequestDetailId)))),
                    ReleasedResultCount = r.TestRequestDetails.Count(d =>
                        d.ReleasedToPatient &&
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        (r.DoctorId == doctorId || r.AccessGrants.Any(a =>
                            a.DoctorId == doctorId && a.Status == AccessStatus.Active &&
                            a.TestRequestDetailId == d.TestRequestDetailId))),
                    CanViewResults = r.TestRequestDetails.Any(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        (r.DoctorId == doctorId ||
                         (d.ReleasedToPatient && r.AccessGrants.Any(a =>
                             a.DoctorId == doctorId && a.Status == AccessStatus.Active &&
                             a.TestRequestDetailId == d.TestRequestDetailId))))
                }).ToListAsync();

            return new DoctorTestRequestPatientContextViewModel
            {
                PatientId = patient.PatientId,
                FullName = patient.FirstName + " " + patient.LastName,
                IDNumber = patient.IDNumber,
                DOB = patient.DOB,
                Age = patient.Age,
                PhoneNumber = patient.PhoneNumber,
                Email = patient.Email,
                MedicalConditions = conditions,
                Allergies = allergies,
                CurrentMedications = medications,
                PastTestRequests = pastRequests
            };
        }

        [HttpGet]
        public async Task<IActionResult> GetPatientTestRequestContext(int patientId, string idNumber)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var matches = !string.IsNullOrWhiteSpace(idNumber) &&
                await _context.Patients.AsNoTracking().AnyAsync(p =>
                    p.PatientId == patientId && p.IDNumber == idNumber.Trim());
            if (!matches) return NotFound();
            var context = await BuildTestRequestPatientContextAsync(patientId, doctor.DoctorId);
            if (context == null) return NotFound();
            return Json(new
            {
                patientId = context.PatientId,
                fullName = context.FullName,
                idNumber = context.IDNumber,
                dob = context.DOB.ToString("dd MMM yyyy"),
                age = context.Age,
                phoneNumber = context.PhoneNumber,
                email = context.Email,
                medicalConditions = context.MedicalConditions,
                allergies = context.Allergies.Select(a => new { name = a.Name, severity = a.Severity }),
                currentMedications = context.CurrentMedications.Select(m => new
                {
                    name = m.Name,
                    dosage = m.Dosage,
                    frequency = m.Frequency
                }),
                pastRequests = context.PastTestRequests.Select(r => new
                {
                    testRequestId = r.TestRequestId,
                    requestNumber = r.RequestNumber,
                    requestDate = r.RequestDate.ToString("dd MMM yyyy"),
                    requestingDoctorName = r.RequestingDoctorName,
                    status = r.Status.ToString(),
                    urgency = r.Urgency.ToString(),
                    testNames = r.TestNames,
                    availableResultNames = r.AvailableResultNames,
                    isOwnRequest = r.IsOwnRequest,
                    canTrackRequest = r.CanTrackRequest,
                    trackUrl = r.CanTrackRequest
                        ? Url.Action(nameof(TestRequestDetails), "Doctor", new { id = r.TestRequestId }) : null,
                    verifiedResultCount = r.VerifiedResultCount,
                    releasedResultCount = r.ReleasedResultCount,
                    canViewResults = r.CanViewResults,
                    resultUrl = r.CanViewResults
                        ? Url.Action(nameof(ResultDetails), "Doctor", new { id = r.TestRequestId }) : null
                })
            });
        }

        private async Task PopulateTestRequestListsAsync(DoctorCreateTestRequestViewModel model, int doctorId)
        {
            model.AvailablePatients = await _context.Patients.AsNoTracking()
                .Where(p => p.CreatedByDoctorId == doctorId ||
                    p.TestRequests.Any(r => r.DoctorId == doctorId) ||
                    p.PatientId == model.PatientId)
                .OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
                .Select(p => new DoctorPatientOptionViewModel
                {
                    PatientId = p.PatientId,
                    FullName = p.FirstName + " " + p.LastName,
                    IDNumber = p.IDNumber
                }).ToListAsync();
            model.AvailableTestCategories = await _context.TestCategories.AsNoTracking()
                .Where(c => c.IsActive && c.TestTypes.Any(t => t.IsActive && t.SampleType.IsActive))
                .OrderBy(c => c.CategoryName)
                .Select(c => new DoctorTestCategoryOptionViewModel
                {
                    TestCategoryId = c.TestCategoryId,
                    CategoryName = c.CategoryName
                }).ToListAsync();
            model.AvailableTestTypes = await _context.TestTypes.AsNoTracking()
                .Where(t => t.IsActive && t.TestCategory.IsActive && t.SampleType.IsActive)
                .OrderBy(t => t.TestCategory.CategoryName).ThenBy(t => t.TestName)
                .Select(t => new DoctorTestTypeOptionViewModel
                {
                    TestTypeId = t.TestTypeId,
                    TestName = t.TestName,
                    TestCategoryId = t.TestCategoryId,
                    CategoryName = t.TestCategory.CategoryName,
                    SampleTypeId = t.SampleTypeId,
                    SampleTypeName = t.SampleType.SampleTypeName,
                    TurnAroundTime = t.TurnAroundTime
                }).ToListAsync();
            if (model.PatientId > 0)
            {
                model.PatientContext = await BuildTestRequestPatientContextAsync(model.PatientId, doctorId);
                if (model.PatientContext != null)
                    model.PatientIDNumber = model.PatientContext.IDNumber;
            }
        }

        private async Task<string> GenerateRequestNumberAsync()
        {
            string requestNumber;
            do
            {
                requestNumber = $"TR-{DateTime.Now:yyyyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}";
            }
            while (await _context.TestRequests.AnyAsync(r => r.RequestNumber == requestNumber));
            return requestNumber;
        }

        [HttpGet]
        public async Task<IActionResult> CreateTestRequest(int? patientId, string? idNumber = null)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var model = new DoctorCreateTestRequestViewModel { Urgency = TestRequestUrgency.Routine };
            if (patientId.HasValue)
            {
                var patient = await _context.Patients.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.PatientId == patientId.Value);
                if (patient == null) return NotFound();
                var isRelated = patient.CreatedByDoctorId == doctor.DoctorId ||
                    await _context.TestRequests.AsNoTracking().AnyAsync(r =>
                        r.PatientId == patient.PatientId && r.DoctorId == doctor.DoctorId) ||
                    await _context.TestRequestAccesses.AsNoTracking().AnyAsync(a =>
                        a.PatientId == patient.PatientId && a.DoctorId == doctor.DoctorId &&
                        a.Status == AccessStatus.Active) ||
                    await _context.VerifiedDoctorPatientAccesses.AsNoTracking().AnyAsync(v =>
                        v.PatientId == patient.PatientId && v.DoctorId == doctor.DoctorId);
                if (!isRelated && (string.IsNullOrWhiteSpace(idNumber) ||
                    !string.Equals(patient.IDNumber, idNumber.Trim(), StringComparison.Ordinal)))
                    return NotFound();
                if (!string.IsNullOrWhiteSpace(idNumber) && patient.IDNumber == idNumber.Trim())
                    await RecordVerifiedDoctorPatientAsync(patient.PatientId, doctor.DoctorId);
                model.PatientId = patient.PatientId;
                model.PatientIDNumber = patient.IDNumber;
            }
            await PopulateTestRequestListsAsync(model, doctor.DoctorId);
            return View(model);
        }

        // Every selected test requires one matching sample and unique barcode.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTestRequest(DoctorCreateTestRequestViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var patient = await _context.Patients.FirstOrDefaultAsync(p =>
                p.PatientId == model.PatientId &&
                !string.IsNullOrWhiteSpace(model.PatientIDNumber) &&
                p.IDNumber == model.PatientIDNumber.Trim());
            if (patient == null)
                ModelState.AddModelError(nameof(model.PatientId), "Please select a valid patient.");

            model.SelectedTestTypeIds ??= new List<int>();
            var selectedTestIds = model.SelectedTestTypeIds.Distinct().ToList();
            if (!selectedTestIds.Any())
                ModelState.AddModelError(nameof(model.SelectedTestTypeIds),
                    "At least one test type must be selected.");
            var selectedTestTypes = await _context.TestTypes
                .Where(t => selectedTestIds.Contains(t.TestTypeId) && t.IsActive &&
                    t.TestCategory.IsActive && t.SampleType.IsActive)
                .Include(t => t.SampleType).Include(t => t.TestCategory)
                .OrderBy(t => t.TestName).ToListAsync();
            if (selectedTestTypes.Count != selectedTestIds.Count)
                ModelState.AddModelError(nameof(model.SelectedTestTypeIds),
                    "One or more selected test types are invalid or inactive.");

            model.Samples ??= new List<DoctorSampleInputViewModel>();
            foreach (var testType in selectedTestTypes)
            {
                var matches = model.Samples.Where(s => s.TestTypeId == testType.TestTypeId).ToList();
                if (matches.Count != 1)
                {
                    ModelState.AddModelError(nameof(model.Samples),
                        $"Exactly one {testType.SampleType.SampleTypeName} sample is required for {testType.TestName}.");
                    continue;
                }
                var sample = matches[0];
                if (sample.SampleTypeId != testType.SampleTypeId)
                    ModelState.AddModelError(nameof(model.Samples),
                        $"The sample type for {testType.TestName} does not match the configured test requirement.");
                if (string.IsNullOrWhiteSpace(sample.SampleBarcode))
                    ModelState.AddModelError(nameof(model.Samples),
                        $"A barcode is required for the {testType.TestName} sample.");
            }
            if (model.Samples.Any(s => !selectedTestIds.Contains(s.TestTypeId)))
                ModelState.AddModelError(nameof(model.Samples),
                    "One or more submitted samples do not belong to a selected test.");
            var barcodes = model.Samples.Where(s => !string.IsNullOrWhiteSpace(s.SampleBarcode))
                .Select(s => s.SampleBarcode.Trim()).ToList();
            if (barcodes.GroupBy(b => b, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                ModelState.AddModelError(nameof(model.Samples),
                    "Every test must have its own sample and every sample barcode must be different.");
            foreach (var barcode in barcodes)
                if (barcode.Length > 13)
                    ModelState.AddModelError(nameof(model.Samples),
                        $"Barcode '{barcode}' cannot exceed 13 characters.");
            if (barcodes.Any())
            {
                var existingBarcode = await _context.Samples.AsNoTracking()
                    .Where(s => barcodes.Contains(s.SampleBarcode))
                    .Select(s => s.SampleBarcode).FirstOrDefaultAsync();
                if (existingBarcode != null)
                    ModelState.AddModelError(nameof(model.Samples),
                        $"Sample barcode '{existingBarcode}' already exists in the system.");
            }
            if (!ModelState.IsValid)
            {
                await PopulateTestRequestListsAsync(model, doctor.DoctorId);
                return View(model);
            }

            var requestNumber = await GenerateRequestNumberAsync();
            var testRequest = new TestRequest
            {
                DoctorId = doctor.DoctorId,
                PatientId = patient!.PatientId,
                RequestNumber = requestNumber,
                RequestDate = DateTime.Now,
                Urgency = model.Urgency,
                ClinicalNotes = string.IsNullOrWhiteSpace(model.ClinicalNotes) ? null : model.ClinicalNotes.Trim(),
                Status = TestRequestStatus.Submitted
            };
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.TestRequests.Add(testRequest);
                await _context.SaveChangesAsync();
                var details = selectedTestTypes.Select(testType => new TestRequestDetail
                {
                    TestRequestId = testRequest.TestRequestId,
                    TestTypeId = testType.TestTypeId,
                    TestRequestDetailStatus = TestRequestDetailStatus.Submitted
                }).ToList();
                _context.TestRequestDetails.AddRange(details);
                await _context.SaveChangesAsync();
                foreach (var testType in selectedTestTypes)
                {
                    var detail = details.Single(d => d.TestTypeId == testType.TestTypeId);
                    var sample = model.Samples.Single(s => s.TestTypeId == testType.TestTypeId);
                    _context.Samples.Add(new Sample
                    {
                        TestRequestId = testRequest.TestRequestId,
                        TestRequestDetailId = detail.TestRequestDetailId,
                        SampleTypeId = testType.SampleTypeId,
                        SampleBarcode = sample.SampleBarcode.Trim(),
                        TechnicianId = null,
                        DateReceived = null
                    });
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError(string.Empty, "The test request could not be submitted.");
                await PopulateTestRequestListsAsync(model, doctor.DoctorId);
                return View(model);
            }
            try
            {
                var testNames = string.Join(", ", selectedTestTypes.Select(t => t.TestName));
                var emailBody = $"""
                    <h2>New Laboratory Test Request</h2>
                    <p>Dear {patient.FirstName} {patient.LastName},</p>
                    <p>A new laboratory test request has been submitted for you by
                       Dr. {doctor.FirstName} {doctor.LastName}.</p>
                    <p><strong>Request Number:</strong> {requestNumber}</p>
                    <p><strong>Request Date:</strong> {testRequest.RequestDate:dd MMMM yyyy HH:mm}</p>
                    <p><strong>Urgency:</strong> {testRequest.Urgency}</p>
                    <p><strong>Requested Tests:</strong> {testNames}</p>
                    <p>You can sign in to the NMHL system to track the request.</p>
                    """;
                await _emailService.SendEmailAsync(patient.Email,
                    $"Laboratory Test Request - {requestNumber}", emailBody);
                TempData["SuccessMessage"] = $"Test request {requestNumber} was submitted successfully. " +
                    "The patient has been notified by email.";
            }
            catch
            {
                TempData["WarningMessage"] = $"Test request {requestNumber} was submitted successfully, " +
                    "but the patient notification email could not be sent.";
            }
            return RedirectToAction(nameof(TestRequestDetails), new { id = testRequest.TestRequestId });
        }

        // ============================================================
        // TEST REQUESTS AND TRACKING
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> TestRequests(
            string? search, TestRequestStatus? status, TestRequestUrgency? urgency)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var query = _context.TestRequests.AsNoTracking()
                .Where(r => r.DoctorId == doctor.DoctorId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                query = query.Where(r => r.RequestNumber.Contains(search) ||
                    r.Patient.FirstName.Contains(search) ||
                    r.Patient.LastName.Contains(search) || r.Patient.IDNumber.Contains(search));
            }
            if (status.HasValue) query = query.Where(r => r.Status == status.Value);
            if (urgency.HasValue) query = query.Where(r => r.Urgency == urgency.Value);
            var requests = await query.OrderByDescending(r => r.RequestDate)
                .Select(r => new DoctorTestRequestListViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    PatientName = r.Patient.FirstName + " " + r.Patient.LastName,
                    PatientIDNumber = r.Patient.IDNumber,
                    Urgency = r.Urgency,
                    Status = r.Status,
                    TestCount = r.TestRequestDetails.Count,
                    SampleCount = r.Samples.Count
                }).ToListAsync();
            ViewBag.Search = search;
            ViewBag.Status = status;
            ViewBag.Urgency = urgency;
            return View(requests);
        }

        [HttpGet]
        public async Task<IActionResult> TestRequestDetails(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.AsNoTracking()
                .Where(r => r.TestRequestId == id && r.DoctorId == doctor.DoctorId)
                .Select(r => new DoctorTestRequestDetailsViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    Urgency = r.Urgency,
                    Status = r.Status,
                    AllTestsCaptured = r.TestRequestDetails.Any() &&
                        r.TestRequestDetails.All(d =>
                            d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            d.ResultValue != null && d.ResultValue != "" &&
                            d.VerificationStatus != VerificationStatus.ToBeReviewed),
                    AllTestsVerified = r.TestRequestDetails.Any() &&
                        r.TestRequestDetails.All(d =>
                            d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            d.VerificationStatus == VerificationStatus.Verified &&
                            d.ResultValue != null && d.ResultValue != ""),
                    ClinicalNotes = r.ClinicalNotes,
                    CancelReason = r.CancelReason,
                    DateCancelled = r.DateCancelled,
                    PatientId = r.PatientId,
                    PatientName = r.Patient.FirstName + " " + r.Patient.LastName,
                    PatientIDNumber = r.Patient.IDNumber,
                    PatientEmail = r.Patient.Email,
                    PatientPhoneNumber = r.Patient.PhoneNumber,
                    Tests = r.TestRequestDetails.OrderBy(d => d.TestType.TestName)
                        .Select(d => new DoctorRequestedTestViewModel
                        {
                            TestRequestDetailId = d.TestRequestDetailId,
                            TestTypeId = d.TestTypeId,
                            TestName = d.TestType.TestName,
                            CategoryName = d.TestType.TestCategory.CategoryName,
                            SampleTypeName = d.TestType.SampleType.SampleTypeName,
                            TurnAroundTime = d.TestType.TurnAroundTime,
                            Status = d.TestRequestDetailStatus,
                            IsAbnormal = d.IsAbnormal
                        }).ToList(),
                    Samples = r.Samples.OrderBy(s => s.TestRequestDetail != null
                            ? s.TestRequestDetail.TestType.TestName
                            : s.SampleType.SampleTypeName)
                        .Select(s => new DoctorRequestSampleViewModel
                        {
                            SampleId = s.SampleId,
                            TestName = s.TestRequestDetail != null
                                ? s.TestRequestDetail.TestType.TestName : "Historic sample",
                            SampleTypeName = s.SampleType.SampleTypeName,
                            SampleBarcode = s.SampleBarcode,
                            DateReceived = s.DateReceived
                        }).ToList()
                }).FirstOrDefaultAsync();
            if (request == null) return NotFound();
            return View(request);
        }

        [HttpGet]
        public async Task<IActionResult> CancelTestRequest(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.AsNoTracking().Include(r => r.Patient)
                .FirstOrDefaultAsync(r => r.TestRequestId == id && r.DoctorId == doctor.DoctorId);
            if (request == null) return NotFound();
            if (request.Status != TestRequestStatus.Submitted &&
                request.Status != TestRequestStatus.SamplesReceived)
            {
                TempData["WarningMessage"] = "This test request can no longer be cancelled.";
                return RedirectToAction(nameof(TestRequestDetails), new { id });
            }
            return View(new DoctorCancelTestRequestViewModel
            {
                TestRequestId = request.TestRequestId,
                RequestNumber = request.RequestNumber,
                PatientName = request.Patient.FirstName + " " + request.Patient.LastName
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelTestRequest(DoctorCancelTestRequestViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.Include(r => r.Patient)
                .FirstOrDefaultAsync(r => r.TestRequestId == model.TestRequestId &&
                    r.DoctorId == doctor.DoctorId);
            if (request == null) return NotFound();
            model.RequestNumber = request.RequestNumber;
            model.PatientName = request.Patient.FirstName + " " + request.Patient.LastName;
            if (request.Status != TestRequestStatus.Submitted &&
                request.Status != TestRequestStatus.SamplesReceived)
                ModelState.AddModelError(string.Empty,
                    "This test request can no longer be cancelled.");
            if (string.IsNullOrWhiteSpace(model.CancelReason))
                ModelState.AddModelError(nameof(model.CancelReason), "Cancellation reason is required.");
            if (!ModelState.IsValid) return View(model);
            request.Status = TestRequestStatus.Cancelled;
            request.CancelReason = model.CancelReason.Trim();
            request.DateCancelled = DateTime.Now;
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Test request {request.RequestNumber} was cancelled successfully.";
            return RedirectToAction(nameof(TestRequestDetails), new { id = request.TestRequestId });
        }

        // ============================================================
        // VERIFIED RESULTS (OWN OR EXPLICITLY SHARED)
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Results(string? search)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var query = _context.TestRequests.AsNoTracking()
                .Where(r => r.DoctorId == doctor.DoctorId &&
                    r.TestRequestDetails.Any(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified));
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                query = query.Where(r => r.RequestNumber.Contains(search) ||
                    r.Patient.FirstName.Contains(search) ||
                    r.Patient.LastName.Contains(search) || r.Patient.IDNumber.Contains(search));
            }
            var results = await query.OrderByDescending(r => r.RequestDate)
                .Select(r => new DoctorResultListViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    PatientName = r.Patient.FirstName + " " + r.Patient.LastName,
                    PatientIDNumber = r.Patient.IDNumber,
                    Urgency = r.Urgency,
                    Status = r.Status,
                    TotalTests = r.TestRequestDetails.Count,
                    VerifiedTests = r.TestRequestDetails.Count(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified),
                    AbnormalResults = r.TestRequestDetails.Count(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified && d.IsAbnormal == true)
                }).ToListAsync();
            ViewBag.Search = search;
            return View(results);
        }

        [HttpGet]
        public async Task<IActionResult> ResultDetails(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.AsNoTracking()
                .Where(r => r.TestRequestId == id &&
                    (r.DoctorId == doctor.DoctorId ||
                     r.TestRequestDetails.Any(d => d.ReleasedToPatient &&
                         d.VerificationStatus == VerificationStatus.Verified &&
                         d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                         r.AccessGrants.Any(a => a.DoctorId == doctor.DoctorId &&
                             a.Status == AccessStatus.Active &&
                             a.TestRequestDetailId == d.TestRequestDetailId))))
                .Select(r => new DoctorResultDetailsViewModel
                {
                    TestRequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    RequestDate = r.RequestDate,
                    Urgency = r.Urgency,
                    Status = r.Status,
                    HasReleasePermission = r.DoctorId == doctor.DoctorId,
                    ClinicalNotes = r.DoctorId == doctor.DoctorId ? r.ClinicalNotes : null,
                    ReleaseNote = r.DoctorId == doctor.DoctorId ? r.ReleaseNote : null,
                    DateReleased = r.DateReleased,
                    PatientId = r.PatientId,
                    PatientName = r.Patient.FirstName + " " + r.Patient.LastName,
                    PatientIDNumber = r.Patient.IDNumber,
                    PatientEmail = r.Patient.Email,
                    PatientPhoneNumber = r.Patient.PhoneNumber,
                    Results = r.TestRequestDetails
                        .Where(d => r.DoctorId == doctor.DoctorId ||
                            (d.ReleasedToPatient &&
                             d.VerificationStatus == VerificationStatus.Verified &&
                             d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                             r.AccessGrants.Any(a => a.DoctorId == doctor.DoctorId &&
                                 a.Status == AccessStatus.Active &&
                                 a.TestRequestDetailId == d.TestRequestDetailId)))
                        .OrderBy(d => d.TestType.TestCategory.CategoryName)
                        .ThenBy(d => d.TestType.TestName)
                        .Select(d => new DoctorResultItemViewModel
                        {
                            TestRequestDetailId = d.TestRequestDetailId,
                            TestName = d.TestType.TestName,
                            CategoryName = d.TestType.TestCategory.CategoryName,
                            ResultValue = d.ResultValue,
                            UnitsOfMeasurement = d.TestType.UnitsOfMeasurement,
                            ReferenceRange = d.ReferenceRange ??
                                (d.TestType.NormalRangeMin + " - " + d.TestType.NormalRangeMax),
                            ResultNotes = d.ResultNotes,
                            IsAbnormal = d.IsAbnormal,
                            ResultFlag = d.ResultFlag,
                            Status = d.TestRequestDetailStatus,
                            VerificationStatus = d.VerificationStatus,
                            CompletionDate = d.TestCompletionDate,
                            VerificationDate = d.VerificationDateTime,
                            VerifiedBy = d.VerifiedByTechnician != null
                                ? d.VerifiedByTechnician.FirstName + " " + d.VerifiedByTechnician.LastName
                                : "Pending"
                        }).ToList()
                }).FirstOrDefaultAsync();
            if (request == null) return NotFound();

            // Viewing a verified abnormal result clears only the owning doctor's alerts.
            if (request.HasReleasePermission)
            {
                var unviewed = await _context.TestRequestDetails
                    .Where(d => d.TestRequestId == id && d.IsAbnormal == true &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        d.DoctorAlertViewedUtc == null).ToListAsync();
                if (unviewed.Count > 0)
                {
                    var viewedUtc = DateTime.UtcNow;
                    foreach (var detail in unviewed) detail.DoctorAlertViewedUtc = viewedUtc;
                    await _context.SaveChangesAsync();
                }
            }
            return View(request);
        }

        // ============================================================
        // RELEASE ONLY COMPLETED, VERIFIED TESTS TO THE PATIENT
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> ReleaseResults(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.AsNoTracking()
                .Include(r => r.Patient).Include(r => r.TestRequestDetails)
                .ThenInclude(d => d.TestType)
                .FirstOrDefaultAsync(r => r.TestRequestId == id && r.DoctorId == doctor.DoctorId);
            if (request == null) return NotFound();
            var available = request.TestRequestDetails.Where(d =>
                !d.ReleasedToPatient &&
                d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                d.VerificationStatus == VerificationStatus.Verified &&
                !string.IsNullOrWhiteSpace(d.ResultValue)).ToList();
            if (request.Status == TestRequestStatus.Cancelled || !available.Any())
            {
                TempData["WarningMessage"] = "No unreleased completed and verified tests are available.";
                return RedirectToAction(nameof(ResultDetails), new { id });
            }
            ViewBag.DoctorName = doctor.FirstName + " " + doctor.LastName;
            ViewBag.DoctorPhone = doctor.PhoneNumber;
            ViewBag.DoctorEmail = doctor.Email;
            return View(new DoctorReleaseResultsViewModel
            {
                AvailableTests = available,
                TestRequestId = request.TestRequestId,
                RequestNumber = request.RequestNumber,
                PatientName = request.Patient.FirstName + " " + request.Patient.LastName,
                ReleaseOption = DoctorReleaseOption.EmailResults
            });
        }

        [HttpPost, Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestResultsMeeting(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.AsNoTracking().Include(r => r.Patient)
                .Include(r => r.TestRequestDetails)
                .FirstOrDefaultAsync(r => r.TestRequestId == id && r.DoctorId == doctor.DoctorId);
            if (request == null) return NotFound();
            var canRequestMeeting = request.Status != TestRequestStatus.Cancelled &&
                request.TestRequestDetails.Any(d => !d.ReleasedToPatient &&
                    d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                    d.VerificationStatus == VerificationStatus.Verified &&
                    !string.IsNullOrWhiteSpace(d.ResultValue));
            if (!canRequestMeeting)
            {
                TempData["WarningMessage"] = "A meeting can only be requested here when verified, unreleased results are available.";
                return RedirectToAction(nameof(ResultDetails), new { id });
            }
            if (string.IsNullOrWhiteSpace(request.Patient.Email))
            {
                TempData["WarningMessage"] = "The patient has no email address. The meeting request could not be sent.";
                return RedirectToAction(nameof(ReleaseResults), new { id });
            }
            var patientName = System.Net.WebUtility.HtmlEncode(request.Patient.FirstName + " " + request.Patient.LastName);
            var doctorName = System.Net.WebUtility.HtmlEncode(doctor.FirstName + " " + doctor.LastName);
            var requestNumber = System.Net.WebUtility.HtmlEncode(request.RequestNumber);
            var doctorEmail = System.Net.WebUtility.HtmlEncode(doctor.Email);
            var doctorPhone = System.Net.WebUtility.HtmlEncode(doctor.PhoneNumber);
            var emailBody = $"""
                <h2>Request to Arrange a Meeting</h2>
                <p>Dear {patientName},</p>
                <p>Dr {doctorName} would like to meet you to discuss recent laboratory
                   results for request <strong>{requestNumber}</strong>.</p>
                <p>Please contact the doctor's practice to arrange a suitable appointment.</p>
                <p><strong>Doctor's contact details:</strong><br />
                Phone: {doctorPhone}<br />Email: {doctorEmail}</p>
                <p>This message does not include or release test results.</p>
                <p>Kind regards,<br />NMB Hematology Laboratory</p>
                """;
            try
            {
                await _emailService.SendEmailAsync(request.Patient.Email,
                    "Please Arrange a Meeting with Your Doctor", emailBody);
                TempData["SuccessMessage"] = "Meeting request email processed successfully. " +
                    "If real email is disabled, check the development email log. No test results were released.";
            }
            catch
            {
                TempData["WarningMessage"] = "The meeting request email could not be sent. " +
                    "No test results were released. Please try again.";
            }
            return RedirectToAction(nameof(ReleaseResults), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ReleaseResults(DoctorReleaseResultsViewModel model)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var request = await _context.TestRequests.Include(r => r.Patient)
                .Include(r => r.TestRequestDetails).ThenInclude(d => d.TestType)
                .FirstOrDefaultAsync(r => r.TestRequestId == model.TestRequestId &&
                    r.DoctorId == doctor.DoctorId);
            if (request == null) return NotFound();

            // Appointment selection changes no results.
            if (model.ReleaseOption == DoctorReleaseOption.RequestAppointment)
                return RedirectToAction("Create", "Appointments", new { id = request.TestRequestId });
            model.RequestNumber = request.RequestNumber;
            model.PatientName = request.Patient.FirstName + " " + request.Patient.LastName;
            model.AvailableTests = request.TestRequestDetails.Where(d =>
                !d.ReleasedToPatient &&
                d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                d.VerificationStatus == VerificationStatus.Verified &&
                !string.IsNullOrWhiteSpace(d.ResultValue)).ToList();
            var ids = (model.SelectedDetailIds ?? new List<int>()).Distinct().ToList();
            var selected = model.ReleaseAll ? model.AvailableTests :
                model.AvailableTests.Where(d => ids.Contains(d.TestRequestDetailId)).ToList();
            if (request.Status == TestRequestStatus.Cancelled)
                ModelState.AddModelError(string.Empty, "Cancelled requests cannot be released.");
            if (selected.Count == 0 || (!model.ReleaseAll &&
                (ids.Any(i => i <= 0) || selected.Count != ids.Count)))
                ModelState.AddModelError(string.Empty,
                    "Select only unreleased completed and verified tests from this request.");
            if (model.ReleaseAll && request.TestRequestDetails.Any(d => !d.ReleasedToPatient &&
                (d.TestRequestDetailStatus != TestRequestDetailStatus.Completed ||
                 d.VerificationStatus != VerificationStatus.Verified ||
                 string.IsNullOrWhiteSpace(d.ResultValue))))
                ModelState.AddModelError(string.Empty,
                    "The whole request can be released only when every remaining test is completed and verified.");
            if (!Enum.IsDefined(typeof(DoctorReleaseOption), model.ReleaseOption))
                ModelState.AddModelError("ReleaseOption", "Select a valid notification option.");
            if (string.IsNullOrWhiteSpace(model.ReleaseNote))
                ModelState.AddModelError(nameof(model.ReleaseNote), "Please enter a note for the patient.");
            if (!ModelState.IsValid)
            {
                ViewBag.DoctorName = doctor.FirstName + " " + doctor.LastName;
                ViewBag.DoctorPhone = doctor.PhoneNumber;
                ViewBag.DoctorEmail = doctor.Email;
                return View(model);
            }

            foreach (var detail in selected)
            {
                detail.ReleasedToPatient = true;
                detail.PatientReleaseDate = DateTime.Now;
                detail.PatientReleaseNote = model.ReleaseNote.Trim();
            }
            // Request-level status changes only after ALL details are released.
            if (request.TestRequestDetails.All(d => d.ReleasedToPatient))
                request.Status = TestRequestStatus.ReleasedbyDoctor;
            request.ReleaseNote = model.ReleaseNote.Trim();
            request.DateReleased = DateTime.Now;
            await _context.SaveChangesAsync();

            // After SaveChanges, the PatientDetails restricted query automatically
            // makes newly released details eligible for per-request consent.
            try
            {
                var encodedReleaseNote = System.Net.WebUtility.HtmlEncode(request.ReleaseNote);
                if (model.ReleaseOption == DoctorReleaseOption.EmailResults)
                {
                    var pdf = await _doctorResultsPdfService.GenerateAsync(
                        request.TestRequestId, doctor.DoctorId, releasedOnly: true);
                    var patientFirst = System.Net.WebUtility.HtmlEncode(request.Patient.FirstName);
                    var patientLast = System.Net.WebUtility.HtmlEncode(request.Patient.LastName);
                    var doctorFirst = System.Net.WebUtility.HtmlEncode(doctor.FirstName);
                    var doctorLast = System.Net.WebUtility.HtmlEncode(doctor.LastName);
                    var number = System.Net.WebUtility.HtmlEncode(request.RequestNumber);
                    var emailBody = $"""
                        <h2>Laboratory Results Released</h2>
                        <p>Dear {patientFirst} {patientLast},</p>
                        <p>Dr. {doctorFirst} {doctorLast} has reviewed and released
                           your laboratory results.</p>
                        <p><strong>Request Number:</strong> {number}</p>
                        <p>Your laboratory result report is attached as a PDF.</p>
                        <p><strong>Doctor's Note:</strong><br />{encodedReleaseNote}</p>
                        <p>You may also sign in to NMHL to view your released results.</p>
                        """;
                    var sent = await _emailService.SendEmailWithPdfAsync(request.Patient.Email,
                        $"Laboratory Results - {request.RequestNumber}", emailBody,
                        pdf.PdfBytes, pdf.FileName);
                    TempData["SuccessMessage"] = sent
                        ? $"Results for {request.RequestNumber} were released successfully and the PDF result report was emailed to the patient."
                        : $"Results for {request.RequestNumber} were released successfully. The PDF email preview was generated.";
                }
            }
            catch
            {
                TempData["WarningMessage"] = $"Results for {request.RequestNumber} were released, " +
                    "but the patient notification could not be sent.";
            }
            return RedirectToAction(nameof(ResultDetails), new { id = request.TestRequestId });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadResultPdf(int id)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            try
            {
                // Service enforces doctor ownership of the PDF request.
                var pdf = await _doctorResultsPdfService.GenerateAsync(id, doctor.DoctorId);
                return File(pdf.PdfBytes, "application/pdf", pdf.FileName);
            }
            catch (InvalidOperationException ex)
            {
                TempData["WarningMessage"] = ex.Message;
                return RedirectToAction(nameof(ResultDetails), new { id });
            }
        }

        // ============================================================
        // ABNORMAL ALERTS
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Alerts(DateTime? fromDate, DateTime? toDate, string? search)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            // Opening Alerts hides the banner, but per-result counts drop only
            // after the doctor opens that result in ResultDetails.
            Response.Cookies.Append(AlertsBannerCookieName(doctor.DoctorId),
                DateTime.Now.Ticks.ToString(), new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddDays(30),
                    HttpOnly = true,
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    Secure = Request.IsHttps
                });
            var today = DateTime.Today;
            var effectiveToDate = toDate?.Date ?? today;
            var effectiveFromDate = fromDate?.Date ?? today.AddDays(-4);
            if (effectiveFromDate > effectiveToDate)
            {
                TempData["WarningMessage"] = "From date cannot be later than To date.";
                effectiveFromDate = today.AddDays(-4);
                effectiveToDate = today;
            }
            var endExclusive = effectiveToDate.AddDays(1);
            var query = _context.TestRequestDetails.AsNoTracking().Where(d =>
                d.TestRequest.DoctorId == doctor.DoctorId &&
                d.IsAbnormal == true &&
                d.VerificationStatus == VerificationStatus.Verified &&
                d.TestRequest.Status != TestRequestStatus.Cancelled &&
                d.VerificationDateTime.HasValue &&
                d.VerificationDateTime.Value >= effectiveFromDate &&
                d.VerificationDateTime.Value < endExclusive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                query = query.Where(d =>
                    d.TestRequest.RequestNumber.Contains(search) ||
                    d.TestRequest.Patient.FirstName.Contains(search) ||
                    d.TestRequest.Patient.LastName.Contains(search) ||
                    d.TestRequest.Patient.IDNumber.Contains(search) ||
                    d.TestType.TestName.Contains(search));
            }
            var alerts = await query.OrderByDescending(d => d.VerificationDateTime)
                .Select(d => new DoctorAlertViewModel
                {
                    TestRequestId = d.TestRequestId,
                    TestRequestDetailId = d.TestRequestDetailId,
                    RequestNumber = d.TestRequest.RequestNumber,
                    RequestDate = d.TestRequest.RequestDate,
                    Urgency = d.TestRequest.Urgency,
                    RequestStatus = d.TestRequest.Status,
                    PatientId = d.TestRequest.PatientId,
                    PatientName = d.TestRequest.Patient.FirstName + " " + d.TestRequest.Patient.LastName,
                    PatientIDNumber = d.TestRequest.Patient.IDNumber,
                    TestName = d.TestType.TestName,
                    CategoryName = d.TestType.TestCategory.CategoryName,
                    ResultValue = d.ResultValue,
                    UnitsOfMeasurement = d.TestType.UnitsOfMeasurement,
                    ReferenceRange = d.ReferenceRange ??
                        (d.TestType.NormalRangeMin + " - " + d.TestType.NormalRangeMax),
                    ResultFlag = d.ResultFlag,
                    IsAbnormal = d.IsAbnormal == true,
                    ResultNotes = d.ResultNotes,
                    VerificationStatus = d.VerificationStatus,
                    VerificationDate = d.VerificationDateTime,
                    CompletionDate = d.TestCompletionDate
                }).ToListAsync();
            ViewBag.FromDate = effectiveFromDate.ToString("yyyy-MM-dd");
            ViewBag.ToDate = effectiveToDate.ToString("yyyy-MM-dd");
            ViewBag.Search = search;
            return View(alerts);
        }

        // ============================================================
        // DOCTOR REPORTS
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> Reports(DateTime? fromDate, DateTime? toDate)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            var today = DateTime.Today;
            var effectiveFromDate = fromDate?.Date ?? new DateTime(today.Year, today.Month, 1);
            var effectiveToDate = toDate?.Date ?? today;
            if (effectiveFromDate > effectiveToDate)
            {
                TempData["WarningMessage"] = "From date cannot be later than To date.";
                effectiveFromDate = new DateTime(today.Year, today.Month, 1);
                effectiveToDate = today;
            }
            var requests = await _doctorRequestsReportPdfService.GetReportDataAsync(
                doctor.DoctorId, effectiveFromDate, effectiveToDate);
            return View(new DoctorReportViewModel
            {
                FromDate = effectiveFromDate,
                ToDate = effectiveToDate,
                Requests = requests
            });
        }

        [HttpGet]
        public async Task<IActionResult> GenerateDoctorRequestsReport(DateTime fromDate, DateTime toDate)
        {
            var doctor = await GetCurrentDoctorAsync();
            if (doctor == null) return Forbid();
            fromDate = fromDate.Date;
            toDate = toDate.Date;
            if (fromDate > toDate)
            {
                TempData["WarningMessage"] = "From date cannot be later than To date.";
                return RedirectToAction(nameof(Reports));
            }
            try
            {
                var report = await _doctorRequestsReportPdfService.GenerateAsync(doctor, fromDate, toDate);
                return File(report.PdfBytes, "application/pdf", report.FileName);
            }
            catch (ArgumentException ex)
            {
                TempData["WarningMessage"] = ex.Message;
                return RedirectToAction(nameof(Reports));
            }
        }
    }
}
