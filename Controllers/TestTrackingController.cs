using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using System.Globalization;

namespace NMHL.Controllers
{
    [Authorize(Roles = "Patient")]
    [TypeFilter(typeof(NMHL.Filters.PatientFirstLoginFilter))]
    public class TestTrackingController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<TestTrackingController> _logger;

        public TestTrackingController(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager,
            ILogger<TestTrackingController> logger)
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
        // DASHBOARD
        // ============================================
        public async Task<IActionResult> Index()
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Get all completed test results for this patient
            var testResults = await _context.TestRequestDetails
                .Where(td => td.TestRequest.PatientId == patient.PatientId &&
                            td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified &&
                            td.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            !string.IsNullOrEmpty(td.ResultValue))
                .Include(td => td.TestType).ThenInclude(t => t.TestCategory)
                .Include(td => td.TestRequest)
                .OrderBy(td => td.TestCompletionDate ?? td.TestRequest.RequestDate).ThenBy(td => td.TestRequestDetailId)
                .ToListAsync();

            // Group by TestType
            var groupedResults = testResults
                .GroupBy(td => td.TestTypeId)
                .Select(g => new
                {
                    TestTypeId = g.Key,
                    TestType = g.First().TestType,
                    Results = g.ToList()
                })
                .ToList();

            var testTypeSummaries = new List<TestTypeSummaryViewModel>();

            foreach (var group in groupedResults)
            {
                var numericResults = group.Results
                    .Where(r => TryNumeric(r.ResultValue, out _))
                    .Select(r => new { Result = r, NumericValue = double.Parse(r.ResultValue, CultureInfo.InvariantCulture) })
                    .ToList();

                var trend = CalculateTrend(numericResults.Select(r => r.NumericValue).ToList());

                testTypeSummaries.Add(new TestTypeSummaryViewModel
                {
                    TestTypeId = group.TestTypeId,
                    TestName = group.TestType?.TestName ?? "Unknown Test",
                    Category = group.TestType?.TestCategory?.CategoryName ?? "Uncategorized",
                    TotalTests = group.Results.Count,
                    AbnormalCount = group.Results.Count(r => r.IsAbnormal == true),
                    NormalCount = group.Results.Count(r => r.IsAbnormal == false),
                    LastTestDate = group.Results.Max(r => r.TestCompletionDate ?? r.TestRequest.RequestDate),
                    ReferenceRange = group.Results.LastOrDefault()?.ReferenceRange ?? "N/A",
                    Trend = trend.TrendText,
                    TrendColor = trend.TrendColor,
                    TrendPercentage = trend.Percentage
                });
            }

            // Get trending tests (most frequently tested)
            var trendingTests = testResults
                .GroupBy(td => td.TestTypeId)
                .Select(g => new
                {
                    TestTypeId = g.Key,
                    TestType = g.First().TestType,
                    Count = g.Count(),
                    Results = g.ToList()
                })
                .OrderByDescending(g => g.Count)
                .Take(5)
                .Select(g =>
                {
                    var numericValues = g.Results
                        .Where(r => TryNumeric(r.ResultValue, out _))
                        .Select(r => double.Parse(r.ResultValue, CultureInfo.InvariantCulture))
                        .ToList();
                    var trend = CalculateTrend(numericValues);
                    var lastResult = g.Results.OrderByDescending(r => r.TestCompletionDate ?? r.TestRequest.RequestDate).ThenByDescending(r => r.TestRequestDetailId).FirstOrDefault();

                    return new TrendingTestViewModel
                    {
                        TestTypeId = g.TestTypeId,
                        TestName = g.TestType?.TestName ?? "Unknown Test",
                        Category = g.TestType?.TestCategory?.CategoryName ?? "Uncategorized",
                        Frequency = g.Count,
                        Trend = trend.TrendText,
                        TrendColor = trend.TrendColor,
                        TrendPercentage = trend.Percentage,
                        TrendIcon = trend.TrendIcon,
                        LastResult = lastResult?.ResultValue ?? "N/A",
                        ReferenceRange = lastResult?.ReferenceRange ?? "N/A",
                        IsAbnormal = lastResult?.IsAbnormal
                    };
                })
                .ToList();

            var model = new TestTrackingDashboardViewModel
            {
                Patient = patient,
                TestTypeSummaries = testTypeSummaries,
                TrendingTests = trendingTests,
                TotalTestsCompleted = testResults.Count,
                AbnormalResults = testResults.Count(r => r.IsAbnormal == true),
                NormalResults = testResults.Count(r => r.IsAbnormal == false),
                MostCommonTestCategory = testResults
                    .GroupBy(td => td.TestType?.TestCategory?.CategoryName ?? "Uncategorized")
                    .OrderByDescending(g => g.Count())
                    .Select(g => g.Key)
                    .FirstOrDefault() ?? "N/A"
            };

            return View(model);
        }

        // ============================================
        // TRACK SPECIFIC TEST
        // ============================================
        public async Task<IActionResult> TrackTest(int testTypeId, DateTime? from = null, DateTime? to = null)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var testType = await _context.TestTypes
                .Include(tt => tt.TestCategory)
                .FirstOrDefaultAsync(tt => tt.TestTypeId == testTypeId);

            if (testType == null)
            {
                return NotFound();
            }

            // Get all results for this test type
            if (!ModelState.IsValid || (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date))
                return BadRequest("Please enter a valid date range, with the start on or before the end.");
            ViewBag.FromDate = from?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = to?.ToString("yyyy-MM-dd");

            var results = await _context.TestRequestDetails
                .Where(td => td.TestTypeId == testTypeId &&
                            td.TestRequest.PatientId == patient.PatientId &&
                            td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified &&
                            td.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            !string.IsNullOrEmpty(td.ResultValue))
                .Where(td => !from.HasValue || (td.TestCompletionDate ?? td.TestRequest.RequestDate).Date >= from.Value.Date)
                .Where(td => !to.HasValue || (td.TestCompletionDate ?? td.TestRequest.RequestDate).Date <= to.Value.Date)
                .Include(td => td.TestRequest)
                .Include(td => td.TestType)
                .OrderBy(td => td.TestCompletionDate ?? td.TestRequest.RequestDate)
                .ThenBy(td => td.TestRequestDetailId)
                .ToListAsync();

            var history = new List<TestResultHistoryViewModel>();
            var numericValues = new List<double>();
            var dates = new List<DateTime>();

            foreach (var result in results)
            {
                var isNumeric = TryNumeric(result.ResultValue, out double numericValue);

                if (isNumeric)
                {
                    numericValues.Add(numericValue);
                    dates.Add(result.TestCompletionDate ?? result.TestRequest.RequestDate);
                }

                history.Add(new TestResultHistoryViewModel
                {
                    TestRequestDetailId = result.TestRequestDetailId,
                    TestDate = result.TestCompletionDate ?? result.TestRequest.RequestDate,
                    ResultValue = result.ResultValue,
                    NumericValue = isNumeric ? numericValue : null,
                    ReferenceRange = result.ReferenceRange,
                    IsAbnormal = result.IsAbnormal,
                    Status = result.IsAbnormal == true ? "Abnormal" : result.IsAbnormal == false ? "Normal" : "Not classified",
                    StatusColor = result.IsAbnormal == true ? "danger" : result.IsAbnormal == false ? "success" : "secondary",
                    TestRequestDate = result.TestRequest.RequestDate.ToString("dd MMM yyyy"),
                    Unit = testType.UnitsOfMeasurement ?? "",
                    IsInRange = result.IsAbnormal == false
                });
            }

            // Calculate trend
            var trendData = CalculateTrend(numericValues);

            var model = new TestTrackingDetailViewModel
            {
                TestTypeId = testTypeId,
                TestName = testType.TestName,
                Category = testType.TestCategory?.CategoryName ?? "Uncategorized",
                ReferenceRange = results.LastOrDefault()?.ReferenceRange ?? "N/A",
                Unit = testType.UnitsOfMeasurement ?? "",
                History = history,
                RecentResults = history.TakeLast(5).ToList(),
                Trend = new TestResultTrendViewModel
                {
                    FirstValue = numericValues.FirstOrDefault(),
                    LastValue = numericValues.LastOrDefault(),
                    Change = numericValues.Count > 1 ? numericValues.Last() - numericValues.First() : 0,
                    ChangePercentage = trendData.Percentage,
                    Direction = trendData.TrendText,
                    DirectionColor = trendData.TrendColor,
                    DirectionIcon = trendData.TrendIcon,
                    Average = numericValues.Any() ? numericValues.Average() : 0,
                    MinValue = numericValues.Any() ? numericValues.Min() : 0,
                    MaxValue = numericValues.Any() ? numericValues.Max() : 0,
                    Values = numericValues,
                    Dates = dates
                },
                TrendSummary = trendData.Summary,
                TrendColor = trendData.TrendColor
            };

            return View(model);
        }

        // ============================================
        // GET CHART DATA (AJAX)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetChartData(int testTypeId, int timeRange = 0, DateTime? from = null, DateTime? to = null)
        {
            var patient = await GetCurrentPatientAsync();
            if (patient == null)
            {
                return Json(new { error = "Not authenticated" });
            }

            if (!ModelState.IsValid || (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date))
                return BadRequest("Please enter a valid date range, with the start on or before the end.");
            if (timeRange < 0 || timeRange > 120) return BadRequest("Invalid month range.");
            if (!from.HasValue && !to.HasValue && timeRange > 0) from = DateTime.Today.AddMonths(-timeRange);

            var results = await _context.TestRequestDetails
                .Where(td => td.TestTypeId == testTypeId &&
                            td.TestRequest.PatientId == patient.PatientId &&
                            td.ReleasedToPatient &&
                            td.VerificationStatus == VerificationStatus.Verified &&
                            td.TestRequestDetailStatus == TestRequestDetailStatus.Completed &&
                            !string.IsNullOrEmpty(td.ResultValue))
                .Where(td => !from.HasValue || (td.TestCompletionDate ?? td.TestRequest.RequestDate).Date >= from.Value.Date)
                .Where(td => !to.HasValue || (td.TestCompletionDate ?? td.TestRequest.RequestDate).Date <= to.Value.Date)
                .Include(td => td.TestRequest)
                .Include(td => td.TestType)
                .OrderBy(td => td.TestCompletionDate ?? td.TestRequest.RequestDate)
                .ThenBy(td => td.TestRequestDetailId)
                .ToListAsync();

            if (!results.Any())
            {
                return Json(new { error = "No results found" });
            }

            var numericResults = results
                .Where(r => TryNumeric(r.ResultValue, out _))
                .Select(r => new
                {
                    Date = r.TestCompletionDate ?? r.TestRequest.RequestDate,
                    Value = double.Parse(r.ResultValue, CultureInfo.InvariantCulture),
                    IsAbnormal = r.IsAbnormal,
                    ReferenceRange = r.ReferenceRange
                })
                .ToList();

            if (numericResults.Count == 0)
                return Json(new { error = "No numeric results are available in this date range. Qualitative results remain in the history table." });
            var bounds = numericResults.Select(r => ParseReferenceBounds(r.ReferenceRange)).ToList();
            double? lowerRef = null, upperRef = null;
            if (bounds.All(b => b.Lower.HasValue && b.Upper.HasValue)
                && bounds.Select(b => (b.Lower, b.Upper)).Distinct().Count() == 1)
            {
                lowerRef = bounds[0].Lower;
                upperRef = bounds[0].Upper;
            }

            var chartData = new
            {
                labels = numericResults.Select(r => r.Date.ToString("dd MMM yyyy")).ToList(),
                datasets = new[]
                {
                    new
                    {
                        label = "Your Results",
                        data = numericResults.Select(r => r.Value).ToList(),
                        borderColor = "#0d6efd",
                        backgroundColor = "rgba(13, 110, 253, 0.1)",
                        fill = true,
                        pointRadius = 5,
                        pointBackgroundColor = numericResults.Select(r => r.IsAbnormal == true ? "#dc3545" : r.IsAbnormal == false ? "#a01e2d" : "#64748b").ToList(),
                        tension = 0.3,
                        pointLabels = numericResults.Select(r => r.IsAbnormal == true ? "⚠️" : "").ToList()
                    }
                },
                referenceRange = new
                {
                    lower = lowerRef,
                    upper = upperRef
                },
                lowerLimits = bounds.Select(b => b.Lower).ToList(),
                upperLimits = bounds.Select(b => b.Upper).ToList(),
                recordedRanges = numericResults.Select(r => r.ReferenceRange ?? "Not recorded").ToList(),
                recordedClassifications = numericResults.Select(r => r.IsAbnormal == true ? "Abnormal"
                    : r.IsAbnormal == false ? "Normal" : "Not classified").ToList(),
                unit = results.First().TestType?.UnitsOfMeasurement ?? ""
            };

            return Json(chartData);
        }

        // ============================================
        // HELPER METHODS
        // ============================================

        private (string TrendText, string TrendColor, string TrendIcon, double? Percentage, string Summary) CalculateTrend(List<double> values)
        {
            if (values.Count < 2)
            {
                return ("Insufficient Data", "secondary", "fa-minus", null, "At least two numeric results are needed to compare values.");
            }

            var firstValue = values.First();
            var lastValue = values.Last();
            var change = lastValue - firstValue;
            if (firstValue == 0)
            {
                var direction = change > 0 ? "Increasing" : change < 0 ? "Decreasing" : "Stable";
                var icon = change > 0 ? "fa-arrow-up" : change < 0 ? "fa-arrow-down" : "fa-minus";
                return (direction, "secondary", icon, null,
                    $"The first numeric result is zero and the latest is {lastValue:G}. Percentage change is not available.");
            }
            var percentage = (change / Math.Abs(firstValue)) * 100;

            var absPercentage = Math.Abs(percentage);

            if (absPercentage < 5)
            {
                return ("Stable", "secondary", "fa-minus", percentage, "Your results have remained stable over time.");
            }
            else if (percentage > 0)
            {
                return ("Increasing", "secondary", "fa-arrow-up", percentage, $"Your results have increased by {percentage:F1}% over time.");
            }
            else
            {
                return ("Decreasing", "secondary", "fa-arrow-down", percentage, $"Your results have decreased by {Math.Abs(percentage):F1}% over time.");
            }
        }

        private static (double? Lower, double? Upper) ParseReferenceBounds(string? range)
        {
            if (string.IsNullOrWhiteSpace(range)) return (null, null);
            // Only an explicit two-sided numeric interval can define both boundary lines.
            var match = System.Text.RegularExpressions.Regex.Match(range,
                @"^\s*([+-]?[0-9]+(?:[.,][0-9]+)?)\s*[-–—]\s*([+-]?[0-9]+(?:[.,][0-9]+)?)(?:\s+[^0-9].*)?$");
            if (match.Success && TryNumeric(match.Groups[1].Value.Replace(',', '.'), out var lower)
                && TryNumeric(match.Groups[2].Value.Replace(',', '.'), out var upper) && lower <= upper)
                return (lower, upper);
            return (null, null);
        }

        private static bool TryNumeric(string? text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }
}
