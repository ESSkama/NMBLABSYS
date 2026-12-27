using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace NMHL.Controllers
{
    [Authorize(Roles = "Technician")]
    public class TechnicianController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly TechnicianResultsPdfService _resultsPdfService;
        private readonly ILogger<TechnicianController> _logger;

        public TechnicianController(
            UserManager<IdentityUser> userManager,
            ApplicationDbContext context,
            IEmailService emailService,
            TechnicianResultsPdfService resultsPdfService,
            ILogger<TechnicianController> logger)
        {
            _userManager = userManager;
            _context = context;
            _emailService = emailService;
            _resultsPdfService = resultsPdfService;
            _logger = logger;
        }

        // ============================================
        // DASHBOARD
        // ============================================
        public async Task<IActionResult> Dashboard(
            TestRequestUrgency? urgency,
            int? categoryId,
            string? dueWindow,
            int? requestNumber)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction("Index", "Home");
            }

            var now = DateTime.Now;

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .Where(tt => tt.TechnicianId == technician.TechnicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            var all = await LoadDashboardWorkloadAsync(
                technician.TechnicianId,
                allowedTestTypeIds);

            var inProgressAll = all.Where(d =>
                d.TechnicianId == technician.TechnicianId &&
                d.TestRequestDetailStatus ==
                    TestRequestDetailStatus.InProgress)
                .ToList();

            var rejectedActions = await LoadRejectedSampleActionsAsync(
                all.Select(d => d.TestRequestId));

            var waitingAll = all
                .Where(d =>
                    GetTestSelectionBlockReason(
                        d,
                        d.TestRequest,
                        allowedTestTypeIds,
                        rejectedActions) == null)
                .ToList();

            var verifyAll = all.Where(d =>
                d.TestRequestDetailStatus ==
                    TestRequestDetailStatus.Completed &&
                d.VerificationStatus == VerificationStatus.Pending &&
                d.TechnicianId.HasValue &&
                d.TechnicianId != technician.TechnicianId &&
                allowedTestTypeIds.Contains(d.TestTypeId))
                .ToList();

            var reviseAll = all.Where(d =>
                d.VerificationStatus == VerificationStatus.ToBeReviewed &&
                d.TechnicianId == technician.TechnicianId)
                .ToList();

            int statCount = all.Count(d =>
                d.TestRequest.Urgency == TestRequestUrgency.Stat);

            ViewData["UrgentCount"] = all.Count(d =>
                d.TestRequest.Urgency == TestRequestUrgency.Urgent);

            int overdueCount = inProgressAll.Count(d =>
                d.TestStartDate.HasValue &&
                now >= d.TestStartDate.Value
                    .AddMinutes(d.TestType.TurnAroundTime));

            int nearingCount = inProgressAll.Count(d =>
                IsNearingTurnaroundLimit(
                    d.TestStartDate,
                    d.TestStartDate.HasValue
                        ? d.TestStartDate.Value
                            .AddMinutes(d.TestType.TurnAroundTime)
                        : (DateTime?)null,
                    now));

            dueWindow = dueWindow?.Trim().ToLowerInvariant();

            if (dueWindow != "30m" &&
                dueWindow != "1h" &&
                dueWindow != "4h" &&
                dueWindow != "24h")
            {
                dueWindow = "any";
            }

            List<TestRequestDetail> ApplyFilters(
                List<TestRequestDetail> source,
                bool applyDueWindow)
            {
                IEnumerable<TestRequestDetail> q = source;

                if (urgency.HasValue)
                {
                    q = q.Where(d =>
                        d.TestRequest.Urgency == urgency.Value);
                }

                if (categoryId.HasValue)
                {
                    q = q.Where(d =>
                        d.TestType.TestCategoryId == categoryId.Value);
                }

                if (requestNumber.HasValue)
                {
                    q = q.Where(d =>
                        d.TestRequestId == requestNumber.Value);
                }

                if (applyDueWindow && dueWindow != "any")
                {
                    DateTime cutoff = dueWindow switch
                    {
                        "30m" => now.AddMinutes(30),
                        "1h" => now.AddHours(1),
                        "4h" => now.AddHours(4),
                        "24h" => now.AddHours(24),
                        _ => now
                    };

                    q = q.Where(d =>
                        d.TestStartDate.HasValue &&
                        d.TestStartDate.Value
                            .AddMinutes(d.TestType.TurnAroundTime) > now &&
                        d.TestStartDate.Value
                            .AddMinutes(d.TestType.TurnAroundTime) <= cutoff);
                }

                return q.ToList();
            }

            var inProgressFiltered =
                ApplyFilters(inProgressAll, applyDueWindow: true);

            var waitingFiltered =
                ApplyFilters(waitingAll, applyDueWindow: false);

            var verifyFiltered =
                ApplyFilters(verifyAll, applyDueWindow: false);

            var reviseFiltered =
                ApplyFilters(reviseAll, applyDueWindow: false);

            DashboardTestRowViewModel Project(TestRequestDetail d)
            {
                DateTime? expected = d.TestStartDate.HasValue
                    ? d.TestStartDate.Value
                        .AddMinutes(d.TestType.TurnAroundTime)
                    : (DateTime?)null;

                bool isInProgress =
                    d.TestRequestDetailStatus ==
                    TestRequestDetailStatus.InProgress;

                bool overdue =
                    isInProgress &&
                    expected.HasValue &&
                    now >= expected.Value;

                bool nearing =
                    isInProgress &&
                    IsNearingTurnaroundLimit(
                        d.TestStartDate,
                        expected,
                        now);

                return new DashboardTestRowViewModel
                {
                    TestRequestDetailId = d.TestRequestDetailId,
                    TestRequestId = d.TestRequestId,
                    TestName = d.TestType.TestName,
                    CategoryName = d.TestType.TestCategory?.CategoryName,
                    PatientName = string.Empty,
                    Urgency = d.TestRequest.Urgency,
                    ExpectedCompletion = expected,
                    IsOverdue = overdue,
                    IsNearingLimit = nearing
                };
            }

            var categories = await _context.TestCategories
                .Where(c => c.IsActive)
                .OrderBy(c => c.CategoryName)
                .ToListAsync();

            var model = new TechnicianDashboardViewModel
            {
                TechnicianName =
                    $"{technician.FirstName} {technician.LastName}",

                StatUrgentCount = statCount,
                OverdueCount = overdueCount,
                NearingLimitCount = nearingCount,
                InProgressCount = inProgressAll.Count,
                AwaitingVerificationCount = verifyAll.Count,
                AwaitingRevisionCount = reviseAll.Count,

                Urgency = urgency,
                CategoryId = categoryId,
                DueWindow = dueWindow,
                RequestNumber = requestNumber,

                UrgencyOptions = Enum.GetValues<TestRequestUrgency>()
                    .Select(u => new SelectListItem
                    {
                        Value = u.ToString(),
                        Text = u.ToString()
                    })
                    .ToList(),

                CategoryOptions = categories
                    .Select(c => new SelectListItem
                    {
                        Value = c.TestCategoryId.ToString(),
                        Text = c.CategoryName
                    })
                    .ToList(),

                DueWindowOptions = new List<SelectListItem>
                {
                    new() { Value = "any", Text = "Any time" },
                    new() { Value = "30m", Text = "Next 30 minutes" },
                    new() { Value = "1h", Text = "Next 1 hour" },
                    new() { Value = "4h", Text = "Next 4 hours" },
                    new() { Value = "24h", Text = "Next 24 hours" }
                },

                InProgress = inProgressFiltered
                    .Take(5)
                    .Select(Project)
                    .ToList(),

                WaitingToBeSelected = waitingFiltered
                    .Take(5)
                    .Select(Project)
                    .ToList(),

                AwaitingVerification = verifyFiltered
                    .Take(5)
                    .Select(Project)
                    .ToList(),

                AwaitingRevision = reviseFiltered
                    .Take(5)
                    .Select(Project)
                    .ToList(),

                InProgressTotal = inProgressFiltered.Count,
                WaitingToBeSelectedTotal = waitingFiltered.Count,
                AwaitingVerificationTotal = verifyFiltered.Count,
                AwaitingRevisionTotal = reviseFiltered.Count
            };

            return View(model);
        }

        // ============================================
        // RECEIVE TEST REQUESTS AND SAMPLES
        // ============================================
        public async Task<IActionResult> PendingSamples(
            string? searchTerm,
            TestRequestUrgency? urgency,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = _context.TestRequests
                .Include(tr => tr.Patient)
                .Include(tr => tr.Doctor)
                .Include(tr => tr.Samples)
                .Where(tr =>
                    tr.Status == TestRequestStatus.Submitted ||
                    tr.Status == TestRequestStatus.SamplesReceived ||
                    tr.Status == TestRequestStatus.InProgress)
                .Where(tr => tr.Samples.Any(s =>
                    !s.DateReceived.HasValue &&
                    !_context.TestResultHistoryEntries.Any(h =>
                        h.Action == "SampleRejected:" + s.SampleId.ToString() &&
                        tr.TestRequestDetails.Any(d =>
                            d.TestRequestDetailId == h.TestRequestDetailId))))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();

                if (int.TryParse(term, out int requestId))
                {
                    query = query.Where(tr =>
                        tr.TestRequestId == requestId
                        || (tr.Patient.FirstName + " " + tr.Patient.LastName)
                            .Contains(term));
                }
                else
                {
                    query = query.Where(tr =>
                        (tr.Patient.FirstName + " " + tr.Patient.LastName)
                            .Contains(term));
                }
            }

            if (urgency.HasValue)
                query = query.Where(tr =>
                    tr.Urgency == urgency.Value);

            if (fromDate.HasValue)
                query = query.Where(tr =>
                    tr.RequestDate >= fromDate.Value.Date);

            if (toDate.HasValue)
            {
                var end = toDate.Value.Date.AddDays(1).AddTicks(-1);

                query = query.Where(tr => tr.RequestDate <= end);
            }

            var list = await query
                .OrderByDescending(tr => tr.Urgency)
                .ThenBy(tr => tr.RequestDate)
                .Select(tr => new PendingRequestListViewModel
                {
                    TestRequestId = tr.TestRequestId,
                    RequestDate = tr.RequestDate,
                    PatientName =
                        tr.Patient.FirstName + " " + tr.Patient.LastName,
                    DoctorName =
                        tr.Doctor.FirstName + " " + tr.Doctor.LastName,
                    Urgency = tr.Urgency,
                    TotalSamples = tr.Samples.Count,
                    ReceivedSamples =
                        tr.Samples.Count(s => s.DateReceived != null)
                })
                .ToListAsync();

            var vm = new PendingSamplesViewModel
            {
                SearchTerm = searchTerm,
                Urgency = urgency,
                FromDate = fromDate,
                ToDate = toDate,
                Requests = list,

                UrgencyOptions = Enum.GetValues<TestRequestUrgency>()
                    .Select(u => new SelectListItem
                    {
                        Value = u.ToString(),
                        Text = u.ToString()
                    })
                    .ToList()
            };

            return View(vm);
        }

        // Displays the samples belonging to one request.
        [HttpGet]
        [Authorize(Roles = "Technician")]
        public async Task<IActionResult> Receive(int id)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null || !technician.IsActive)
                return Forbid();

            var request = await _context.TestRequests
                .AsNoTracking()
                .Include(tr => tr.Doctor)
                .Include(tr => tr.Patient)
                .Include(tr => tr.Samples)
                    .ThenInclude(s => s.SampleType)
                .Include(tr => tr.Samples)
                    .ThenInclude(s => s.Technician)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(d => d.TestType)
                .FirstOrDefaultAsync(tr => tr.TestRequestId == id);

            if (request == null)
                return NotFound();

            if (!CanManageRequestSamples(request.Status))
            {
                TempData["ErrorMessage"] =
                    "Samples cannot be managed at this request status.";
                return RedirectToAction(nameof(PendingSamples));
            }

            var detailIds = request.TestRequestDetails.Select(d => d.TestRequestDetailId).ToList();

            var rejectionEntries = await _context.TestResultHistoryEntries
                .AsNoTracking()
                .Where(h => detailIds.Contains(h.TestRequestDetailId) && h.Action.StartsWith("SampleRejected:"))
                .OrderByDescending(h => h.OccurredAt)
                .ThenByDescending(h => h.TestResultHistoryEntryId)
                .ToListAsync();

            var rejectionsByAction = rejectionEntries
                .GroupBy(h => h.Action)
                .ToDictionary(g => g.Key, g => g.First());

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .AsNoTracking()
                .Where(tt => tt.TechnicianId == technician.TechnicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            var retrievedAt = DateTime.Now;

            // --- FETCH COMBINED CLINICAL HISTORY ---
            var (conditions, allergies, medications) = await LoadCombinedClinicalHistoryAsync(request.PatientId);

            var vm = new ReceiveRequestViewModel
            {
                TestRequestId = request.TestRequestId,
                RequestDate = request.RequestDate,
                PatientName = string.Empty,
                DoctorName = request.Doctor == null ? "Not recorded" : $"{request.Doctor.FirstName} {request.Doctor.LastName}",
                Urgency = request.Urgency,
                Status = request.Status,
                PatientAge = CalculatePatientAge(request.Patient?.DOB),
                ClinicalNotes = request.ClinicalNotes,
                ConditionDetails = conditions,
                AllergyDetails = allergies,
                MedicationDetails = medications,
                ClinicalInformationRetrievedAt = retrievedAt,
                PatientConditions = conditions.Where(c => c.IsCurrent).Select(c => c.ConditionName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList(),
                PatientAllergies = allergies.Where(a => a.IsCurrent).Select(a => a.AllergyName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList(),
                PatientMedications = medications.Where(m => m.IsCurrentOn(retrievedAt)).Select(m => m.MedicationName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList()
            };

            var selectionMessages = new Dictionary<int, string>();
            var rejectedActions = rejectionsByAction.Keys.ToHashSet();
            bool canSelectTests = false;

            foreach (var sample in request.Samples.OrderBy(s => s.SampleId))
            {
                var linkedTest = request.TestRequestDetails.FirstOrDefault(d => FindSampleForTest(d, request)?.SampleId == sample.SampleId);
                rejectionsByAction.TryGetValue(SampleRejectionAction(sample.SampleId), out var rejection);
                bool isRejected = rejection != null;

                bool testNotStarted =
                    linkedTest != null &&
                    linkedTest.TestRequestDetailStatus == TestRequestDetailStatus.Submitted &&
                    !linkedTest.TechnicianId.HasValue &&
                    !linkedTest.TestStartDate.HasValue;

                bool canManageSample = testNotStarted && !sample.DateReceived.HasValue && !isRejected;
                string? unavailableReason = null;

                if (isRejected) unavailableReason = "This sample has been rejected.";
                else if (sample.DateReceived.HasValue) unavailableReason = "This sample has already been received.";
                else if (linkedTest == null) unavailableReason = "The sample cannot be matched reliably to one test. Ask the laboratory manager to check its test link.";
                else if (!testNotStarted) unavailableReason = "The linked test has already been selected or progressed.";

                if (sample.DateReceived.HasValue && !isRejected)
                {
                    var reason = linkedTest == null
                        ? "The sample-to-test link needs review by the laboratory manager."
                        : GetTestSelectionBlockReason(linkedTest, request, allowedTestTypeIds, rejectedActions);

                    selectionMessages[sample.SampleId] = reason ?? "Ready to select. Use Select Tests below to start this test.";
                    canSelectTests |= reason == null;
                }

                vm.Samples.Add(new SampleRowViewModel
                {
                    SampleId = sample.SampleId,
                    TestRequestDetailId = linkedTest?.TestRequestDetailId,
                    TestName = linkedTest?.TestType?.TestName ?? "Test link requires review",
                    SampleBarcode = sample.SampleBarcode ?? string.Empty,
                    SampleTypeId = sample.SampleTypeId,
                    SampleTypeName = sample.SampleType?.SampleTypeName ?? "Not recorded",
                    DateReceived = sample.DateReceived,
                    ReceivedByTechnicianName = sample.Technician == null ? string.Empty : $"{sample.Technician.FirstName} {sample.Technician.LastName}",
                    IsRejected = isRejected,
                    RejectionReason = rejection?.ActionNotes,
                    DateRejected = rejection?.OccurredAt,
                    RejectedByName = rejection?.ActorName,
                    CanReceive = canManageSample,
                    CanReject = canManageSample,
                    CanEditBarcode = canManageSample,
                    ActionUnavailableReason = unavailableReason
                });
            }

            vm.CanSelectTests = canSelectTests;
            ViewData["SampleSelectionMessages"] = selectionMessages;

            return View("Receive", vm);
        }

        // Confirms receipt of one sample.
        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ReceiveSample(
            int sampleId,
            bool barcodeConfirmed = false,
            string? sampleBarcode = null)
        {
            return ProcessSampleActionAsync(
                sampleId,
                "Receive",
                sampleBarcode,
                null,
                barcodeConfirmed);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UpdateSampleBarcode(
            int sampleId,
            string? sampleBarcode)
        {
            return ProcessSampleActionAsync(
                sampleId,
                "Barcode",
                sampleBarcode,
                null,
                false);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> RejectSample(
            int sampleId,
            string? rejectionReason,
            bool rejectionConfirmed = false)
        {
            return ProcessSampleActionAsync(
                sampleId,
                "Reject",
                null,
                rejectionReason,
                rejectionConfirmed);
        }

        // ============================================
        // SELECT AND PROCESS TESTS
        // ============================================
        [HttpGet]
        public IActionResult WaitingTests()
        {
            return RedirectToAction(
                nameof(Worklist),
                new { onlyAvailable = true });
        }

        public async Task<IActionResult> Worklist(
            string? searchTerm,
            TestRequestUrgency? urgency,
            TestRequestStatus? status,
            DateTime? fromDate,
            DateTime? toDate,
            bool onlyAvailable = false)
        {
            ViewData["OnlyAvailable"] = onlyAvailable;

            var technician = await GetCurrentTechnicianAsync();

            if (technician == null || !technician.IsActive)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .Where(tt => tt.TechnicianId == technician.TechnicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            var query = _context.TestRequests
                .Include(tr => tr.Patient)
                .Include(tr => tr.Doctor)
                .Include(tr => tr.Samples)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(d => d.TestType)
                .Where(tr =>
                    tr.Status == TestRequestStatus.Submitted ||
                    tr.Status == TestRequestStatus.SamplesReceived ||
                    tr.Status == TestRequestStatus.InProgress)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();

                if (int.TryParse(term, out int requestId))
                {
                    query = query.Where(tr =>
                        tr.TestRequestId == requestId ||
                        (tr.Patient.FirstName + " " + tr.Patient.LastName)
                            .Contains(term));
                }
                else
                {
                    query = query.Where(tr =>
                        (tr.Patient.FirstName + " " + tr.Patient.LastName)
                            .Contains(term));
                }
            }

            if (urgency.HasValue)
            {
                query = query.Where(tr => tr.Urgency == urgency.Value);
            }

            if (status.HasValue)
            {
                if (status == TestRequestStatus.Submitted ||
                    status == TestRequestStatus.SamplesReceived ||
                    status == TestRequestStatus.InProgress)
                {
                    query = query.Where(tr => tr.Status == status.Value);
                }
            }

            if (fromDate.HasValue)
            {
                query = query.Where(tr =>
                    tr.RequestDate >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                var end = toDate.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(tr => tr.RequestDate <= end);
            }

            var requests = await query
                .OrderByDescending(tr => tr.Urgency)
                .ThenBy(tr => tr.RequestDate)
                .ToListAsync();

            var rejectedActions = await LoadRejectedSampleActionsAsync(
                requests.Select(tr => tr.TestRequestId));

            var rows = new List<WorklistRowViewModel>();

            foreach (var tr in requests)
            {
                var available = tr.TestRequestDetails.Count(d =>
                    d.TestRequestDetailStatus ==
                        TestRequestDetailStatus.Submitted &&
                    !d.TechnicianId.HasValue &&
                    !d.TestStartDate.HasValue &&
                    GetTestSelectionBlockReason(
                        d,
                        tr,
                        allowedTestTypeIds,
                        rejectedActions) == null);

                if (available == 0)
                    continue;

                rows.Add(new WorklistRowViewModel
                {
                    TestRequestId = tr.TestRequestId,
                    RequestDate = tr.RequestDate,
                    PatientName =
                        $"{tr.Patient.FirstName} {tr.Patient.LastName}",
                    DoctorName =
                        $"{tr.Doctor.FirstName} {tr.Doctor.LastName}",
                    Urgency = tr.Urgency,
                    RequestStatus = tr.Status,
                    AvailableToMe = available,
                    InProgressByMe = 0
                });
            }

            var vm = new WorklistViewModel
            {
                SearchTerm = searchTerm,
                Urgency = urgency,
                Status = status,
                FromDate = fromDate,
                ToDate = toDate,
                Requests = rows,

                UrgencyOptions = Enum.GetValues<TestRequestUrgency>()
                    .Select(u => new SelectListItem
                    {
                        Value = u.ToString(),
                        Text = u.ToString()
                    })
                    .ToList(),

                StatusOptions = new List<SelectListItem>
                {
                    new()
                    {
                        Value = TestRequestStatus.Submitted.ToString(),
                        Text = "Submitted / partial receipt"
                    },
                    new()
                    {
                        Value = TestRequestStatus.SamplesReceived.ToString(),
                        Text = "Samples Received"
                    },
                    new()
                    {
                        Value = TestRequestStatus.InProgress.ToString(),
                        Text = "In Progress"
                    }
                }
            };

            return View(vm);
        }

        [HttpGet]
        [Authorize(Roles = "Technician")]
        public async Task<IActionResult> AvailableTests(int id)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null || !technician.IsActive)
                return Forbid();

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .AsNoTracking()
                .Where(tt => tt.TechnicianId == technician.TechnicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            // Load request, doctor, patient, and tests
            var request = await _context.TestRequests
                .AsNoTracking()
                .Include(tr => tr.Doctor)
                .Include(tr => tr.Patient)
                .Include(tr => tr.Samples)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(d => d.TestType)
                        .ThenInclude(t => t.TestCategory)
                .Include(tr => tr.TestRequestDetails)
                    .ThenInclude(d => d.Technician)
                .FirstOrDefaultAsync(tr => tr.TestRequestId == id);

            if (request == null)
                return NotFound();

            if (!CanManageRequestSamples(request.Status))
            {
                TempData["ErrorMessage"] = "This request is not available for test selection.";
                return RedirectToAction(nameof(Worklist));
            }

            var visibleTests = request.TestRequestDetails.ToList();

            if (!visibleTests.Any())
            {
                TempData["ErrorMessage"] = "There are no tests on this request.";
                return RedirectToAction(nameof(Worklist));
            }

            var now = DateTime.Now;
            var requestDetailIds = request.TestRequestDetails.Select(d => d.TestRequestDetailId).ToList();

            var rejectedSampleActions = await _context.TestResultHistoryEntries
                .AsNoTracking()
                .Where(h => requestDetailIds.Contains(h.TestRequestDetailId) && h.Action.StartsWith("SampleRejected:"))
                .Select(h => h.Action)
                .ToListAsync();

            var selectionBlockReasons = visibleTests.ToDictionary(
                d => d.TestRequestDetailId,
                d => GetTestSelectionBlockReason(d, request, allowedTestTypeIds, rejectedSampleActions));

            ViewData["SelectionBlockReasons"] = selectionBlockReasons;

            var vm = new AvailableTestsViewModel
            {
                TestRequestId = request.TestRequestId,
                RequestNumber = request.RequestNumber ?? string.Empty,
                RequestDate = request.RequestDate,
                PatientName = string.Empty,
                DoctorName = request.Doctor == null ? "Not recorded" : $"{request.Doctor.FirstName} {request.Doctor.LastName}",
                Urgency = request.Urgency,
                Status = request.Status,
                Tests = visibleTests.Select(d =>
                {
                    DateTime? expected = d.TestStartDate.HasValue ? d.TestStartDate.Value.AddMinutes(d.TestType.TurnAroundTime) : null;
                    bool completed = d.TestRequestDetailStatus == TestRequestDetailStatus.Completed;

                    return new TestDetailRowViewModel
                    {
                        TestRequestDetailId = d.TestRequestDetailId,
                        TestName = d.TestType.TestName ?? string.Empty,
                        CategoryName = d.TestType.TestCategory?.CategoryName ?? "Not recorded",
                        Units = d.TestType.UnitsOfMeasurement ?? string.Empty,
                        NormalRangeMin = d.TestType.NormalRangeMin,
                        NormalRangeMax = d.TestType.NormalRangeMax,
                        TurnAroundTime = d.TestType.TurnAroundTime,
                        DetailStatus = d.TestRequestDetailStatus,
                        VerificationStatus = d.VerificationStatus,
                        TechnicianId = d.TechnicianId,
                        TechnicianName = d.Technician == null ? null : $"{d.Technician.FirstName} {d.Technician.LastName}",
                        TestStartDate = d.TestStartDate,
                        ExpectedCompletion = expected,
                        IsOverdue = d.TestRequestDetailStatus == TestRequestDetailStatus.InProgress && expected.HasValue && now > expected.Value,
                        AlreadyCompleted = completed,
                        IsAssignedToMe = d.TechnicianId == technician.TechnicianId,
                        IsAssignedToOther = d.TechnicianId.HasValue && d.TechnicianId != technician.TechnicianId,
                        CanBeSelectedByMe = selectionBlockReasons[d.TestRequestDetailId] == null
                    };
                }).ToList()
            };

            // --- MAP CLINICAL INFORMATION ---
            vm.CanShowPatientContext = true;
            var retrievedAt = DateTime.Now;

            // Fetch from BOTH Patient tables and Doctor PatientClinicalHistory table
            var (conditions, allergies, medications) = await LoadCombinedClinicalHistoryAsync(request.PatientId);

            vm.ClinicalNotes = request.ClinicalNotes;
            vm.PatientAge = CalculatePatientAge(request.Patient?.DOB);
            vm.ConditionDetails = conditions;
            vm.AllergyDetails = allergies;
            vm.MedicationDetails = medications;
            vm.ClinicalInformationRetrievedAt = retrievedAt;

            vm.PatientConditions = conditions.Where(c => c.IsCurrent).Select(c => c.ConditionName).ToList();
            vm.PatientAllergies = allergies.Where(a => a.IsCurrent).Select(a => a.AllergyName).ToList();
            vm.PatientMedications = medications.Where(m => m.IsCurrentOn(retrievedAt)).Select(m => m.MedicationName).ToList();

            return View(vm);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelectTest(int detailId)
        {
            if (detailId <= 0)
                return BadRequest("A valid test detail ID is required.");

            int? requestId = null;

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

                var technician = await GetCurrentTechnicianAsync();

                if (technician == null || !technician.IsActive)
                    return Forbid();

                var detail = await _context.TestRequestDetails
                    .Include(d => d.TestType)
                        .ThenInclude(t => t.TestTypeConsumables)
                            .ThenInclude(tc => tc.Consumable)
                    .Include(d => d.TestRequest)
                        .ThenInclude(tr => tr.Samples)
                    .Include(d => d.TestRequest)
                        .ThenInclude(tr => tr.TestRequestDetails)
                            .ThenInclude(d => d.TestType)
                    .FirstOrDefaultAsync(d =>
                        d.TestRequestDetailId == detailId);

                if (detail == null)
                    return NotFound();

                requestId = detail.TestRequestId;

                IActionResult Reject(string message)
                {
                    TempData["ErrorMessage"] = message;

                    return RedirectToAction(
                        nameof(AvailableTests),
                        new { id = detail.TestRequestId });
                }

                if (detail.TestRequestDetailStatus !=
                        TestRequestDetailStatus.Submitted ||
                    detail.TechnicianId.HasValue ||
                    detail.TestStartDate.HasValue)
                {
                    return Reject(
                        "This test has already been selected. Refresh the list.");
                }

                if (!CanManageRequestSamples(detail.TestRequest.Status))
                {
                    TempData["ErrorMessage"] =
                        "This request is not available for test selection.";

                    return RedirectToAction(nameof(Worklist));
                }

                var canPerform = await _context.TechnicianTestTypes
                    .AnyAsync(tt =>
                        tt.TechnicianId == technician.TechnicianId &&
                        tt.TestTypeId == detail.TestTypeId);

                if (!canPerform)
                {
                    return Reject(
                        "You are not assigned to perform this test type.");
                }

                if (!detail.TestType.IsActive)
                {
                    return Reject(
                        "This test type is inactive. Contact the laboratory manager.");
                }

                var requiredSample = FindSampleForTest(
                    detail,
                    detail.TestRequest);

                if (requiredSample == null)
                {
                    return Reject(
                        "The required sample cannot be matched reliably to this test. " +
                        "Ask the laboratory manager to check the sample link.");
                }

                var rejectionAction =
                    SampleRejectionAction(requiredSample.SampleId);

                var requestDetailIds = detail.TestRequest.TestRequestDetails
                    .Select(d => d.TestRequestDetailId)
                    .ToList();

                bool sampleRejected =
                    await _context.TestResultHistoryEntries.AnyAsync(h =>
                        requestDetailIds.Contains(h.TestRequestDetailId) &&
                        h.Action == rejectionAction);

                if (sampleRejected)
                {
                    return Reject(
                        "The sample required for this test has been rejected. " +
                        "This test cannot be started.");
                }

                if (!requiredSample.DateReceived.HasValue)
                {
                    return Reject(
                        "Receive the sample required for this test before selecting it.");
                }

                var consumables = detail.TestType.TestTypeConsumables
                    .OrderBy(tc => tc.ConsumableId)
                    .ToList();

                if (!consumables.Any())
                {
                    return Reject(
                        "No consumables are configured for this test. " +
                        "Ask the laboratory manager to configure them.");
                }

                if (consumables.Any(tc => tc.Quantity <= 0))
                {
                    return Reject(
                        "A required consumable has an invalid quantity. " +
                        "Ask the laboratory manager to correct the test setup.");
                }

                var unavailable = consumables
                    .Where(tc =>
                        tc.Consumable == null ||
                        !tc.Consumable.IsActive)
                    .Select(tc =>
                        tc.Consumable?.ConsumableName ??
                        $"Consumable #{tc.ConsumableId}")
                    .ToList();

                if (unavailable.Any())
                {
                    return Reject(
                        "Missing or inactive consumables: " +
                        string.Join(", ", unavailable) + ".");
                }

                var shortages = consumables
                    .Where(tc =>
                        tc.Consumable.QuantityOnHand < tc.Quantity)
                    .Select(tc =>
                        $"{tc.Consumable.ConsumableName} " +
                        $"(required: {tc.Quantity}, " +
                        $"available: {tc.Consumable.QuantityOnHand})")
                    .ToList();

                if (shortages.Any())
                {
                    return Reject(
                        "Insufficient stock: " +
                        string.Join("; ", shortages) +
                        ". The test was not started.");
                }

                foreach (var tc in consumables)
                {
                    tc.Consumable.QuantityOnHand -= tc.Quantity;
                }

                detail.TechnicianId = technician.TechnicianId;
                detail.TestStartDate = DateTime.Now;
                detail.TestRequestDetailStatus =
                    TestRequestDetailStatus.InProgress;

                detail.TestRequest.Status = TestRequestStatus.InProgress;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    $"Test '{detail.TestType.TestName}' is now in progress. " +
                    "Required consumables were deducted.";

                return RedirectToAction(
                    nameof(AvailableTests),
                    new { id = detail.TestRequestId });
            }
            catch (SqlException ex) when (ex.Number == 1205)
            {
                _context.ChangeTracker.Clear();

                TempData["ErrorMessage"] =
                    "Another operation changed the test or stock at the same time. " +
                    "Refresh the page and try again.";

                return requestId.HasValue
                    ? RedirectToAction(
                        nameof(AvailableTests),
                        new { id = requestId.Value })
                    : RedirectToAction(nameof(Worklist));
            }
            catch (DbUpdateException ex)
                when (ex.InnerException is SqlException sql &&
                      sql.Number == 1205)
            {
                _context.ChangeTracker.Clear();

                TempData["ErrorMessage"] =
                    "Another operation changed the test or stock at the same time. " +
                    "Refresh the page and try again.";

                return requestId.HasValue
                    ? RedirectToAction(
                        nameof(AvailableTests),
                        new { id = requestId.Value })
                    : RedirectToAction(nameof(Worklist));
            }
        }

        // ============================================
        // MY IN-PROGRESS TESTS
        // ============================================
        public async Task<IActionResult> InProgressTests(
            string? searchTerm,
            TestRequestUrgency? urgency,
            DateTime? fromDate,
            DateTime? toDate,
            string? dueState = null)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            dueState = dueState?.Trim().ToLowerInvariant();

            if (dueState != "overdue" && dueState != "nearing")
                dueState = "all";

            ViewData["DueState"] = dueState;

            var query = _context.TestRequestDetails
                .AsNoTracking()
                .Include(d => d.TestType)
                    .ThenInclude(t => t.TestCategory)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.Doctor)
                .Where(d =>
                    d.TechnicianId == technician.TechnicianId
                    && d.TestRequestDetailStatus ==
                        TestRequestDetailStatus.InProgress
                    && d.TestRequest.Status != TestRequestStatus.Cancelled
                    && d.TestRequest.Status != TestRequestStatus.ReleasedbyDoctor)
                .AsQueryable();

            searchTerm = searchTerm?.Trim();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var requestText = searchTerm.TrimStart('#');

                if (int.TryParse(requestText, out int requestId)
                    && requestId > 0)
                {
                    query = query.Where(d =>
                        d.TestRequestId == requestId);
                }
                else
                {
                    query = query.Where(d => false);

                    TempData["ErrorMessage"] =
                        "Enter a valid request number, for example 12.";
                }
            }

            if (urgency.HasValue)
                query = query.Where(d =>
                    d.TestRequest.Urgency == urgency.Value);

            if (fromDate.HasValue)
                query = query.Where(d =>
                    d.TestRequest.RequestDate >= fromDate.Value.Date);

            if (toDate.HasValue)
            {
                var end = toDate.Value.Date.AddDays(1).AddTicks(-1);

                query = query.Where(d =>
                    d.TestRequest.RequestDate <= end);
            }

            var now = DateTime.Now;

            var rows = await query
                .OrderBy(d => d.TestStartDate)
                .Select(d => new InProgressTestRowViewModel
                {
                    TestRequestDetailId = d.TestRequestDetailId,
                    TestRequestId = d.TestRequestId,
                    RequestDate = d.TestRequest.RequestDate,
                    PatientName = string.Empty,

                    DoctorName =
                        d.TestRequest.Doctor.FirstName + " "
                        + d.TestRequest.Doctor.LastName,

                    TestName = d.TestType.TestName,
                    CategoryName = d.TestType.TestCategory.CategoryName,
                    Urgency = d.TestRequest.Urgency,
                    TestStartDate = d.TestStartDate,

                    ExpectedCompletion = d.TestStartDate.HasValue
                        ? d.TestStartDate.Value
                            .AddMinutes(d.TestType.TurnAroundTime)
                        : (DateTime?)null,

                    IsOverdue = d.TestStartDate.HasValue
                        && now >= d.TestStartDate.Value
                            .AddMinutes(d.TestType.TurnAroundTime)
                })
                .ToListAsync();

            if (dueState == "overdue")
            {
                rows = rows
                    .Where(row => row.IsOverdue)
                    .ToList();
            }
            else if (dueState == "nearing")
            {
                rows = rows
                    .Where(row => IsNearingTurnaroundLimit(
                        row.TestStartDate,
                        row.ExpectedCompletion,
                        now))
                    .ToList();
            }

            rows = rows
                .OrderByDescending(row => row.Urgency)
                .ThenBy(row =>
                    row.ExpectedCompletion ?? DateTime.MaxValue)
                .ThenBy(row => row.TestRequestDetailId)
                .ToList();

            var vm = new InProgressTestsViewModel
            {
                SearchTerm = searchTerm,
                Urgency = urgency,
                FromDate = fromDate,
                ToDate = toDate,
                Tests = rows,

                UrgencyOptions = Enum.GetValues<TestRequestUrgency>()
                    .Select(u => new SelectListItem
                    {
                        Value = u.ToString(),
                        Text = u.ToString()
                    })
                    .ToList()
            };

            return View(vm);
        }

        // ============================================
        // CAPTURE RESULTS
        // ============================================
        public async Task<IActionResult> CaptureResult(int id)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var detail = await _context.TestRequestDetails
                .AsNoTracking()
                .Include(d => d.TestType)
                    .ThenInclude(t => t.TestCategory)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.Doctor)
                .Include(d => d.TestRequest) // <-- ADDED to access Patient details
                    .ThenInclude(tr => tr.Patient)
                .FirstOrDefaultAsync(d => d.TestRequestDetailId == id);

            if (detail == null)
                return NotFound();

            if (detail.TechnicianId != technician.TechnicianId)
            {
                TempData["ErrorMessage"] =
                    "This test is not assigned to you.";

                return RedirectToAction(nameof(InProgressTests));
            }

            if (detail.TestRequestDetailStatus != TestRequestDetailStatus.InProgress ||
                detail.VerificationStatus != VerificationStatus.Pending ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "This test is not currently in progress.";

                return RedirectToAction(nameof(InProgressTests));
            }

            var retrievedAt = DateTime.Now;

            // --- FETCH COMBINED CLINICAL HISTORY ---
            var (conditions, allergies, medications) = await LoadCombinedClinicalHistoryAsync(detail.TestRequest.PatientId);

            var vm = new CaptureResultViewModel
            {
                TestRequestDetailId = detail.TestRequestDetailId,
                TestRequestId = detail.TestRequestId,
                RequestNumber = detail.TestRequest.RequestNumber ?? string.Empty,

                PatientName = string.Empty,
                PatientAge = CalculatePatientAge(detail.TestRequest.Patient?.DOB),

                DoctorName = detail.TestRequest.Doctor == null
                    ? string.Empty
                    : $"{detail.TestRequest.Doctor.FirstName} " +
                      $"{detail.TestRequest.Doctor.LastName}",

                ClinicalNotes = detail.TestRequest.ClinicalNotes,

                ConditionDetails = conditions,
                AllergyDetails = allergies,
                MedicationDetails = medications,
                ClinicalInformationRetrievedAt = retrievedAt,

                PatientConditions = conditions
                    .Where(c => c.IsCurrent)
                    .Select(c => c.ConditionName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                PatientAllergies = allergies
                    .Where(a => a.IsCurrent)
                    .Select(a => a.AllergyName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                PatientMedications = medications
                    .Where(m => m.IsCurrentOn(retrievedAt))
                    .Select(m => m.MedicationName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                TestName = detail.TestType.TestName,
                CategoryName = detail.TestType.TestCategory?.CategoryName,
                Units = detail.TestType.UnitsOfMeasurement,
                NormalRangeMin = detail.TestType.NormalRangeMin,
                NormalRangeMax = detail.TestType.NormalRangeMax,
                NormalQualitativeValue = detail.TestType.NormalQualitativeValue,

                ResultValue = detail.ResultValue,
                ResultNotes = detail.ResultNotes,
                InputResultValue = detail.ResultValue,
                InputResultNotes = detail.ResultNotes
            };

            return View(vm);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CaptureResult(
            [Bind("TestRequestDetailId,InputResultValue,InputResultNotes")]
            CaptureResultViewModel model)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            if (model.TestRequestDetailId <= 0)
                return BadRequest("A valid test ID is required.");

            var detail = await _context.TestRequestDetails
                .Include(d => d.TestType)
                .Include(d => d.TestRequest)
                .FirstOrDefaultAsync(d =>
                    d.TestRequestDetailId == model.TestRequestDetailId);

            if (detail == null)
                return NotFound();

            if (detail.TechnicianId != technician.TechnicianId ||
                detail.TestRequestDetailStatus != TestRequestDetailStatus.InProgress ||
                detail.VerificationStatus != VerificationStatus.Pending ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "This test is no longer available for capture.";

                return RedirectToAction(nameof(InProgressTests));
            }

            var value = model.InputResultValue?.Trim();

            var isQualitative =
                !string.IsNullOrWhiteSpace(detail.TestType.NormalQualitativeValue);

            var errors = new List<(string Field, string Message)>();

            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add((
                    nameof(model.InputResultValue),
                    "Result value is required."));
            }
            else if (!isQualitative &&
                !decimal.TryParse(
                    value,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out _))
            {
                errors.Add((
                    nameof(model.InputResultValue),
                    "Enter a valid number, such as 4.5. " +
                    "Use a decimal point and do not include commas or units."));
            }

            if (model.InputResultNotes?.Length > 1000)
            {
                errors.Add((
                    nameof(model.InputResultNotes),
                    "Result notes must not exceed 1,000 characters."));
            }

            if (errors.Count > 0)
            {
                ModelState.Clear();

                foreach (var error in errors)
                {
                    ModelState.AddModelError(error.Field, error.Message);
                }

                var result = await CaptureResult(model.TestRequestDetailId);

                if (result is ViewResult viewResult &&
                    viewResult.Model is CaptureResultViewModel refreshedModel)
                {
                    refreshedModel.InputResultValue = model.InputResultValue;
                    refreshedModel.InputResultNotes = model.InputResultNotes;

                    viewResult.ViewName = nameof(CaptureResult);
                }

                return result;
            }

            var previousResultValue = detail.ResultValue;
            var previousResultNotes = detail.ResultNotes;
            var previousResultFlag = detail.ResultFlag;
            var previousVerificationStatus = detail.VerificationStatus;

            var flag = ComputeResultFlag(value!, detail.TestType);

            detail.ResultValue = value;
            detail.ResultNotes = model.InputResultNotes?.Trim();
            detail.ResultFlag = flag;
            detail.IsAbnormal = flag != ResultFlag.Normal;

            detail.ReferenceRange = isQualitative
                ? detail.TestType.NormalQualitativeValue!.Trim()
                : $"{detail.TestType.NormalRangeMin} – " +
                  $"{detail.TestType.NormalRangeMax} " +
                  $"{detail.TestType.UnitsOfMeasurement}";

            detail.TestCompletionDate = DateTime.Now;
            detail.TestRequestDetailStatus = TestRequestDetailStatus.Completed;

            detail.VerificationStatus = VerificationStatus.Pending;
            detail.VerifiedByTechnicianId = null;
            detail.VerificationDateTime = null;

            var allOtherTestsCaptured = await _context.TestRequestDetails
                .Where(d => d.TestRequestId == detail.TestRequestId &&
                            d.TestRequestDetailId != detail.TestRequestDetailId)
                .AllAsync(d =>
                    d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                    d.ResultValue != null && d.ResultValue != "" &&
                    d.VerificationStatus != VerificationStatus.ToBeReviewed);
            detail.TestRequest.Status = allOtherTestsCaptured
                ? TestRequestStatus.Completed
                : TestRequestStatus.InProgress;

            AddTestResultHistory(
                detail: detail,
                technician: technician,
                action: "Captured",
                previousResultValue: previousResultValue,
                previousResultNotes: previousResultNotes,
                previousResultFlag: previousResultFlag,
                previousVerificationStatus: previousVerificationStatus,
                actionNotes:
                    "Result captured and submitted for independent verification.");

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] =
                $"Result saved for '{detail.TestType.TestName}' " +
                $"(flag: {flag}). Awaiting independent verification.";

            return RedirectToAction(nameof(InProgressTests));
        }

        private static ResultFlag ComputeResultFlag(
            string resultValue,
            TestType testType)
        {
            var value = resultValue?.Trim();

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(
                    "Result value is required.",
                    nameof(resultValue));
            }

            if (!string.IsNullOrWhiteSpace(testType.NormalQualitativeValue))
            {
                return string.Equals(
                    value,
                    testType.NormalQualitativeValue.Trim(),
                    StringComparison.OrdinalIgnoreCase)
                        ? ResultFlag.Normal
                        : ResultFlag.Abnormal;
            }

            if (!decimal.TryParse(
                value,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var numeric))
            {
                throw new ArgumentException(
                    "A valid numeric result is required for this test.",
                    nameof(resultValue));
            }

            if (numeric < testType.NormalRangeMin)
                return ResultFlag.Low;

            if (numeric > testType.NormalRangeMax)
                return ResultFlag.High;

            return ResultFlag.Normal;
        }

        // ============================================
        // RESULT VERIFICATION
        // ============================================
        public async Task<IActionResult> PendingVerifications(
            string? searchTerm,
            TestRequestUrgency? urgency,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var technicianId = technician.TechnicianId;

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .Where(tt => tt.TechnicianId == technicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            var query = _context.TestRequestDetails
                .AsNoTracking()
                .Where(d =>
                    d.VerificationStatus == VerificationStatus.Pending &&
                    d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                    d.TechnicianId != null &&
                    d.TestRequest.Status != TestRequestStatus.Cancelled &&
                    d.TestRequest.Status != TestRequestStatus.ReleasedbyDoctor &&
                    (
                        d.TechnicianId == technicianId ||
                        allowedTestTypeIds.Contains(d.TestTypeId)
                    ));

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();

                if (int.TryParse(term.TrimStart('#'), out int requestId))
                {
                    query = query.Where(d =>
                        d.TestRequestId == requestId ||
                        (d.TestRequest.RequestNumber != null &&
                         d.TestRequest.RequestNumber.Contains(term)) ||
                        d.TestType.TestName.Contains(term));
                }
                else
                {
                    query = query.Where(d =>
                        (d.TestRequest.RequestNumber != null &&
                         d.TestRequest.RequestNumber.Contains(term)) ||
                        d.TestType.TestName.Contains(term));
                }
            }

            if (urgency.HasValue)
            {
                query = query.Where(d =>
                    d.TestRequest.Urgency == urgency.Value);
            }

            if (fromDate.HasValue)
            {
                var start = fromDate.Value.Date;

                query = query.Where(d =>
                    d.TestCompletionDate >= start);
            }

            if (toDate.HasValue)
            {
                var lastDate = toDate.Value.Date;

                if (lastDate < DateTime.MaxValue.Date)
                {
                    var endExclusive = lastDate.AddDays(1);

                    query = query.Where(d =>
                        d.TestCompletionDate < endExclusive);
                }
            }

            var rows = await query
                .OrderByDescending(d => d.TestRequest.Urgency)
                .ThenBy(d => d.TestCompletionDate)
                .Select(d => new PendingVerificationRowViewModel
                {
                    TestRequestDetailId = d.TestRequestDetailId,
                    TestRequestId = d.TestRequestId,
                    RequestNumber = d.TestRequest.RequestNumber ?? string.Empty,

                    TestName = d.TestType.TestName,
                    CategoryName = d.TestType.TestCategory == null
                        ? string.Empty
                        : d.TestType.TestCategory.CategoryName,

                    PatientName = string.Empty,

                    PerformedBy = d.Technician == null
                        ? "Not recorded"
                        : d.Technician.FirstName + " " + d.Technician.LastName,

                    CompletedDate = d.TestCompletionDate,
                    Urgency = d.TestRequest.Urgency,
                    IsAbnormal = d.IsAbnormal == true,

                    IsPerformedByMe = d.TechnicianId == technicianId,

                    CanVerify = d.TechnicianId != technicianId &&
                        allowedTestTypeIds.Contains(d.TestTypeId)
                })
                .ToListAsync();

            var vm = new PendingVerificationsViewModel
            {
                SearchTerm = searchTerm,
                Urgency = urgency,
                FromDate = fromDate,
                ToDate = toDate,
                Tests = rows,

                UrgencyOptions = Enum.GetValues<TestRequestUrgency>()
                    .Select(u => new SelectListItem
                    {
                        Value = u.ToString(),
                        Text = u.ToString()
                    })
                    .ToList()
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> VerifyResult(int id)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var detail = await LoadDetailForVerification(id);

            if (detail == null)
                return NotFound();

            if (detail.TestRequestDetailStatus != TestRequestDetailStatus.Completed ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "Only completed results on an unreleased, non-cancelled " +
                    "request can be verified.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            if (detail.VerificationStatus != VerificationStatus.Pending ||
                detail.TechnicianId == null)
            {
                TempData["ErrorMessage"] =
                    "This test is not awaiting verification.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            if (detail.TechnicianId == technician.TechnicianId)
            {
                TempData["ErrorMessage"] =
                    "You cannot verify your own result.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            var canVerify = await _context.TechnicianTestTypes
                .AnyAsync(tt =>
                    tt.TechnicianId == technician.TechnicianId &&
                    tt.TestTypeId == detail.TestTypeId);

            if (!canVerify)
            {
                TempData["ErrorMessage"] =
                    "You are not assigned to verify this test type.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            var vm = await BuildVerifyVmWithHistoryAsync(
                detail,
                isRevision: false);

            return View(vm);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyResult(
            int detailId,
            string action,
            string? reviewNotes)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var detail = await LoadDetailForVerification(detailId);

            if (detail == null)
                return NotFound();

            if (detail.TestRequestDetailStatus != TestRequestDetailStatus.Completed ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "Only captured results on an unreleased, non-cancelled " +
                    "request can be verified.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            if (detail.VerificationStatus != VerificationStatus.Pending ||
                detail.TechnicianId == technician.TechnicianId ||
                detail.TechnicianId == null)
            {
                TempData["ErrorMessage"] =
                    "This test is no longer awaiting your verification, " +
                    "or you performed the test yourself.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            var canVerify = await _context.TechnicianTestTypes
                .AnyAsync(tt =>
                    tt.TechnicianId == technician.TechnicianId &&
                    tt.TestTypeId == detail.TestTypeId);

            if (!canVerify)
            {
                TempData["ErrorMessage"] =
                    "You are not assigned to verify this test type.";

                return RedirectToAction(nameof(PendingVerifications));
            }

            if (action != "verify" && action != "return")
            {
                TempData["ErrorMessage"] =
                    "Choose Verify or Return for Revision.";

                return RedirectToAction(
                    nameof(VerifyResult),
                    new { id = detailId });
            }

            if (action == "return" && string.IsNullOrWhiteSpace(reviewNotes))
            {
                TempData["ErrorMessage"] =
                    "A note is required when returning a result.";

                return RedirectToAction(
                    nameof(VerifyResult),
                    new { id = detailId });
            }

            var previousResultValue = detail.ResultValue;
            var previousResultNotes = detail.ResultNotes;
            var previousResultFlag = detail.ResultFlag;
            var previousVerificationStatus = detail.VerificationStatus;

            var now = DateTime.Now;

            var trimmedReviewNotes = string.IsNullOrWhiteSpace(reviewNotes)
                ? null
                : reviewNotes.Trim();

            if (action == "verify")
            {
                detail.VerificationStatus = VerificationStatus.Verified;
                detail.VerifiedByTechnicianId = technician.TechnicianId;
                detail.VerificationDateTime = now;

                detail.ReviewNotes = null;

                var allOtherResultsVerified = await _context.TestRequestDetails
                    .Where(d =>
                        d.TestRequestId == detail.TestRequestId &&
                        d.TestRequestDetailId != detail.TestRequestDetailId)
                    .AllAsync(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Verified &&
                        d.TechnicianId.HasValue &&
                        d.VerifiedByTechnicianId.HasValue &&
                        d.VerifiedByTechnicianId != d.TechnicianId &&
                        d.VerificationDateTime.HasValue);

                var allOtherTestsCaptured = await _context.TestRequestDetails
                    .Where(d => d.TestRequestId == detail.TestRequestId &&
                                d.TestRequestDetailId != detail.TestRequestDetailId)
                    .AllAsync(d =>
                        d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.ResultValue != null && d.ResultValue != "" &&
                        d.VerificationStatus != VerificationStatus.ToBeReviewed);
                detail.TestRequest.Status = allOtherTestsCaptured
                    ? TestRequestStatus.Completed
                    : TestRequestStatus.InProgress;

                AddTestResultHistory(
                    detail: detail,
                    technician: technician,
                    action: "Verified",
                    previousResultValue: previousResultValue,
                    previousResultNotes: previousResultNotes,
                    previousResultFlag: previousResultFlag,
                    previousVerificationStatus: previousVerificationStatus,
                    actionNotes: trimmedReviewNotes ??
                        "Result independently verified.");

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] =
                    $"Result for '{detail.TestType.TestName}' verified.";

                if (allOtherResultsVerified)
                {
                    await NotifyDoctorIfAllVerifiedAsync(detail.TestRequestId);
                }
            }
            else
            {
                detail.VerificationStatus = VerificationStatus.ToBeReviewed;

                detail.VerifiedByTechnicianId = null;
                detail.VerificationDateTime = null;

                detail.ReviewNotes = trimmedReviewNotes;
                detail.TestRequest.Status = TestRequestStatus.InProgress;

                _context.TestReviews.Add(new TestReview
                {
                    TestRequestDetailId = detail.TestRequestDetailId,
                    ReviewerTechnicianId = technician.TechnicianId,
                    ReviewNotes = trimmedReviewNotes!,
                    ReviewDate = now
                });

                AddTestResultHistory(
                    detail: detail,
                    technician: technician,
                    action: "Returned",
                    previousResultValue: previousResultValue,
                    previousResultNotes: previousResultNotes,
                    previousResultFlag: previousResultFlag,
                    previousVerificationStatus: previousVerificationStatus,
                    actionNotes: trimmedReviewNotes);

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] =
                    $"Result for '{detail.TestType.TestName}' " +
                    "returned to the performing technician for revision.";
            }

            return RedirectToAction(nameof(PendingVerifications));
        }

        // ============================================
        // RETURNED RESULTS AND REVISION
        // ============================================
        public async Task<IActionResult> ToBeReviewed(
            string? searchTerm,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var query = _context.TestRequestDetails
                .AsNoTracking()
                .Where(d =>
                    d.TechnicianId == technician.TechnicianId &&
                    d.VerificationStatus == VerificationStatus.ToBeReviewed &&
                    d.TestRequest.Status != TestRequestStatus.Cancelled &&
                    d.TestRequest.Status != TestRequestStatus.ReleasedbyDoctor);

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();

                if (int.TryParse(term.TrimStart('#'), out int requestId))
                {
                    query = query.Where(d =>
                        d.TestRequestId == requestId ||
                        (d.TestRequest.RequestNumber != null &&
                         d.TestRequest.RequestNumber.Contains(term)) ||
                        d.TestType.TestName.Contains(term));
                }
                else
                {
                    query = query.Where(d =>
                        (d.TestRequest.RequestNumber != null &&
                         d.TestRequest.RequestNumber.Contains(term)) ||
                        d.TestType.TestName.Contains(term));
                }
            }

            var rowsQuery = query.Select(d => new ToBeReviewedRowViewModel
            {
                TestRequestDetailId = d.TestRequestDetailId,
                TestRequestId = d.TestRequestId,
                TestName = d.TestType.TestName,

                PatientName = string.Empty,

                ReturnedBy = d.TestReviews
                    .OrderByDescending(r => r.ReviewDate)
                    .ThenByDescending(r => r.TestReviewId)
                    .Select(r => r.ReviewerTechnician == null
                        ? "Reviewer unavailable"
                        : r.ReviewerTechnician.FirstName + " " +
                          r.ReviewerTechnician.LastName)
                    .FirstOrDefault()
                    ?? (d.VerifiedByTechnician == null
                        ? "Not recorded"
                        : d.VerifiedByTechnician.FirstName + " " +
                          d.VerifiedByTechnician.LastName),

                ReturnedDate = d.TestReviews
                    .OrderByDescending(r => r.ReviewDate)
                    .ThenByDescending(r => r.TestReviewId)
                    .Select(r => (DateTime?)r.ReviewDate)
                    .FirstOrDefault()
                    ?? d.VerificationDateTime,

                LastNote = d.TestReviews
                    .OrderByDescending(r => r.ReviewDate)
                    .ThenByDescending(r => r.TestReviewId)
                    .Select(r => r.ReviewNotes)
                    .FirstOrDefault()
                    ?? d.ReviewNotes
                    ?? "No return reason recorded."
            });

            if (fromDate.HasValue)
            {
                var start = fromDate.Value.Date;

                rowsQuery = rowsQuery.Where(r =>
                    r.ReturnedDate >= start);
            }

            if (toDate.HasValue)
            {
                var lastDate = toDate.Value.Date;

                if (lastDate < DateTime.MaxValue.Date)
                {
                    var endExclusive = lastDate.AddDays(1);

                    rowsQuery = rowsQuery.Where(r =>
                        r.ReturnedDate < endExclusive);
                }
            }

            var rows = await rowsQuery
                .OrderBy(r => r.ReturnedDate)
                .ThenBy(r => r.TestRequestDetailId)
                .ToListAsync();

            var vm = new ToBeReviewedViewModel
            {
                SearchTerm = searchTerm,
                FromDate = fromDate,
                ToDate = toDate,
                Tests = rows
            };

            return View(vm);
        }

        private async Task<VerifyResultViewModel> BuildVerifyVmWithHistoryAsync(
    TestRequestDetail detail,
    bool isRevision)
        {
            // --- FETCH COMBINED CLINICAL HISTORY ---
            var (conditions, allergies, medications) = await LoadCombinedClinicalHistoryAsync(detail.TestRequest.PatientId);

            // Pass the combined lists to the VM builder
            var vm = BuildVerifyVm(detail, isRevision, conditions, allergies, medications);

            vm.ResultHistory = await _context.TestResultHistoryEntries
                .AsNoTracking()
                .Where(h =>
                    h.TestRequestDetailId == detail.TestRequestDetailId)
                .OrderBy(h => h.OccurredAt)
                .ThenBy(h => h.TestResultHistoryEntryId)
                .Select(h => new TestResultHistoryItemViewModel
                {
                    TestResultHistoryEntryId = h.TestResultHistoryEntryId,
                    Action = h.Action,
                    OccurredAt = h.OccurredAt,

                    ActorName = h.ActorName,
                    ActorRole = h.ActorRole,

                    PreviousResultValue = h.PreviousResultValue,
                    NewResultValue = h.NewResultValue,

                    PreviousResultNotes = h.PreviousResultNotes,
                    NewResultNotes = h.NewResultNotes,

                    PreviousResultFlag = h.PreviousResultFlag,
                    NewResultFlag = h.NewResultFlag,

                    PreviousVerificationStatus = h.PreviousVerificationStatus,
                    NewVerificationStatus = h.NewVerificationStatus,

                    ActionNotes = h.ActionNotes,
                    DoctorNotes = h.DoctorNotes
                })
                .ToListAsync();

            return vm;
        }

        public async Task<IActionResult> ReviseResult(int id)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            var detail = await LoadDetailForVerification(id);

            if (detail == null)
                return NotFound();

            if (detail.TechnicianId != technician.TechnicianId ||
                detail.VerificationStatus != VerificationStatus.ToBeReviewed ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "This test is not awaiting your revision.";

                return RedirectToAction(nameof(ToBeReviewed));
            }

            var vm = await BuildVerifyVmWithHistoryAsync(
                detail,
                isRevision: true);

            return View("VerifyResult", vm);
        }

        [HttpPost]
        [Authorize(Roles = "Technician")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReviseResult(
            int detailId,
            string? inputResultValue,
            string? inputResultNotes,
            string? revisionReason)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction(nameof(Dashboard));
            }

            if (detailId <= 0)
                return BadRequest("A valid test ID is required.");

            var detail = await LoadDetailForVerification(detailId);

            if (detail == null)
                return NotFound();

            if (detail.TechnicianId != technician.TechnicianId ||
                detail.VerificationStatus != VerificationStatus.ToBeReviewed ||
                detail.TestRequest.Status == TestRequestStatus.Cancelled ||
                detail.TestRequest.Status == TestRequestStatus.ReleasedbyDoctor)
            {
                TempData["ErrorMessage"] =
                    "This test is not available for your revision.";

                return RedirectToAction(nameof(ToBeReviewed));
            }

            var value = inputResultValue?.Trim();

            var isQualitative =
                !string.IsNullOrWhiteSpace(detail.TestType.NormalQualitativeValue);

            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add("Result value is required.");
            }
            else if (!isQualitative &&
                !decimal.TryParse(
                    value,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out _))
            {
                errors.Add(
                    "Enter a valid number, such as 4.5. " +
                    "Use a decimal point and do not include commas or units.");
            }

            if (inputResultNotes?.Length > 1000)
            {
                errors.Add("Result notes must not exceed 1,000 characters.");
            }

            if (string.IsNullOrWhiteSpace(revisionReason))
            {
                errors.Add("Explain what you changed and why before resubmitting.");
            }
            else if (revisionReason.Length > 1000)
            {
                errors.Add("The revision reason must not exceed 1,000 characters.");
            }

            if (errors.Count > 0)
            {
                TempData["ErrorMessage"] = string.Join(" ", errors);

                var vm = await BuildVerifyVmWithHistoryAsync(
                    detail,
                    isRevision: true);

                vm.InputResultValue = inputResultValue;
                vm.InputResultNotes = inputResultNotes;

                ViewData["RevisionReason"] = revisionReason;

                return View("VerifyResult", vm);
            }

            var previousResultValue = detail.ResultValue;
            var previousResultNotes = detail.ResultNotes;
            var previousResultFlag = detail.ResultFlag;
            var previousVerificationStatus = detail.VerificationStatus;

            var flag = ComputeResultFlag(value!, detail.TestType);

            detail.ResultValue = value;
            detail.ResultNotes = inputResultNotes?.Trim();
            detail.ResultFlag = flag;
            detail.IsAbnormal = flag != ResultFlag.Normal;

            detail.ReferenceRange = isQualitative
                ? detail.TestType.NormalQualitativeValue!.Trim()
                : $"{detail.TestType.NormalRangeMin} – " +
                  $"{detail.TestType.NormalRangeMax} " +
                  $"{detail.TestType.UnitsOfMeasurement}";

            detail.TestCompletionDate = DateTime.Now;
            detail.TestRequestDetailStatus = TestRequestDetailStatus.Completed;

            detail.VerificationStatus = VerificationStatus.Pending;
            detail.VerifiedByTechnicianId = null;
            detail.VerificationDateTime = null;

            detail.ReviewNotes = null;

            var allOtherTestsCaptured = await _context.TestRequestDetails
                .Where(d => d.TestRequestId == detail.TestRequestId &&
                            d.TestRequestDetailId != detail.TestRequestDetailId)
                .AllAsync(d =>
                    d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                    d.ResultValue != null && d.ResultValue != "" &&
                    d.VerificationStatus != VerificationStatus.ToBeReviewed);
            detail.TestRequest.Status = allOtherTestsCaptured
                ? TestRequestStatus.Completed
                : TestRequestStatus.InProgress;

            AddTestResultHistory(
                detail: detail,
                technician: technician,
                action: "Revised",
                previousResultValue: previousResultValue,
                previousResultNotes: previousResultNotes,
                previousResultFlag: previousResultFlag,
                previousVerificationStatus: previousVerificationStatus,
                actionNotes: revisionReason!.Trim());

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] =
                $"Revised result for '{detail.TestType.TestName}' " +
                "resubmitted for independent verification.";

            return RedirectToAction(nameof(ToBeReviewed));
        }

        private async Task<List<TestRequestDetail>> LoadDashboardWorkloadAsync(
            int technicianId,
            List<int> allowedTestTypeIds)
        {
            var tests = await _context.TestRequestDetails
                .AsTracking()
                .AsSplitQuery()
                .Include(d => d.TestType)
                    .ThenInclude(t => t.TestCategory)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.Samples)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.TestRequestDetails)
                        .ThenInclude(d => d.TestType)
                .Where(d =>
                    d.TestRequest.Status != TestRequestStatus.Cancelled &&
                    d.TestRequest.Status != TestRequestStatus.ReleasedbyDoctor)
                .Where(d =>
                    (d.TechnicianId == technicianId &&
                     d.TestRequestDetailStatus == TestRequestDetailStatus.InProgress)
                    || (d.TestRequestDetailStatus == TestRequestDetailStatus.Submitted &&
                        d.TechnicianId == null &&
                        d.TestType.IsActive &&
                        allowedTestTypeIds.Contains(d.TestTypeId))
                    || (d.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                        d.VerificationStatus == VerificationStatus.Pending &&
                        d.TechnicianId != null &&
                        (d.TechnicianId == technicianId ||
                         allowedTestTypeIds.Contains(d.TestTypeId)))
                    || (d.TechnicianId == technicianId &&
                        d.VerificationStatus == VerificationStatus.ToBeReviewed))
                .ToListAsync();

            var rejectedActions = await LoadRejectedSampleActionsAsync(
                tests.Select(d => d.TestRequestId));

            return tests
                .Where(d =>
                {
                    if (d.TestRequestDetailStatus != TestRequestDetailStatus.Submitted)
                        return true;

                    if (!CanManageRequestSamples(d.TestRequest.Status))
                        return false;

                    var sample = FindSampleForTest(d, d.TestRequest);

                    return sample == null ||
                        !rejectedActions.Contains(
                            SampleRejectionAction(sample.SampleId));
                })
                .OrderByDescending(d => d.TestRequest.Urgency)
                .ThenBy(d => d.TestRequest.RequestDate)
                .ThenBy(d => d.TestRequestDetailId)
                .ToList();
        }

        [HttpGet]
        [Authorize(Roles = "Technician")]
        public async Task<IActionResult> PriorityTests(
            TestRequestUrgency urgency = TestRequestUrgency.Stat)
        {
            if (urgency != TestRequestUrgency.Stat &&
                urgency != TestRequestUrgency.Urgent)
            {
                return BadRequest("Choose STAT or Urgent.");
            }

            var technician = await GetCurrentTechnicianAsync();

            if (technician == null || !technician.IsActive)
                return Forbid();

            var allowedTestTypeIds = await _context.TechnicianTestTypes
                .AsNoTracking()
                .Where(tt => tt.TechnicianId == technician.TechnicianId)
                .Select(tt => tt.TestTypeId)
                .ToListAsync();

            var all = await LoadDashboardWorkloadAsync(
                technician.TechnicianId,
                allowedTestTypeIds);

            var tests = all
                .Where(d => d.TestRequest.Urgency == urgency)
                .ToList();

            ViewData["PriorityLabel"] =
                urgency == TestRequestUrgency.Stat ? "STAT" : "Urgent";

            ViewData["CurrentTechnicianId"] = technician.TechnicianId;

            return View(tests);
        }

        // ============================================
        // HELPER METHODS
        // ============================================

        static (string Text, string Color) DescribeResultFlag(
    ResultFlag? flag,
    bool? isAbnormal)
        {
            // Colour hex values match the constants used inside
            // GenerateTechnicianReportPdf (Success / Danger / TextDark / TextMuted).
            if (flag.HasValue)
            {
                return flag.Value switch
                {
                    ResultFlag.Normal => ("Normal", "#047857"),   // Success
                    ResultFlag.Low => ("Low", "#B91C1C"),          // Danger
                    ResultFlag.High => ("High", "#B91C1C"),        // Danger
                    ResultFlag.Abnormal => ("Abnormal", "#B91C1C"),// Danger
                    _ => (flag.Value.ToString(), "#1F2937")        // TextDark
                };
            }

            if (isAbnormal.HasValue)
                return isAbnormal.Value
                    ? ("Abnormal", "#B91C1C")                      // Danger
                    : ("Normal", "#047857");                        // Success

            return ("Not recorded", "#6B7280");                    // TextMuted
        }


        private async Task<(List<TechnicianConditionItemViewModel> Conditions,
                    List<TechnicianAllergyItemViewModel> Allergies,
                    List<TechnicianMedicationItemViewModel> Medications)>
    LoadCombinedClinicalHistoryAsync(int patientId)
        {
            // 1. Load Patient-Added Data
            var pConditions = await _context.PatientConditions
                .IgnoreQueryFilters().AsNoTracking().Include(pc => pc.Condition)
                .Where(pc => pc.PatientId == patientId).ToListAsync();

            var pAllergies = await _context.PatientAllergies
                .IgnoreQueryFilters().AsNoTracking().Include(pa => pa.Allergy)
                .Where(pa => pa.PatientId == patientId).ToListAsync();

            var pMedications = await _context.PatientMedications
                .IgnoreQueryFilters().AsNoTracking().Include(pm => pm.Medication)
                .Where(pm => pm.PatientId == patientId).ToListAsync();

            // 2. Load Doctor-Added Data from DoctorClinicalEntries
            var doctorHistory = await _context.DoctorClinicalEntries
                .IgnoreQueryFilters().AsNoTracking()
                .Where(pch => pch.PatientId == patientId)
                .ToListAsync();

            // Fetch required catalogue names (Casting to int in case CatalogueItemId is long)
            var conditionIds = doctorHistory.Where(h => h.RecordType == "Condition").Select(h => (int)h.CatalogueItemId).Distinct().ToList();
            var allergyIds = doctorHistory.Where(h => h.RecordType == "Allergy").Select(h => (int)h.CatalogueItemId).Distinct().ToList();
            var medicationIds = doctorHistory.Where(h => h.RecordType == "Medication").Select(h => (int)h.CatalogueItemId).Distinct().ToList();

            var conditionsCatalogue = await _context.Conditions.Where(c => conditionIds.Contains(c.ConditionId)).ToDictionaryAsync(c => c.ConditionId, c => c.ConditionName);
            var allergiesCatalogue = await _context.Allergies.Where(a => allergyIds.Contains(a.AllergyId)).ToDictionaryAsync(a => a.AllergyId, a => a.AllergyName);
            var medicationsCatalogue = await _context.Medications.Where(m => medicationIds.Contains(m.MedicationId)).ToDictionaryAsync(m => m.MedicationId, m => m.MedicationName);

            // 3. Map Doctor Data (Casting Primary Keys to int)
            var dConditions = doctorHistory
                .Where(h => h.RecordType == "Condition")
                .Select(h => new TechnicianConditionItemViewModel
                {
                    PatientConditionId = (int)h.DoctorClinicalEntryId,
                    ConditionName = conditionsCatalogue.GetValueOrDefault((int)h.CatalogueItemId, "Unknown Condition"),
                    DiagnosisDate = h.EffectiveDate,
                    DiagnosedBy = "Doctor",
                    IsActive = h.IsActive,
                    DiscontinuedDate = null,
                    DiscontinuedReason = null
                }).ToList();

            var dAllergies = doctorHistory
                .Where(h => h.RecordType == "Allergy")
                .Select(h => new TechnicianAllergyItemViewModel
                {
                    PatientAllergyId = (int)h.DoctorClinicalEntryId,
                    AllergyName = allergiesCatalogue.GetValueOrDefault((int)h.CatalogueItemId, "Unknown Allergy"),
                    Severity = (AllergySeverity)(h.Severity ?? 0),
                    ReactionDescription = h.ReactionDescription,
                    FirstReactionDate = h.FirstReactionDate,
                    DiagnosedBy = "Doctor",
                    IsActive = h.IsActive,
                    DeactivatedDate = null,
                    DeactivatedReason = null
                }).ToList();

            var dMedications = doctorHistory
                .Where(h => h.RecordType == "Medication")
                .Select(h => new TechnicianMedicationItemViewModel
                {
                    PatientMedicationId = (int)h.DoctorClinicalEntryId,
                    MedicationName = medicationsCatalogue.GetValueOrDefault((int)h.CatalogueItemId, "Unknown Medication"),
                    Dosage = h.Dosage ?? string.Empty,
                    Frequency = h.Frequency ?? string.Empty,
                    Timing = h.Timing,
                    StartDate = h.StartDate ?? h.EffectiveDate,
                    EndDate = null,
                    Notes = h.Notes,
                    PrescribedBy = "Doctor",
                    IsActive = h.IsActive,
                    DiscontinuedDate = null,
                    DiscontinuedReason = null
                }).ToList();

            // 4. Combine, Sort, and Return
            var allConditions = pConditions.Select(pc => new TechnicianConditionItemViewModel
            {
                PatientConditionId = pc.PatientConditionId,
                ConditionName = pc.Condition?.ConditionName ?? "Not recorded",
                DiagnosisDate = pc.DiagnosisDate,
                DiagnosedBy = pc.DiagnosedBy,
                IsActive = pc.IsActive,
                DiscontinuedDate = pc.DiscontinuedDate,
                DiscontinuedReason = pc.DiscontinuedReason
            }).Concat(dConditions).OrderByDescending(c => c.IsActive).ThenBy(c => c.ConditionName).ToList();

            var allAllergies = pAllergies.Select(pa => new TechnicianAllergyItemViewModel
            {
                PatientAllergyId = pa.PatientAllergyId,
                AllergyName = pa.Allergy?.AllergyName ?? "Not recorded",
                Severity = pa.Severity,
                ReactionDescription = pa.ReactionDescription,
                FirstReactionDate = pa.FirstReactionDate,
                DiagnosedBy = pa.DiagnosedBy,
                IsActive = pa.IsActive,
                DeactivatedDate = pa.DeactivatedDate,
                DeactivatedReason = pa.DeactivatedReason
            }).Concat(dAllergies).OrderByDescending(a => a.IsActive).ThenBy(a => a.AllergyName).ToList();

            var allMedications = pMedications.Select(pm => new TechnicianMedicationItemViewModel
            {
                PatientMedicationId = pm.PatientMedicationId,
                MedicationName = pm.Medication?.MedicationName ?? "Not recorded",
                Dosage = pm.Dosage ?? string.Empty,
                Frequency = pm.Frequency ?? string.Empty,
                Timing = pm.Timing,
                StartDate = pm.StartDate,
                EndDate = pm.EndDate,
                Notes = pm.Notes,
                PrescribedBy = pm.PrescribedBy,
                IsActive = pm.IsActive,
                DiscontinuedDate = pm.DiscontinuedDate,
                DiscontinuedReason = pm.DiscontinuedReason
            }).Concat(dMedications).OrderByDescending(m => m.IsActive).ThenBy(m => m.MedicationName).ToList();

            return (allConditions, allAllergies, allMedications);
        }
        private static bool CanManageRequestSamples(TestRequestStatus status)
        {
            return status == TestRequestStatus.Submitted
                || status == TestRequestStatus.SamplesReceived
                || status == TestRequestStatus.InProgress;
        }

        private static string SampleRejectionAction(int sampleId)
        {
            return $"SampleRejected:{sampleId}";
        }

        private static string? GetTestSelectionBlockReason(
            TestRequestDetail detail,
            TestRequest request,
            ICollection<int> allowedTestTypeIds,
            ICollection<string> rejectedActions)
        {
            if (!CanManageRequestSamples(request.Status))
                return "This request is not open for test selection.";

            if (detail.TestRequestDetailStatus != TestRequestDetailStatus.Submitted ||
                detail.TechnicianId.HasValue ||
                detail.TestStartDate.HasValue)
            {
                return "This test has already been selected or progressed. Check the worklist.";
            }

            if (detail.TestType == null || !detail.TestType.IsActive)
                return "This test type is inactive. Contact the laboratory manager.";

            if (!allowedTestTypeIds.Contains(detail.TestTypeId))
            {
                return "This test type is not assigned to your technician account. " +
                       "Contact the laboratory manager.";
            }

            var sample = FindSampleForTest(detail, request);

            if (sample == null)
                return "The sample-to-test link needs review by the laboratory manager.";

            if (rejectedActions.Contains(SampleRejectionAction(sample.SampleId)))
                return "The sample required for this test has been rejected.";

            if (!sample.DateReceived.HasValue)
                return "Receive this test's sample before selecting the test.";

            return null;
        }

        private async Task<HashSet<string>> LoadRejectedSampleActionsAsync(
            IEnumerable<int> requestIds)
        {
            var ids = requestIds.Distinct().ToList();

            if (ids.Count == 0)
                return new HashSet<string>();

            var actions = await _context.TestResultHistoryEntries
                .AsNoTracking()
                .Where(h =>
                    h.Action.StartsWith("SampleRejected:") &&
                    _context.TestRequestDetails.Any(d =>
                        d.TestRequestDetailId == h.TestRequestDetailId &&
                        ids.Contains(d.TestRequestId)))
                .Select(h => h.Action)
                .ToListAsync();

            return actions.ToHashSet();
        }

        private static Sample? FindSampleForTest(
            TestRequestDetail detail,
            TestRequest request)
        {
            var linkedSamples = request.Samples
                .Where(s =>
                    s.TestRequestDetailId == detail.TestRequestDetailId)
                .ToList();

            if (linkedSamples.Count > 0)
            {
                if (linkedSamples.Count != 1)
                    return null;

                var sample = linkedSamples[0];

                return sample.TestRequestId == detail.TestRequestId
                    && sample.SampleTypeId == detail.TestType.SampleTypeId
                        ? sample
                        : null;
            }

            var sameTypeTests = request.TestRequestDetails
                .Where(d =>
                    d.TestType != null &&
                    d.TestType.SampleTypeId == detail.TestType.SampleTypeId)
                .ToList();

            if (sameTypeTests.Count != 1 ||
                sameTypeTests[0].TestRequestDetailId != detail.TestRequestDetailId)
            {
                return null;
            }

            var legacySamples = request.Samples
                .Where(s =>
                    !s.TestRequestDetailId.HasValue &&
                    s.SampleTypeId == detail.TestType.SampleTypeId)
                .ToList();

            return legacySamples.Count == 1 ? legacySamples[0] : null;
        }

        private static bool IsNearingTurnaroundLimit(
            DateTime? start,
            DateTime? expectedCompletion,
            DateTime now)
        {
            if (!start.HasValue || !expectedCompletion.HasValue)
                return false;

            var duration = expectedCompletion.Value - start.Value;

            if (duration <= TimeSpan.Zero)
                return false;

            if (now >= expectedCompletion.Value)
                return false;

            var nearingFrom = start.Value.AddTicks(
                (long)(duration.Ticks * 0.75m));

            return now >= nearingFrom;
        }

        private async Task<IActionResult> ProcessSampleActionAsync(
            int sampleId,
            string operation,
            string? sampleBarcode,
            string? rejectionReason,
            bool confirmed)
        {
            if (sampleId <= 0)
                return BadRequest("A valid sample ID is required.");

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            int? requestId = null;

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        System.Data.IsolationLevel.Serializable);

                var technician = await GetCurrentTechnicianAsync();

                if (technician == null || !technician.IsActive)
                    return Forbid();

                var sample = await _context.Samples
                    .Include(s => s.TestRequest)
                        .ThenInclude(tr => tr.Samples)
                    .Include(s => s.TestRequest)
                        .ThenInclude(tr => tr.TestRequestDetails)
                            .ThenInclude(d => d.TestType)
                    .FirstOrDefaultAsync(s => s.SampleId == sampleId);

                if (sample == null)
                    return NotFound();

                var request = sample.TestRequest;

                if (request == null)
                    return BadRequest("The sample has no valid test request.");

                requestId = request.TestRequestId;

                IActionResult Fail(string message)
                {
                    TempData["ErrorMessage"] = message;

                    return RedirectToAction(
                        nameof(Receive),
                        new { id = request.TestRequestId });
                }

                if (!ModelState.IsValid)
                    return Fail("Invalid form values. Check your entries.");

                if (!CanManageRequestSamples(request.Status))
                {
                    return Fail(
                        "Samples cannot be changed at this request status.");
                }

                var detail = request.TestRequestDetails
                    .FirstOrDefault(d =>
                        FindSampleForTest(d, request)?.SampleId == sample.SampleId);

                if (detail == null)
                {
                    return Fail(
                        "This sample cannot be matched reliably to one test. " +
                        "Ask the laboratory manager to check its test link.");
                }

                var detailIds = request.TestRequestDetails
                    .Select(d => d.TestRequestDetailId)
                    .ToList();

                var rejectionAction = SampleRejectionAction(sample.SampleId);

                bool alreadyRejected =
                    await _context.TestResultHistoryEntries.AnyAsync(h =>
                        detailIds.Contains(h.TestRequestDetailId) &&
                        h.Action == rejectionAction);

                if (alreadyRejected)
                    return Fail("This sample has already been rejected.");

                if (sample.DateReceived.HasValue)
                {
                    return Fail(
                        "This sample has already been received and cannot " +
                        "be changed through this form.");
                }

                if (detail.TestRequestDetailStatus !=
                        TestRequestDetailStatus.Submitted ||
                    detail.TechnicianId.HasValue ||
                    detail.TestStartDate.HasValue)
                {
                    return Fail(
                        "The linked test has already been selected or progressed.");
                }

                string actorName =
                    $"{technician.FirstName} {technician.LastName}".Trim();

                if (string.IsNullOrWhiteSpace(actorName))
                    actorName = "Technician";

                if (actorName.Length > 200)
                    actorName = actorName.Substring(0, 200);

                var now = DateTime.Now;

                void RecordHistory(string action, string notes)
                {
                    _context.TestResultHistoryEntries.Add(
                        new TestResultHistoryEntry
                        {
                            TestRequestDetailId = detail.TestRequestDetailId,
                            Action = action,
                            OccurredAt = now,
                            ActorUserId = userId,
                            ActorName = actorName,
                            ActorRole = "Technician",
                            ActionNotes = notes
                        });
                }

                string successMessage;

                if (operation == "Reject")
                {
                    var reason = rejectionReason?.Trim();

                    if (string.IsNullOrWhiteSpace(reason))
                        return Fail("Enter a reason for rejecting this sample.");

                    if (reason.Length > 1000)
                    {
                        return Fail(
                            "The rejection reason cannot exceed 1,000 characters.");
                    }

                    if (!confirmed)
                    {
                        return Fail(
                            "Confirm the rejection before submitting it.");
                    }

                    RecordHistory(rejectionAction, reason);

                    successMessage =
                        $"Sample '{sample.SampleBarcode}' was rejected. " +
                        "The rejection reason has been saved.";
                }
                else if (operation == "Receive" || operation == "Barcode")
                {
                    var correctedBarcode = operation == "Receive"
                        && sampleBarcode == null
                            ? sample.SampleBarcode?.Trim()
                            : sampleBarcode?.Trim();

                    if (string.IsNullOrWhiteSpace(correctedBarcode))
                        return Fail("Enter the sample barcode.");

                    if (correctedBarcode.Length > 13)
                    {
                        return Fail(
                            "The sample barcode cannot exceed 13 characters.");
                    }

                    if (correctedBarcode.Any(char.IsControl))
                        return Fail("The barcode contains invalid characters.");

                    if (operation == "Receive" && !confirmed)
                    {
                        return Fail(
                            "Confirm that the barcode matches the physical " +
                            "sample before receiving it.");
                    }

                    bool barcodeChanged = !string.Equals(
                        sample.SampleBarcode,
                        correctedBarcode,
                        StringComparison.Ordinal);

                    if (barcodeChanged)
                    {
                        bool duplicateBarcode = await _context.Samples.AnyAsync(s =>
                            s.SampleId != sample.SampleId &&
                            s.SampleBarcode == correctedBarcode);

                        if (duplicateBarcode)
                        {
                            return Fail(
                                "That barcode is already assigned to another sample.");
                        }

                        var originalBarcode = sample.SampleBarcode;

                        sample.SampleBarcode = correctedBarcode;

                        RecordHistory(
                            $"SampleBarcodeChanged:{sample.SampleId}",
                            $"Barcode changed from '{originalBarcode}' " +
                            $"to '{correctedBarcode}'.");
                    }

                    if (operation == "Receive")
                    {
                        sample.DateReceived = now;
                        sample.TechnicianId = technician.TechnicianId;

                        if (request.Status == TestRequestStatus.Submitted &&
                            request.Samples.Any() &&
                            request.Samples.All(s => s.DateReceived.HasValue))
                        {
                            request.Status = TestRequestStatus.SamplesReceived;
                        }

                        RecordHistory(
                            $"SampleReceived:{sample.SampleId}",
                            $"Sample '{sample.SampleBarcode}' received.");

                        successMessage =
                            $"Sample '{sample.SampleBarcode}' was received successfully.";
                    }
                    else
                    {
                        successMessage = barcodeChanged
                            ? "The sample barcode was updated successfully."
                            : "The barcode is unchanged.";
                    }
                }
                else
                {
                    return BadRequest("Invalid sample action.");
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] = successMessage;

                return RedirectToAction(
                    nameof(Receive),
                    new { id = request.TestRequestId });
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                TempData["ErrorMessage"] =
                    "The sample change could not be saved. " +
                    "Refresh the page and try again.";

                if (requestId.HasValue)
                {
                    return RedirectToAction(
                        nameof(Receive),
                        new { id = requestId.Value });
                }

                return RedirectToAction(nameof(PendingSamples));
            }
        }

        // ============================================
        // TECHNICIAN REPORTS
        // ============================================

        [HttpGet]
        [ResponseCache(
            NoStore = true,
            Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Reports(
            [Bind("FromDate,ToDate")] TechnicianReportsViewModel model)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction("Index", "Home");
            }

            if (Request.Query.Count == 0)
            {
                var today = DateTime.Today;

                model.FromDate =
                    new DateTime(today.Year, today.Month, 1);

                model.ToDate = today;

                ModelState.Clear();
            }

            if (!ModelState.IsValid ||
                !model.FromDate.HasValue ||
                !model.ToDate.HasValue)
            {
                return View(model);
            }

            model.Report = await BuildTechnicianReportAsync(
                technician,
                model.FromDate.Value.Date,
                model.ToDate.Value.Date);

            return View(model);
        }

        private async Task<TechnicianReportData> BuildTechnicianReportAsync(
            Technician technician,
            DateTime fromDate,
            DateTime toDate)
        {
            fromDate = fromDate.Date;
            toDate = toDate.Date;

            var query = _context.TestRequestDetails
                .AsNoTracking()
                .Where(d =>
                    d.TechnicianId == technician.TechnicianId
                    && d.TestRequestDetailStatus ==
                        TestRequestDetailStatus.Completed
                    && d.VerificationStatus == VerificationStatus.Verified
                    && d.VerifiedByTechnicianId.HasValue
                    && d.VerifiedByTechnicianId != d.TechnicianId
                    && d.TestRequest.Status != TestRequestStatus.Cancelled
                    && d.VerificationDateTime.HasValue
                    && d.VerificationDateTime.Value >= fromDate);

            if (toDate < DateTime.MaxValue.Date)
            {
                var endExclusive = toDate.AddDays(1);

                query = query.Where(d =>
                    d.VerificationDateTime.Value < endExclusive);
            }

            var tests = await query
                .OrderBy(d => d.TestType.TestCategory.CategoryName)
                .ThenBy(d => d.VerificationDateTime)
                .ThenBy(d => d.TestRequestDetailId)
                .Select(d => new TechnicianReportTest
                {
                    TestRequestDetailId = d.TestRequestDetailId,
                    TestRequestId = d.TestRequestId,
                    TestCategoryId = d.TestType.TestCategoryId,

                    CategoryName = d.TestType.TestCategory.CategoryName,
                    TestName = d.TestType.TestName,
                    CompletedAt = d.VerificationDateTime.Value,
                    IsVerified = true,

                    RequestNumber = d.TestRequest.RequestNumber ?? string.Empty,
                    ResultFlag = d.ResultFlag,
                    IsAbnormal = d.IsAbnormal
                })
                .ToListAsync();

            var categories = tests
                .GroupBy(test => new
                {
                    test.TestCategoryId,
                    test.CategoryName
                })
                .Select(group => new TechnicianReportCategory
                {
                    TestCategoryId = group.Key.TestCategoryId,
                    CategoryName = group.Key.CategoryName,
                    Tests = group.ToList()
                })
                .OrderBy(category => category.CategoryName)
                .ToList();

            return new TechnicianReportData
            {
                TechnicianName =
                    $"{technician.FirstName} {technician.LastName}".Trim(),

                EmployeeNumber = technician.EmployeeNumber ?? string.Empty,
                FromDate = fromDate,
                ToDate = toDate,
                GeneratedAt = DateTime.Now,
                Categories = categories
            };
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DownloadReportPdf(
            [Bind("FromDate,ToDate")] TechnicianReportsViewModel model)
        {
            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction("Index", "Home");
            }

            if (!ModelState.IsValid ||
                !model.FromDate.HasValue ||
                !model.ToDate.HasValue)
            {
                return View("Reports", model);
            }

            var report = await BuildTechnicianReportAsync(
                technician,
                model.FromDate.Value.Date,
                model.ToDate.Value.Date);

            model.Report = report;

            try
            {
                var pdfBytes = GenerateTechnicianReportPdf(report);

                var fileName =
                    $"TechnicianCompletedTests_{report.FromDate:yyyyMMdd}" +
                    $"_{report.ToDate:yyyyMMdd}.pdf";

                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to generate completed tests report for technician {TechnicianId}.",
                    technician.TechnicianId);

                ModelState.AddModelError(
                    string.Empty,
                    "The PDF could not be generated. Please try again.");

                return View("Reports", model);
            }
        }

        private static byte[] GenerateTechnicianReportPdf(
            TechnicianReportData report)
        {
            var culture = CultureInfo.GetCultureInfo("en-ZA");

            const string Crimson = "#A01E2D";
            const string CrimsonDark = "#801725";
            const string TextDark = "#1F2937";
            const string TextMuted = "#6B7280";
            const string BorderLight = "#E5E7EB";
            const string Zebra = "#F8F9FA";
            const string TileBg = "#F5F1F2";
            const string Success = "#047857";
            const string Danger = "#B91C1C";   // NEW
            const string White = "#FFFFFF";

            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            return QuestPDF.Fluent.Document.Create(document =>
            {
                document.Page(page =>
                {
                    page.Size(QuestPDF.Helpers.PageSizes.A4);
                    page.Margin(32);

                    page.DefaultTextStyle(style =>
                        style.FontSize(9)
                            .FontColor(TextDark)
                            .FontFamily("Lato"));

                    page.Header()
                        .PaddingBottom(14)
                        .Column(header =>
                        {
                            header.Spacing(5);

                            header.Item()
                                .Text("HemaLab")
                                .FontSize(22)
                                .Bold()
                                .FontColor(Crimson);

                            header.Item()
                                .Text("TECHNICIAN REPORT")
                                .FontSize(9)
                                .Bold()
                                .FontColor(TextMuted)
                                .LetterSpacing(1);

                            header.Item()
                                .PaddingTop(2)
                                .Text("Completed Tests Report")
                                .FontSize(16)
                                .Bold()
                                .FontColor(TextDark);

                            header.Item()
                                .PaddingTop(4)
                                .Row(row =>
                                {
                                    row.RelativeItem().Column(details =>
                                    {
                                        details.Spacing(3);

                                        details.Item().Text(text =>
                                        {
                                            text.Span("Technician: ").SemiBold();
                                            text.Span(
                                                string.IsNullOrWhiteSpace(
                                                    report.TechnicianName)
                                                    ? "Not specified"
                                                    : report.TechnicianName);
                                        });

                                        details.Item().Text(text =>
                                        {
                                            text.Span("Employee number: ").SemiBold();
                                            text.Span(
                                                string.IsNullOrWhiteSpace(
                                                    report.EmployeeNumber)
                                                    ? "Not recorded"
                                                    : report.EmployeeNumber);
                                        });
                                    });

                                    row.ConstantItem(180)
                                        .AlignRight()
                                        .Column(details =>
                                        {
                                            details.Spacing(3);

                                            details.Item()
                                                .AlignRight()
                                                .Text("VERIFICATION PERIOD")
                                                .FontSize(7)
                                                .Bold()
                                                .FontColor(TextMuted);

                                            details.Item()
                                                .AlignRight()
                                                .Text(
                                                    $"{report.FromDate.ToString("dd MMM yyyy", culture)}" +
                                                    $" - " +
                                                    $"{report.ToDate.ToString("dd MMM yyyy", culture)}")
                                                .FontSize(9)
                                                .SemiBold()
                                                .FontColor(Crimson);
                                        });
                                });

                            header.Item()
                                .PaddingTop(8)
                                .LineHorizontal(2)
                                .LineColor(Crimson);
                        });

                    page.Content()
                        .PaddingVertical(10)
                        .Column(content =>
                        {
                            content.Spacing(12);

                            content.Item().Row(row =>
                            {
                                row.Spacing(10);

                                row.RelativeItem()
                                    .Background(TileBg)
                                    .BorderLeft(3)
                                    .BorderColor(Crimson)
                                    .Padding(11)
                                    .Column(tile =>
                                    {
                                        tile.Spacing(4);

                                        tile.Item()
                                            .Text("COMPLETED TESTS")
                                            .FontSize(8)
                                            .Bold()
                                            .FontColor(TextMuted);

                                        tile.Item()
                                            .Text(report.TotalTests.ToString(culture))
                                            .FontSize(21)
                                            .Bold()
                                            .FontColor(Crimson);

                                        tile.Item()
                                            .Text("Independently verified")
                                            .FontSize(7)
                                            .FontColor(TextMuted);
                                    });

                                row.RelativeItem()
                                    .Background(TileBg)
                                    .BorderLeft(3)
                                    .BorderColor(CrimsonDark)
                                    .Padding(11)
                                    .Column(tile =>
                                    {
                                        tile.Spacing(4);

                                        tile.Item()
                                            .Text("TEST CATEGORIES")
                                            .FontSize(8)
                                            .Bold()
                                            .FontColor(TextMuted);

                                        tile.Item()
                                            .Text(report.TotalCategories.ToString(culture))
                                            .FontSize(21)
                                            .Bold()
                                            .FontColor(CrimsonDark);

                                        tile.Item()
                                            .Text("Categories represented")
                                            .FontSize(7)
                                            .FontColor(TextMuted);
                                    });
                            });

                            content.Item()
                                .Border(1)
                                .BorderColor(BorderLight)
                                .Background(White)
                                .Padding(9)
                                .Column(note =>
                                {
                                    note.Spacing(4);

                                    note.Item()
                                        .Text("REPORT CRITERIA")
                                        .FontSize(8)
                                        .Bold()
                                        .FontColor(Crimson);

                                    note.Item()
                                        .Text(
                                            "This report includes completed tests performed by " +
                                            "the listed technician and verified by another technician. " +
                                            "Tests are grouped by category and filtered using the " +
                                            "verification date. Both selected dates are included.")
                                        .FontSize(8)
                                        .FontColor(TextMuted);

                                    note.Item()
                                        .Text(
                                            "Results awaiting verification, returned results, " +
                                            "and tests belonging to cancelled requests are excluded.")
                                        .FontSize(8)
                                        .FontColor(TextMuted);
                                });

                            if (report.TotalTests == 0)
                            {
                                content.Item()
                                    .PaddingTop(8)
                                    .Border(1)
                                    .BorderColor(BorderLight)
                                    .Background(TileBg)
                                    .Padding(18)
                                    .AlignCenter()
                                    .Column(empty =>
                                    {
                                        empty.Spacing(6);

                                        empty.Item()
                                            .AlignCenter()
                                            .Text("No verified tests found")
                                            .FontSize(12)
                                            .Bold()
                                            .FontColor(TextDark);

                                        empty.Item()
                                            .AlignCenter()
                                            .Text(
                                                "No tests matched the selected verification " +
                                                "date range.")
                                            .FontSize(9)
                                            .FontColor(TextMuted);
                                    });

                                return;
                            }

                            foreach (var category in report.Categories)
                            {
                                content.Item()
                                    .EnsureSpace(85)
                                    .Column(section =>
                                    {
                                        section.Spacing(6);

                                        section.Item()
                                            .PaddingTop(3)
                                            .Row(heading =>
                                            {
                                                heading.RelativeItem()
                                                    .Text(
                                                        string.IsNullOrWhiteSpace(
                                                            category.CategoryName)
                                                            ? "Uncategorised"
                                                            : category.CategoryName)
                                                    .FontSize(11)
                                                    .Bold()
                                                    .FontColor(Crimson);

                                                heading.ConstantItem(100)
                                                    .AlignRight()
                                                    .AlignMiddle()
                                                    .Text(
                                                        $"{category.TotalTests} " +
                                                        (category.TotalTests == 1
                                                            ? "test"
                                                            : "tests"))
                                                    .FontSize(8)
                                                    .FontColor(TextMuted);
                                            });

                                        section.Item().Table(table =>
                                        {
                                            table.ColumnsDefinition(columns =>
                                            {
                                                columns.ConstantColumn(85);    // was 72 — RequestNumber is wider than an ID
                                                columns.RelativeColumn();
                                                columns.ConstantColumn(112);
                                                columns.ConstantColumn(72);    // was 82 — "Normal"/"High"/"Low" is short
                                            });

                                            table.Header(header =>
                                            {
                                                header.Cell().Element(HeaderCell).Text("Request number");
                                                header.Cell().Element(HeaderCell).Text("Test name");
                                                header.Cell().Element(HeaderCell).Text("Verified on");
                                                header.Cell().Element(HeaderCell).Text("Flag");
                                            });

                                            var rowIndex = 0;

                                            foreach (var test in category.Tests)
                                            {
                                                var background = rowIndex % 2 == 0 ? White : Zebra;
                                                var (flagText, flagColor) = DescribeResultFlag(test.ResultFlag, test.IsAbnormal);

                                                table.Cell().Background(background).Element(BodyCell)
                                                    .Text(string.IsNullOrWhiteSpace(test.RequestNumber) ? "Not recorded" : test.RequestNumber)
                                                    .FontColor(TextDark).SemiBold();

                                                table.Cell().Background(background).Element(BodyCell)
                                                    .Text(string.IsNullOrWhiteSpace(test.TestName) ? "Unnamed test" : test.TestName)
                                                    .FontColor(TextDark);

                                                table.Cell().Background(background).Element(BodyCell)
                                                    .Text(test.CompletedAt.ToString("dd MMM yyyy HH:mm", culture))
                                                    .FontColor(TextDark);

                                                table.Cell().Background(background).Element(BodyCell)
                                                    .Text(flagText)
                                                    .FontColor(flagColor).SemiBold();

                                                rowIndex++;
                                            }
                                        });
                                    });
                            }
                        });

                    page.Footer()
                        .PaddingTop(8)
                        .BorderTop(1)
                        .BorderColor(BorderLight)
                        .Row(footer =>
                        {
                            footer.RelativeItem().Column(details =>
                            {
                                details.Spacing(2);

                                details.Item()
                                    .Text("NMHL | HemaLab")
                                    .FontSize(8)
                                    .SemiBold()
                                    .FontColor(Crimson);

                                details.Item()
                                    .Text(
                                        $"Generated: {report.GeneratedAt.ToString("dd MMM yyyy HH:mm", culture)}")
                                    .FontSize(7)
                                    .FontColor(TextMuted);
                            });

                            footer.ConstantItem(100)
                                .AlignRight()
                                .AlignMiddle()
                                .DefaultTextStyle(style =>
                                    style.FontSize(8).FontColor(TextMuted))
                                .Text(text =>
                                {
                                    text.Span("Page ");
                                    text.CurrentPageNumber();
                                    text.Span(" of ");
                                    text.TotalPages();
                                });
                        });
                });
            }).GeneratePdf();

            static QuestPDF.Infrastructure.IContainer HeaderCell(
                QuestPDF.Infrastructure.IContainer container)
            {
                return container
                    .Background("#A01E2D")
                    .PaddingVertical(8)
                    .PaddingHorizontal(7)
                    .DefaultTextStyle(style => style
                        .FontColor(QuestPDF.Helpers.Colors.White)
                        .SemiBold()
                        .FontSize(8));
            }

            static QuestPDF.Infrastructure.IContainer BodyCell(
                QuestPDF.Infrastructure.IContainer container)
            {
                return container
                    .BorderBottom(0.5f)
                    .BorderColor("#E5E7EB")
                    .PaddingVertical(7)
                    .PaddingHorizontal(7)
                    .DefaultTextStyle(style => style
                        .FontSize(8.5f)
                        .FontColor("#1F2937"));
            }
        }

        // ============================================
        // TECHNICIAN PROFILE
        // ============================================

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
            {
                return Challenge();
            }

            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction("Index", "Home");
            }

            var contactNumber =
                !string.IsNullOrWhiteSpace(technician.ContactNumber)
                    ? technician.ContactNumber
                    : user.PhoneNumber ?? string.Empty;

            var model = new TechnicianProfileViewModel
            {
                FullName =
                    $"{technician.FirstName} {technician.LastName}".Trim(),

                EmployeeNumber = technician.EmployeeNumber ?? string.Empty,

                Email = user.Email ?? technician.Email ?? string.Empty,

                EmailConfirmed =
                    !string.IsNullOrWhiteSpace(user.Email) &&
                    user.EmailConfirmed,

                ContactNumber = contactNumber,

                PhoneNumberConfirmed =
                    !string.IsNullOrWhiteSpace(contactNumber) &&
                    user.PhoneNumberConfirmed &&
                    string.Equals(
                        contactNumber,
                        user.PhoneNumber,
                        StringComparison.Ordinal),

                Roles = await _userManager.GetRolesAsync(user),

                TwoFactorEnabled = user.TwoFactorEnabled,

                AccessFailedCount = user.AccessFailedCount,

                LastLogin = null
            };

            ModelState.Clear();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(
            TechnicianProfileViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
            {
                return Challenge();
            }

            var technician = await GetCurrentTechnicianAsync();

            if (technician == null)
            {
                TempData["ErrorMessage"] =
                    "No active technician profile linked to your account.";

                return RedirectToAction("Index", "Home");
            }

            if (!ModelState.IsValid)
            {
                return await ReloadProfileViewAsync(model, user, technician);
            }

            var trimmedName = model.FullName.Trim();
            var trimmedEmail = model.Email.Trim();
            var trimmedPhone = model.ContactNumber.Trim();

            var emailChanged = !string.Equals(
                user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase);

            var phoneChanged = !string.Equals(
                user.PhoneNumber, trimmedPhone, StringComparison.Ordinal);

            var spaceIndex = trimmedName.IndexOf(' ');

            technician.FirstName = spaceIndex > 0
                ? trimmedName.Substring(0, spaceIndex)
                : trimmedName;

            technician.LastName = spaceIndex > 0
                ? trimmedName.Substring(spaceIndex + 1).Trim()
                : string.Empty;

            technician.ContactNumber = trimmedPhone;

            if (emailChanged)
            {
                technician.Email = trimmedEmail;
            }

            _context.Technicians.Update(technician);

            if (emailChanged)
            {
                var setEmail = await _userManager.SetEmailAsync(user, trimmedEmail);

                if (!setEmail.Succeeded)
                {
                    foreach (var err in setEmail.Errors)
                    {
                        ModelState.AddModelError(nameof(model.Email), err.Description);
                    }

                    return await ReloadProfileViewAsync(model, user, technician);
                }

                var setUserName = await _userManager.SetUserNameAsync(user, trimmedEmail);

                if (!setUserName.Succeeded)
                {
                    foreach (var err in setUserName.Errors)
                    {
                        ModelState.AddModelError(nameof(model.Email), err.Description);
                    }

                    return await ReloadProfileViewAsync(model, user, technician);
                }

                user.EmailConfirmed = false;
                await _userManager.UpdateAsync(user);
            }

            if (phoneChanged)
            {
                var setPhone = await _userManager.SetPhoneNumberAsync(user, trimmedPhone);

                if (!setPhone.Succeeded)
                {
                    foreach (var err in setPhone.Errors)
                    {
                        ModelState.AddModelError(nameof(model.ContactNumber), err.Description);
                    }

                    return await ReloadProfileViewAsync(model, user, technician);
                }

                user.PhoneNumberConfirmed = false;
                await _userManager.UpdateAsync(user);
            }

            await _context.SaveChangesAsync();

            if (emailChanged || phoneChanged)
            {
                var parts = new List<string>();
                if (emailChanged) parts.Add("email");
                if (phoneChanged) parts.Add("phone number");

                TempData["SuccessMessage"] =
                    $"Profile updated. Your new {string.Join(" and ", parts)} " +
                    $"will need to be re-verified before it can be used.";
            }
            else
            {
                TempData["SuccessMessage"] = "Profile updated successfully.";
            }

            return RedirectToAction(nameof(Profile));
        }

        private async Task<IActionResult> ReloadProfileViewAsync(
            TechnicianProfileViewModel model,
            IdentityUser user,
            Technician technician)
        {
            var contactNumber = !string.IsNullOrWhiteSpace(technician.ContactNumber)
                ? technician.ContactNumber
                : user.PhoneNumber ?? string.Empty;

            model.EmployeeNumber = technician.EmployeeNumber ?? string.Empty;

            model.EmailConfirmed =
                !string.IsNullOrWhiteSpace(user.Email) && user.EmailConfirmed;

            model.PhoneNumberConfirmed =
                !string.IsNullOrWhiteSpace(contactNumber) &&
                user.PhoneNumberConfirmed &&
                string.Equals(contactNumber, user.PhoneNumber,
                              StringComparison.Ordinal);

            model.Roles = await _userManager.GetRolesAsync(user);
            model.TwoFactorEnabled = user.TwoFactorEnabled;
            model.AccessFailedCount = user.AccessFailedCount;
            model.LastLogin = null;

            return View("Profile", model);
        }

        private void AddTestResultHistory(
            TestRequestDetail detail,
            Technician technician,
            string action,
            string? previousResultValue,
            string? previousResultNotes,
            ResultFlag? previousResultFlag,
            VerificationStatus? previousVerificationStatus,
            string? actionNotes = null)
        {
            var actorUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(actorUserId))
            {
                throw new InvalidOperationException(
                    "An authenticated account is required to record result history.");
            }

            var historyEntry = new TestResultHistoryEntry
            {
                TestRequestDetailId = detail.TestRequestDetailId,

                Action = action,
                OccurredAt = DateTime.Now,

                ActorUserId = actorUserId,
                ActorName =
                    $"{technician.FirstName} {technician.LastName}".Trim(),
                ActorRole = "Technician",

                PreviousResultValue = previousResultValue,
                PreviousResultNotes = previousResultNotes,
                PreviousResultFlag = previousResultFlag,
                PreviousVerificationStatus = previousVerificationStatus,

                NewResultValue = detail.ResultValue,
                NewResultNotes = detail.ResultNotes,
                NewResultFlag = detail.ResultFlag,
                NewVerificationStatus = detail.VerificationStatus,

                ActionNotes = string.IsNullOrWhiteSpace(actionNotes)
                    ? null
                    : actionNotes.Trim(),

                DoctorNotes = detail.TestRequest?.ClinicalNotes
            };

            _context.TestResultHistoryEntries.Add(historyEntry);
        }

        private static int? CalculatePatientAge(DateOnly? dateOfBirth)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            if (!dateOfBirth.HasValue ||
                dateOfBirth.Value == DateOnly.MinValue ||
                dateOfBirth.Value > today)
            {
                return null;
            }

            var dob = dateOfBirth.Value;
            var age = today.Year - dob.Year;

            if (dob > today.AddYears(-age))
            {
                age--;
            }

            return age;
        }

        private async Task<Technician?> GetCurrentTechnicianAsync()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return null;

            return await _context.Technicians
                .FirstOrDefaultAsync(t =>
                    t.IdentityUserId == userId && t.IsActive);
        }

        private async Task<TestRequestDetail?> LoadDetailForVerification(int id)
        {
            return await _context.TestRequestDetails
                .Include(d => d.TestType)
                    .ThenInclude(t => t.TestCategory)
                .Include(d => d.Technician)
                .Include(d => d.VerifiedByTechnician)
                .Include(d => d.TestReviews)
                    .ThenInclude(r => r.ReviewerTechnician)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.Patient)
                .Include(d => d.TestRequest)
                    .ThenInclude(tr => tr.Doctor)
                .FirstOrDefaultAsync(d => d.TestRequestDetailId == id);
        }

        private static VerifyResultViewModel BuildVerifyVm(
    TestRequestDetail d,
    bool isRevision,
    List<TechnicianConditionItemViewModel> conditions,
    List<TechnicianAllergyItemViewModel> allergies,
    List<TechnicianMedicationItemViewModel> medications)
        {
            var retrievedAt = DateTime.Now;
            var patient = d.TestRequest.Patient;

            return new VerifyResultViewModel
            {
                TestRequestDetailId = d.TestRequestDetailId,
                TestRequestId = d.TestRequestId,
                RequestNumber = d.TestRequest.RequestNumber ?? string.Empty,

                TestName = d.TestType.TestName,
                CategoryName = d.TestType.TestCategory?.CategoryName,
                Units = d.TestType.UnitsOfMeasurement,
                NormalRangeMin = d.TestType.NormalRangeMin,
                NormalRangeMax = d.TestType.NormalRangeMax,
                NormalQualitativeValue = d.TestType.NormalQualitativeValue,

                PatientName = string.Empty,
                PatientAge = CalculatePatientAge(patient?.DOB),
                DoctorName = d.TestRequest.Doctor == null
                    ? string.Empty
                    : $"{d.TestRequest.Doctor.FirstName} " +
                      $"{d.TestRequest.Doctor.LastName}",

                ClinicalNotes = d.TestRequest.ClinicalNotes,

                // Use the combined lists
                ConditionDetails = conditions,
                AllergyDetails = allergies,
                MedicationDetails = medications,
                ClinicalInformationRetrievedAt = retrievedAt,

                PatientConditions = conditions
                    .Where(c => c.IsCurrent)
                    .Select(c => c.ConditionName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                PatientAllergies = allergies
                    .Where(a => a.IsCurrent)
                    .Select(a => a.AllergyName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                PatientMedications = medications
                    .Where(m => m.IsCurrentOn(retrievedAt))
                    .Select(m => m.MedicationName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Distinct()
                    .ToList(),

                ResultValue = d.ResultValue,
                ResultNotes = d.ResultNotes,
                ResultFlag = d.ResultFlag,
                ReferenceRange = d.ReferenceRange,
                TestCompletionDate = d.TestCompletionDate,

                PerformedBy = d.Technician == null
                    ? "—"
                    : $"{d.Technician.FirstName} {d.Technician.LastName}",

                Reviews = d.TestReviews?
                    .OrderByDescending(r => r.ReviewDate)
                    .Select(r => new TestReviewItemViewModel
                    {
                        ReviewerName = r.ReviewerTechnician == null
                            ? "Reviewer unavailable"
                            : $"{r.ReviewerTechnician.FirstName} " +
                              $"{r.ReviewerTechnician.LastName}",

                        ReviewDate = r.ReviewDate,
                        ReviewNotes = r.ReviewNotes
                    })
                    .ToList() ?? new List<TestReviewItemViewModel>(),

                IsRevisionMode = isRevision,
                InputResultValue = d.ResultValue,
                InputResultNotes = d.ResultNotes
            };
        }

        private async Task NotifyDoctorIfAllVerifiedAsync(int testRequestId)
        {
            try
            {
                var statuses = await _context.TestRequestDetails
                    .AsNoTracking()
                    .Where(d => d.TestRequestId == testRequestId)
                    .Select(d => new
                    {
                        d.TestRequestDetailStatus,
                        d.VerificationStatus
                    })
                    .ToListAsync();

                if (statuses.Count == 0 ||
                    statuses.Any(d =>
                        d.TestRequestDetailStatus !=
                            TestRequestDetailStatus.Completed ||
                        d.VerificationStatus != VerificationStatus.Verified))
                {
                    return;
                }

                var report = await _resultsPdfService.GenerateAsync(testRequestId);

                var doctorName =
                    HtmlEncoder.Default.Encode(report.DoctorName);

                var htmlMessage = $"""
            <p>Dear Dr {doctorName},</p>

            <p>All laboratory tests for request
            <strong>#{testRequestId}</strong> have been completed
            and independently verified.</p>

            <p>The verified results are attached as a PDF.</p>

            <p>Please review the results in HemaLab and complete
            the appropriate release process for the patient.</p>

            <p>Regards,<br>HemaLab Laboratory</p>
            """;

                bool submittedToSmtp =
                    await _emailService.SendEmailWithPdfAsync(
                        report.DoctorEmail,
                        $"HemaLab: verified results for request #{testRequestId}",
                        htmlMessage,
                        report.PdfBytes,
                        report.FileName);

                TempData["SuccessMessage"] = submittedToSmtp
                    ? "Result verified. All results are verified and the doctor " +
                      "notification with PDF was accepted by the email server."
                    : "Result verified. All results are verified. " +
                      "The PDF and email preview were saved locally; " +
                      "no email was sent.";
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Verified-results notification failed for request {RequestId}",
                    testRequestId);

                TempData["ErrorMessage"] =
                    "The result was verified and saved, but generating or sending " +
                    "the results PDF failed. Check the application logs. " +
                    "The doctor notification has not been confirmed.";
            }
        }
    }
}