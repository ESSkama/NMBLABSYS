using NMHL.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Filters;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Controllers
{
    [Authorize(Roles = "Patient")]

    [TypeFilter(typeof(NMHL.Filters.PatientFirstLoginFilter))]

    public class PatientController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<PatientController> _logger;


        public PatientController(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager,
            ILogger<PatientController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;

        }

        private async Task<Patient> GetCurrentPatientAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return null;
            return await _context.Patients.FirstOrDefaultAsync(p => p.IdentityUserId == user.Id);
        }

        // ============================================
        // DASHBOARD - Main Patient View
        // ============================================
        public async Task<IActionResult> Dashboard()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var today = PatientDateClock.Today;
            var model = new PatientDashboardViewModel
            {
                Patient = patient,

                ConditionCount = await _context.PatientConditions
                    .CountAsync(pc => pc.PatientId == patient.PatientId),
                AllergyCount = await _context.PatientAllergies
                    .CountAsync(pa => pa.PatientId == patient.PatientId),
                MedicationCount = await _context.PatientMedications
                    .CountAsync(pm => pm.PatientId == patient.PatientId),
                TestRequestCount = await _context.TestRequests
                    .CountAsync(tr => tr.PatientId == patient.PatientId),

                ActiveConditions = await _context.PatientConditions
                    .CountAsync(pc => pc.PatientId == patient.PatientId && pc.IsActive),
                ActiveAllergies = await _context.PatientAllergies
                    .CountAsync(pa => pa.PatientId == patient.PatientId && pa.IsActive),
                ActiveMedications = await _context.PatientMedications
                    .CountAsync(pm => pm.PatientId == patient.PatientId && pm.IsActive
                        && pm.StartDate.Date <= today && (!pm.EndDate.HasValue || pm.EndDate.Value.Date >= today)),
                PendingTestRequests = await _context.TestRequests
                    .CountAsync(tr => tr.PatientId == patient.PatientId &&
                                    (tr.Status == TestRequestStatus.Submitted ||
                                     tr.Status == TestRequestStatus.SamplesReceived ||
                                     tr.Status == TestRequestStatus.InProgress)),

                // ---------- RECENT CONDITIONS ----------
                RecentConditions = await _context.PatientConditions
                    .Where(pc => pc.PatientId == patient.PatientId)
                    .Include(pc => pc.Condition)
                        .ThenInclude(c => c.CategoryCondition)
                    .OrderByDescending(pc => pc.DiagnosisDate)
                    .Take(5)
                    .Select(pc => new PatientConditionViewModel
                    {
                        PatientConditionId = pc.PatientConditionId,
                        ConditionId = pc.ConditionId,
                        ConditionName = pc.Condition.ConditionName,
                        Category = pc.Condition.CategoryCondition.CategoryName ?? "Uncategorized",
                        Description = pc.Condition.Description,   // ✅ from catalog
                        DiagnosisDate = pc.DiagnosisDate,
                        IsActive = pc.IsActive,
                        DiagnosedBy = pc.DiagnosedBy
                        // ✅ Notes removed
                    })
                    .ToListAsync(),

                // ---------- RECENT ALLERGIES ----------
                RecentAllergies = await _context.PatientAllergies
                    .Where(pa => pa.PatientId == patient.PatientId)
                    .Include(pa => pa.Allergy)
                        .ThenInclude(a => a.CategoryAllergy)
                    .OrderByDescending(pa => pa.CreatedDate)
                    .Take(5)
                    .Select(pa => new PatientAllergyViewModel
                    {
                        PatientAllergyId = pa.PatientAllergyId,
                        AllergyId = pa.AllergyId,
                        AllergyName = pa.Allergy.AllergyName,
                        Category = pa.Allergy.CategoryAllergy.CategoryName ?? "Uncategorized",
                        Severity = pa.Severity,
                        ReactionDescription = pa.ReactionDescription,   // ✅ NEW
                        FirstReactionDate = pa.FirstReactionDate,       // ✅ NEW
                        IsActive = pa.IsActive,
                        DiagnosedBy = pa.DiagnosedBy
                        // ✅ Notes removed
                    })
                    .ToListAsync(),

                // ---------- CURRENT MEDICATIONS ----------
                CurrentMedications = await _context.PatientMedications
                    .Where(pm => pm.PatientId == patient.PatientId && pm.IsActive
                        && pm.StartDate.Date <= today && (!pm.EndDate.HasValue || pm.EndDate.Value.Date >= today))
                    .Include(pm => pm.Medication)
                        .ThenInclude(m => m.CategoryMedication)
                    .OrderByDescending(pm => pm.StartDate)
                    .Take(5)
                    .Select(pm => new PatientMedicationViewModel
                    {
                        PatientMedicationId = pm.PatientMedicationId,
                        MedicationId = pm.MedicationId,
                        MedicationName = pm.Medication.MedicationName,
                        Category = pm.Medication.CategoryMedication.CategoryName ?? "Uncategorized",
                        Dosage = pm.Dosage,
                        Frequency = pm.Frequency,
                        Timing = pm.Timing,                              // ✅ added for completeness
                        StartDate = pm.StartDate,
                        EndDate = pm.EndDate,
                        IsActive = pm.IsActive,
                        WasAutoCompleted = pm.DiscontinuedReason == "Auto-completed (end date passed)",
                        PrescribedBy = pm.PrescribedBy
                        // ✅ Notes removed
                    })
                    .ToListAsync(),

                // ---------- RECENT TEST REQUESTS ----------
                RecentTestRequests = await _context.TestRequests
                    .Where(tr => tr.PatientId == patient.PatientId)
                    .Include(tr => tr.Doctor)
                    .OrderByDescending(tr => tr.RequestDate)
                    .Take(5)
                    .Select(tr => new PatientTestRequestViewModel
                    {
                        TestRequestId = tr.TestRequestId,
                        RequestDate = tr.RequestDate,
                        DoctorName = tr.Doctor.FirstName + " " + tr.Doctor.LastName,
                        TestCount = _context.TestRequestDetails.Count(td => td.TestRequestId == tr.TestRequestId),
                        Status = PatientRequestProgressViewModel.RequestLabel(tr.Status),
                        ClinicalNotes = tr.ClinicalNotes
                    })
                    .ToListAsync()
            };

            // Include doctor-authored clinical records in the dashboard, consistent with
            // PatientMedicalController.Index. Keep these records in their own table;
            // do not copy them into patient-editable rows.
            var doctorEntries = await _context.DoctorClinicalEntries.AsNoTracking()
                .Where(e => e.PatientId == patient.PatientId)
                .ToListAsync();

            var doctorConditions = doctorEntries.Where(e => e.RecordType == "Condition").ToList();
            var doctorAllergies = doctorEntries.Where(e => e.RecordType == "Allergy").ToList();
            var doctorMedications = doctorEntries.Where(e => e.RecordType == "Medication").ToList();

            var ownConditions = await _context.PatientConditions.AsNoTracking()
                .Where(x => x.PatientId == patient.PatientId)
                .Select(x => new { x.ConditionId, x.IsActive })
                .ToListAsync();
            var ownAllergies = await _context.PatientAllergies.AsNoTracking()
                .Where(x => x.PatientId == patient.PatientId)
                .Select(x => new { x.AllergyId, x.IsActive })
                .ToListAsync();
            var ownMedications = await _context.PatientMedications.AsNoTracking()
                .Where(x => x.PatientId == patient.PatientId)
                .Select(x => new { x.MedicationId, x.IsActive, x.StartDate, x.EndDate })
                .ToListAsync();

            model.ConditionCount = ownConditions.Select(x => x.ConditionId)
                .Union(doctorConditions.Select(x => x.CatalogueItemId)).Count();
            model.AllergyCount = ownAllergies.Select(x => x.AllergyId)
                .Union(doctorAllergies.Select(x => x.CatalogueItemId)).Count();
            model.MedicationCount = ownMedications.Select(x => x.MedicationId)
                .Union(doctorMedications.Select(x => x.CatalogueItemId)).Count();

            model.ActiveConditions = ownConditions.Where(x => x.IsActive).Select(x => x.ConditionId)
                .Union(doctorConditions.Where(x => x.IsActive).Select(x => x.CatalogueItemId)).Count();
            model.ActiveAllergies = ownAllergies.Where(x => x.IsActive).Select(x => x.AllergyId)
                .Union(doctorAllergies.Where(x => x.IsActive).Select(x => x.CatalogueItemId)).Count();
            model.ActiveMedications = ownMedications
                .Where(x => x.IsActive && x.StartDate.Date <= today &&
                    (!x.EndDate.HasValue || x.EndDate.Value.Date >= today))
                .Select(x => x.MedicationId)
                .Union(doctorMedications.Where(x => x.IsActive &&
                    (!x.EndDate.HasValue || x.EndDate.Value.Date >= today))
                    .Select(x => x.CatalogueItemId)).Count();

            // Add doctor-only items to dashboard recent cards without duplicate catalogue entries.
            // Existing patient records keep their editable representations.
            var conditionIds = model.RecentConditions.Select(x => x.ConditionId).ToHashSet();
            var allergyIds = model.RecentAllergies.Select(x => x.AllergyId).ToHashSet();
            var medicationIds = model.CurrentMedications.Select(x => x.MedicationId).ToHashSet();

            var newConditionIds = doctorConditions.Select(x => x.CatalogueItemId)
                .Where(id => !conditionIds.Contains(id)).Distinct().ToList();
            var newAllergyIds = doctorAllergies.Select(x => x.CatalogueItemId)
                .Where(id => !allergyIds.Contains(id)).Distinct().ToList();
            var newMedicationIds = doctorMedications.Where(x => x.IsActive &&
                    (!x.EndDate.HasValue || x.EndDate.Value.Date >= today))
                .Select(x => x.CatalogueItemId)
                .Where(id => !medicationIds.Contains(id)).Distinct().ToList();

            var conditionNames = await _context.Conditions.AsNoTracking()
                .Where(x => newConditionIds.Contains(x.ConditionId))
                .ToDictionaryAsync(x => x.ConditionId, x => x.ConditionName);
            var allergyNames = await _context.Allergies.AsNoTracking()
                .Where(x => newAllergyIds.Contains(x.AllergyId))
                .ToDictionaryAsync(x => x.AllergyId, x => x.AllergyName);
            var medicationNames = await _context.Medications.AsNoTracking()
                .Where(x => newMedicationIds.Contains(x.MedicationId))
                .ToDictionaryAsync(x => x.MedicationId, x => x.MedicationName);

            foreach (var entry in doctorConditions.Where(x => conditionNames.ContainsKey(x.CatalogueItemId))
                         .GroupBy(x => x.CatalogueItemId).Select(g => g.OrderByDescending(x => x.RecordedUtc).First()))
            {
                model.RecentConditions.Add(new PatientConditionViewModel
                {
                    ConditionId = entry.CatalogueItemId,
                    ConditionName = conditionNames[entry.CatalogueItemId],
                    DiagnosisDate = entry.EffectiveDate is DateTime effective ? effective : today,
                    IsActive = entry.IsActive,
                    DiagnosedBy = "Doctor"
                });
            }
            foreach (var entry in doctorAllergies.Where(x => allergyNames.ContainsKey(x.CatalogueItemId))
                         .GroupBy(x => x.CatalogueItemId).Select(g => g.OrderByDescending(x => x.RecordedUtc).First()))
            {
                model.RecentAllergies.Add(new PatientAllergyViewModel
                {
                    AllergyId = entry.CatalogueItemId,
                    AllergyName = allergyNames[entry.CatalogueItemId],
                    ReactionDescription = entry.ReactionDescription,
                    IsActive = entry.IsActive
                });
            }
            foreach (var entry in doctorMedications.Where(x => medicationNames.ContainsKey(x.CatalogueItemId))
                         .Where(x => x.IsActive &&
                                      (!x.EndDate.HasValue || x.EndDate.Value.Date >= today))
                         .GroupBy(x => x.CatalogueItemId).Select(g => g.OrderByDescending(x => x.RecordedUtc).First()))
            {
                model.CurrentMedications.Add(new PatientMedicationViewModel
                {
                    MedicationId = entry.CatalogueItemId,
                    MedicationName = medicationNames[entry.CatalogueItemId],
                    Dosage = entry.Dosage,
                    Frequency = entry.Frequency,
                    Timing = entry.Timing,
                    StartDate = entry.StartDate is DateTime medicationStart ? medicationStart : today,
                    EndDate = entry.EndDate,
                    IsActive = true
                });
            }

            return View(model);
        }

        // ============================================
        // VIEW ALL TEST REQUESTS
        // ============================================
        public async Task<IActionResult> TestResults()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var testRequests = await _context.TestRequests
                .Where(tr => tr.PatientId == patient.PatientId)
                .Include(tr => tr.Doctor)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestType)
                        .ThenInclude(tt => tt.TestCategory)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestReviews)
                .OrderByDescending(tr => tr.RequestDate)
                .ToListAsync();

            // One patient-scoped query supplies appointment indicators for all requests.
            var appointments = await _context.ConsultationRequests.AsNoTracking()
                .Where(a => a.TestRequest.PatientId == patient.PatientId)
                .Include(a => a.Options)
                .Include(a => a.Doctor)
                .OrderByDescending(a => a.CreatedUtc)
                .ThenByDescending(a => a.ConsultationRequestId)
                .ToListAsync();
            var nowUtc = DateTime.UtcNow;
            var appointmentLabels = appointments.GroupBy(a => a.TestRequestId)
                .ToDictionary(g => g.Key, g =>
                {
                    var actionable = g.FirstOrDefault(a => a.Status == ConsultationStatus.Pending && a.Doctor.IsActive &&
                        a.Options.Any(o => o.StartUtc > nowUtc));
                    if (actionable != null) return "Choose appointment date";
                    var latest = g.First();
                    if (latest.Status == ConsultationStatus.Confirmed && latest.ConfirmedStartUtc.HasValue)
                        return "Appointment confirmed: " + ConsultationTime.Display(latest.ConfirmedStartUtc.Value);
                    if (latest.Status == ConsultationStatus.Cancelled) return "Appointment cancelled";
                    return "Appointment options have passed";
                });

            var model = new PatientTestResultsViewModel
            {
                Patient = patient,
                TestRequests = testRequests.Select(tr => new PatientTestRequestDetailViewModel
                {
                    TestRequestId = tr.TestRequestId,
                    RequestDate = tr.RequestDate,
                    DoctorName = tr.Doctor != null ? $"{tr.Doctor.FirstName} {tr.Doctor.LastName}" : "Unknown",
                    ClinicalNotes = tr.ClinicalNotes,
                    Status = tr.Status,
                    StatusDisplay = PatientRequestProgressViewModel.RequestLabel(tr.Status),
                    StatusColor = GetStatusColor(tr.Status),
                    AppointmentLabel = tr.Status == TestRequestStatus.Cancelled ? null :
                        appointmentLabels.GetValueOrDefault(tr.TestRequestId),
                    TestCount = tr.TestRequestDetails?.Count ?? 0,
                    CompletedTests = tr.TestRequestDetails?.Count(td => td.TestRequestDetailStatus == TestRequestDetailStatus.Completed) ?? 0,
                    IsReleased = tr.TestRequestDetails.Any(td => td.ReleasedToPatient),
                    HasResults = tr.TestRequestDetails.Any(td => td.ReleasedToPatient &&
                        td.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        td.VerificationStatus == VerificationStatus.Verified && !string.IsNullOrWhiteSpace(td.ResultValue)),
                    TestDetails = tr.TestRequestDetails?.Select(td => new PatientTestDetailViewModel
                    {
                        TestTypeName = td.TestType?.TestName ?? "Unknown Test",
                        TestCategory = td.TestType?.TestCategory?.CategoryName ?? "Uncategorized",
                        Status = td.TestRequestDetailStatus,
                        Result = td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified &&
                            td.TestRequestDetailStatus == TestRequestDetailStatus.Completed ? td.ResultValue : null,
                        ResultDate = td.TestCompletionDate,
                        IsCompleted = td.TestRequestDetailStatus == TestRequestDetailStatus.Completed,
                        HasResult = td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified &&
                            td.TestRequestDetailStatus == TestRequestDetailStatus.Completed && !string.IsNullOrWhiteSpace(td.ResultValue),
                        ReviewNotes = td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified ? td.ReviewNotes : null,
                        ReviewedBy = td.VerifiedByTechnician != null
                            ? $"{td.VerifiedByTechnician.FirstName} {td.VerifiedByTechnician.LastName}"
                            : "Pending"
                    }).ToList() ?? new List<PatientTestDetailViewModel>()
                }).ToList()
            };

            model.RequestCount = model.TestRequests.Count;
            model.CompletedCount = model.TestRequests.Count(tr => tr.Status == TestRequestStatus.Completed || tr.Status == TestRequestStatus.ReleasedbyDoctor);
            model.PendingCount = model.TestRequests.Count(tr => tr.Status == TestRequestStatus.Submitted || tr.Status == TestRequestStatus.SamplesReceived || tr.Status == TestRequestStatus.InProgress);
            model.ReleasedCount = model.TestRequests.Count(tr => tr.IsReleased);

            return View(model);
        }

        // ============================================
        // VIEW SINGLE TEST RESULT DETAIL
        // ============================================
        public async Task<IActionResult> ViewTestResult(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var testRequest = await _context.TestRequests
                .Where(tr => tr.TestRequestId == id && tr.PatientId == patient.PatientId)
                .Include(tr => tr.Doctor)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestType)
                        .ThenInclude(tt => tt.TestCategory)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestReviews)
                        .ThenInclude(tr => tr.ReviewerTechnician)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.VerifiedByTechnician)
                .FirstOrDefaultAsync();

            if (testRequest == null) return NotFound();

            if (!testRequest.TestRequestDetails.Any(td => td.ReleasedToPatient))
            {
                TempData["ErrorMessage"] = "Your doctor has not released these results yet.";
                return RedirectToAction(nameof(TestResults));
            }

            testRequest.TestRequestDetails = testRequest.TestRequestDetails
                .Where(td => td.ReleasedToPatient
                             && td.TestRequestDetailStatus == TestRequestDetailStatus.Completed
                             && td.VerificationStatus == VerificationStatus.Verified
                             && !string.IsNullOrWhiteSpace(td.ResultValue))
                .ToList();

            var model = new PatientTestResultDetailViewModel
            {
                TestRequest = testRequest,
                Patient = patient,
                DoctorName = testRequest.Doctor != null
                    ? $"{testRequest.Doctor.FirstName} {testRequest.Doctor.LastName}"
                    : "Unknown",
                RequestDate = testRequest.RequestDate,
                ClinicalNotes = testRequest.ClinicalNotes,
                Status = testRequest.Status,
                StatusDisplay = PatientRequestProgressViewModel.RequestLabel(testRequest.Status),
                StatusColor = GetStatusColor(testRequest.Status),
                CanViewResults = true,
                TestDetails = testRequest.TestRequestDetails.Select(td => new PatientTestDetailViewModel
                {
                    TestRequestDetailId = td.TestRequestDetailId,
                    TestTypeName = td.TestType?.TestName ?? "Unknown Test",
                    TestCategory = td.TestType?.TestCategory?.CategoryName ?? "Uncategorized",
                    Status = td.TestRequestDetailStatus,
                    Result = td.ResultValue,
                    ResultDate = td.TestCompletionDate,
                    IsCompleted = td.TestRequestDetailStatus == TestRequestDetailStatus.Completed,
                    HasResult = !string.IsNullOrEmpty(td.ResultValue),
                    ReviewNotes = td.ReviewNotes,
                    ReviewedBy = td.VerifiedByTechnician != null
                        ? $"{td.VerifiedByTechnician.FirstName} {td.VerifiedByTechnician.LastName}"
                        : "Pending"
                }).ToList()
            };

            var contexts = await PatientResultContextBuilder.BuildAsync(_context, patient.PatientId,
                model.TestDetails.Select(t => t.TestRequestDetailId));
            foreach (var test in model.TestDetails)
                test.ResultContext = contexts.GetValueOrDefault(test.TestRequestDetailId);

            // Return the modal partial for AJAX requests; full page for direct navigation
            if (string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest",
                              StringComparison.OrdinalIgnoreCase))
            {
                return PartialView("_TestResultDetail", model);
            }
            return View(model);
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> TestProgress(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return NotFound();
            var request = await _context.TestRequests.AsNoTracking()
                .Where(r => r.TestRequestId == id && r.PatientId == patient.PatientId)
                .Select(r => new PatientRequestProgressViewModel
                {
                    RequestId = r.TestRequestId,
                    RequestNumber = r.RequestNumber,
                    Status = r.Status,
                    CancelReason = r.CancelReason,
                    DateCancelled = r.DateCancelled,
                    Tests = r.TestRequestDetails.Select(d => new PatientTestProgressViewModel
                    {
                        DetailId = d.TestRequestDetailId,
                        TestName = d.TestType.TestName,
                        Status = d.TestRequestDetailStatus,
                        Verification = d.VerificationStatus,
                        CanView = d.ReleasedToPatient && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed
                            && d.VerificationStatus == VerificationStatus.Verified && d.ResultValue != null && d.ResultValue != ""
                    }).ToList()
                }).FirstOrDefaultAsync();
            if (request == null) return NotFound();
            request.Appointments = await _context.ConsultationRequests.AsNoTracking()
                .Where(a => a.TestRequestId == id && a.TestRequest.PatientId == patient.PatientId)
                .Include(a => a.Doctor).Include(a => a.Options)
                .OrderByDescending(a => a.CreatedUtc).ToListAsync();
            return View(request);
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Interpretation(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null) return NotFound();
            var detail = await _context.TestRequestDetails.AsNoTracking()
                .Where(d => d.TestRequestDetailId == id && d.TestRequest.PatientId == patient.PatientId
                    && d.ReleasedToPatient && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed
                    && d.VerificationStatus == VerificationStatus.Verified && d.ResultValue != null && d.ResultValue != "")
                .Select(d => new PatientInterpretationViewModel
                {
                    RequestId = d.TestRequestId,
                    TestName = d.TestType.TestName,
                    Result = d.ResultValue,
                    Units = d.TestType.UnitsOfMeasurement,
                    ReferenceRange = d.ReferenceRange,
                    TechnicianNotes = d.ResultNotes,
                    VerificationNotes = d.ReviewNotes,
                    DoctorNote = d.PatientReleaseNote,
                    TechnicianName = d.Technician == null ? null : d.Technician.FirstName + " " + d.Technician.LastName
                }).FirstOrDefaultAsync();
            if (detail == null) return NotFound();
            var contexts = await PatientResultContextBuilder.BuildAsync(_context, patient.PatientId, new[] { id });
            detail.ResultContext = contexts.GetValueOrDefault(id);
            detail.PatientFirstName = patient.FirstName;
            detail.PatientLastName = patient.LastName;
            detail.PatientIdNumber = patient.IDNumber;
            return View(detail);
        }

        // ============================================
        // EDIT PROFILE
        // ============================================
        private async Task PopulateProfileLocationsAsync(EditPatientProfileViewModel model)
        {
            ViewBag.Provinces = new SelectList(await _context.Provinces.AsNoTracking()
                .Where(p => p.IsActive).OrderBy(p => p.ProvinceName).ToListAsync(),
                "ProvinceId", "ProvinceName", model.ProvinceId);
            var cities = await _context.Cities.AsNoTracking().Include(c => c.Province)
                .Where(c => c.IsActive && c.Province.IsActive && c.ProvinceId == model.ProvinceId)
                .OrderBy(c => c.CityName).ToListAsync();
            ViewBag.ProfileCities = new SelectList(cities, "CityId", "CityName", model.CityId);
            var suburbs = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes)
                .Where(s => s.IsActive && s.CityId == model.CityId && s.City.IsActive
                    && s.City.Province.IsActive && s.City.ProvinceId == model.ProvinceId)
                .OrderBy(s => s.SuburbName).ToListAsync();
            ViewBag.ProfileSuburbs = new SelectList(suburbs, "SuburbId", "SuburbName", model.SuburbId);
            ViewBag.PostalCodes = new SelectList(LocationPostalCodes.AllCodes(
                suburbs.FirstOrDefault(s => s.SuburbId == model.SuburbId)), model.PostalCode);
            model.City = cities.FirstOrDefault(c => c.CityId == model.CityId)?.CityName ?? "";
            model.Suburb = suburbs.FirstOrDefault(s => s.SuburbId == model.SuburbId)?.SuburbName ?? "";
            model.Province = cities.FirstOrDefault(c => c.CityId == model.CityId)?.Province.ProvinceName ?? "";
            model.Country = "South Africa";
        }



        [HttpGet]
        public async Task<IActionResult> EditProfile()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var model = new EditPatientProfileViewModel
            {
                PatientId = patient.PatientId,
                IDNumber = patient.IDNumber,
                DOB = patient.DOB,
                FirstName = patient.FirstName,
                LastName = patient.LastName,
                Email = patient.Email,
                PhoneNumber = patient.PhoneNumber,
                StreetAddress = patient.StreetAddress,
                Suburb = patient.Suburb,
                PostalCode = patient.PostalCode,
                City = patient.City,
                Province = patient.Province,
                Country = patient.Country
            };

            // Doctor-created profiles may contain free-text addresses. Resolve the
            // city independently so an unmatched suburb does not empty its list.
            var savedCity = (patient.City ?? "").Trim();
            var savedSuburb = (patient.Suburb ?? "").Trim();
            var city = await _context.Cities.AsNoTracking().Include(c => c.Province)
                .Where(c => c.IsActive && c.Province.IsActive
                    && c.Province.ProvinceName == patient.Province
                    && c.CityName.Trim().ToLower() == savedCity.ToLower())
                .Select(c => new { c.CityId, c.ProvinceId }).FirstOrDefaultAsync();
            model.CityId = city?.CityId ?? 0;
            model.ProvinceId = city?.ProvinceId ?? 0;
            var location = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes)
                .Where(s => s.IsActive && s.CityId == model.CityId
                    && s.SuburbName.Trim().ToLower() == savedSuburb.ToLower())
                .Select(s => new { s.SuburbId }).FirstOrDefaultAsync();
            model.SuburbId = location?.SuburbId ?? 0;
            if (location == null)
                ViewBag.AddressNotice = "Please choose your city and suburb from the current list. Contact the administrator if your area is missing.";
            await PopulateProfileLocationsAsync(model);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProfile(EditPatientProfileViewModel model)
        {
            var currentPatient = await GetCurrentPatientAsync();
            if (currentPatient == null) return NotFound();
            if (currentPatient.PatientId != model.PatientId) return Forbid();
            foreach (var field in new[] { "City", "Suburb", "PostalCode", "Province", "Country" })
                ModelState.Remove(field);
            await PopulateProfileLocationsAsync(model);
            if (!await _context.Provinces.AnyAsync(p => p.ProvinceId == model.ProvinceId && p.IsActive))
                ModelState.AddModelError("ProvinceId", "Please select an active province.");
            var location = await _context.Suburbs.AsNoTracking().Include(s => s.PostalCodes).FirstOrDefaultAsync(s =>
                s.SuburbId == model.SuburbId && s.CityId == model.CityId && s.IsActive
                && s.City.IsActive && s.City.Province.IsActive && s.City.ProvinceId == model.ProvinceId);
            if (location != null && (string.IsNullOrEmpty(model.PostalCode) || !LocationPostalCodes.AllCodes(location).Contains(model.PostalCode)))
                ModelState.AddModelError("PostalCode", "Select a postal code belonging to your suburb.");
            if (string.IsNullOrEmpty(model.City))
                ModelState.AddModelError("CityId", "Please select an active city or town.");
            if (location == null)
                ModelState.AddModelError("SuburbId", "Please select an active suburb belonging to your city.");
            if (await _context.Patients.AsNoTracking().AnyAsync(p =>
                p.PatientId != currentPatient.PatientId && p.PhoneNumber == model.PhoneNumber))
                ModelState.AddModelError("PhoneNumber", "This phone number is already registered to another patient.");
            if (!string.IsNullOrEmpty(model.IDNumber) && await _context.Patients.AsNoTracking().AnyAsync(p =>
                p.PatientId != currentPatient.PatientId && p.IDNumber == model.IDNumber))
                ModelState.AddModelError("IDNumber", "A patient with this ID number already exists.");
            if (ModelState.IsValid)
            {
                model.FirstName = model.FirstName.Trim();
                model.LastName = model.LastName.Trim();
                model.Email = model.Email.Trim();
                model.StreetAddress = string.IsNullOrWhiteSpace(model.StreetAddress) ? null : model.StreetAddress.Trim();
                var patient = await GetCurrentPatientAsync();
                if (patient != null && patient.PatientId != model.PatientId) return Forbid();
                if (patient == null)
                {
                    return NotFound();
                }

                await using var profileTransaction = await _context.Database.BeginTransactionAsync();

                if (patient.Email != model.Email)
                {
                    var user = await _userManager.GetUserAsync(User);
                    if (user != null)
                    {
                        var emailExists = await _userManager.FindByEmailAsync(model.Email);
                        if (emailExists != null && emailExists.Id != user.Id)
                        {
                            ModelState.AddModelError("Email", "This email is already taken.");
                            return View(model);
                        }

                        user.Email = model.Email;
                        user.UserName = model.Email;
                        var updateResult = await _userManager.UpdateAsync(user);
                        if (!updateResult.Succeeded)
                        {
                            foreach (var error in updateResult.Errors)
                                ModelState.AddModelError("Email", error.Description);
                            return View(model);
                        }
                        patient.Email = model.Email;
                    }
                }

                patient.IDNumber = model.IDNumber;
                patient.DOB = model.DOB!.Value;
                patient.FirstName = model.FirstName;
                patient.LastName = model.LastName;
                patient.PhoneNumber = model.PhoneNumber;
                patient.StreetAddress = model.StreetAddress;
                patient.Suburb = model.Suburb;
                patient.PostalCode = model.PostalCode;
                patient.City = model.City;
                patient.Province = model.Province;
                patient.Country = model.Country;

                await _context.SaveChangesAsync();
                await profileTransaction.CommitAsync();

                TempData["SuccessMessage"] = "Profile updated successfully!";
                return RedirectToAction("Dashboard");
            }

            return View(model);
        }

        // ============================================
        // DOWNLOAD PDF TEST RESULT REPORT
        // ============================================
        public async Task<IActionResult> DownloadPdfResult(int id)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var testRequest = await _context.TestRequests
                .Where(tr => tr.TestRequestId == id && tr.PatientId == patient.PatientId)
                .Include(tr => tr.Doctor)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestType)
                        .ThenInclude(tt => tt.TestCategory)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.TestReviews)
                        .ThenInclude(tr => tr.ReviewerTechnician)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(td => td.VerifiedByTechnician)
                .FirstOrDefaultAsync();

            if (testRequest == null)
            {
                return NotFound();
            }

            if (!testRequest.TestRequestDetails.Any(td => td.ReleasedToPatient))
            {
                TempData["ErrorMessage"] = "Results are not yet available for download.";
                return RedirectToAction("TestResults");
            }

            testRequest.TestRequestDetails = testRequest.TestRequestDetails
                .Where(td => td.ReleasedToPatient && td.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                    td.VerificationStatus == VerificationStatus.Verified &&
                    !string.IsNullOrWhiteSpace(td.ResultValue)).ToList();
            if (!testRequest.TestRequestDetails.Any())
            {
                TempData["ErrorMessage"] = "There are no released results available for download.";
                return RedirectToAction(nameof(TestResults));
            }

            try
            {
                var contexts = await PatientResultContextBuilder.BuildAsync(_context, patient.PatientId,
                    testRequest.TestRequestDetails.Select(t => t.TestRequestDetailId));
                var report = new LaboratoryReportViewModel
                {
                    IsPatientReport = true,
                    PatientName = patient.FirstName + " " + patient.LastName,
                    PatientIdNumber = patient.IDNumber,
                    PatientDateOfBirth = patient.DOB.ToString("dd MMM yyyy"),
                    Subject = patient.FirstName + " " + patient.LastName,
                    Description = "Results released by your doctor for request " + testRequest.RequestNumber,
                    Rows = testRequest.TestRequestDetails.Select(td => new LaboratoryReportRow
                    {
                        EntryId = td.TestRequestDetailId,
                        RequestId = testRequest.TestRequestId,
                        ResultContext = contexts.GetValueOrDefault(td.TestRequestDetailId),
                        Section = "Released test results",
                        CategoryId = td.TestType.TestCategory.TestCategoryId,
                        Category = td.TestType.TestCategory.CategoryName,
                        Name = td.TestType.TestName,
                        Value = td.ResultValue ?? "",
                        Unit = td.TestType.UnitsOfMeasurement ?? "",
                        ReferenceRange = td.ReferenceRange ?? "Not recorded",
                        Flag = td.ResultFlag?.ToString() ?? "Not recorded",
                        Date = td.TestCompletionDate ?? testRequest.RequestDate,
                        UsesRequestDate = !td.TestCompletionDate.HasValue,
                        Doctor = testRequest.Doctor == null ? "Not recorded" : testRequest.Doctor.FirstName + " " + testRequest.Doctor.LastName,
                        Notes = string.Join("\n", new[] { td.ResultNotes, td.PatientReleaseNote }.Where(n => !string.IsNullOrWhiteSpace(n)))
                    }).ToList()
                };
                return File(LaboratoryReportPdf.Generate(report), "application/pdf", $"HemaLab-Released-results-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
            }
            catch (Exception ex)
            {
                var reference = HttpContext.TraceIdentifier;
                _logger.LogError(ex, "Released patient PDF failed. Reference {PdfErrorReference}; exception {PdfExceptionType}.",
                    reference, ex.GetType().FullName);
                TempData["ErrorMessage"] = $"The PDF could not be generated. Error reference: {reference}. Please provide this reference to support.";
                return RedirectToAction(nameof(TestResults));
            }
        }

        // ============================================
        // HELPER METHODS
        // ============================================

        private string GetStatusColor(TestRequestStatus status)
        {
            return status switch
            {
                TestRequestStatus.Submitted => "warning",
                TestRequestStatus.SamplesReceived => "info",
                TestRequestStatus.InProgress => "primary",
                TestRequestStatus.Completed => "success",
                TestRequestStatus.ReleasedbyDoctor => "success",
                TestRequestStatus.Cancelled => "danger",
                _ => "secondary"
            };
        }

        private string GetStatusDisplay(TestRequestStatus status)
        {
            return status switch
            {
                TestRequestStatus.Submitted => "Submitted",
                TestRequestStatus.SamplesReceived => "Samples Received",
                TestRequestStatus.InProgress => "In Progress",
                TestRequestStatus.Completed => "Completed",
                TestRequestStatus.ReleasedbyDoctor => "Released by Doctor",
                TestRequestStatus.Cancelled => "Cancelled",
                _ => status.ToString()
            };
        }

    }
}
