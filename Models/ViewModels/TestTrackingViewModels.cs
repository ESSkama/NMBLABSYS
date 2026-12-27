using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // TEST TRACKING DASHBOARD
    // ============================================
    public class TestTrackingDashboardViewModel
    {
        public Patient Patient { get; set; }
        public List<TestTypeSummaryViewModel> TestTypeSummaries { get; set; }
        public List<TrendingTestViewModel> TrendingTests { get; set; }
        public int TotalTestsCompleted { get; set; }
        public int AbnormalResults { get; set; }
        public int NormalResults { get; set; }
        public string MostCommonTestCategory { get; set; }
    }

    // ============================================
    // TEST TYPE SUMMARY
    // ============================================
    public class TestTypeSummaryViewModel
    {
        public int TestTypeId { get; set; }
        public string TestName { get; set; }
        public string Category { get; set; }
        public int TotalTests { get; set; }
        public int AbnormalCount { get; set; }
        public int NormalCount { get; set; }
        public DateTime LastTestDate { get; set; }
        public string ReferenceRange { get; set; }
        public string Trend { get; set; }  // "Improving", "Stable", "Worsening"
        public string TrendColor { get; set; }
        public double? TrendPercentage { get; set; }
    }

    // ============================================
    // TEST TRACKING DETAIL
    // ============================================
    public class TestTrackingDetailViewModel
    {
        public int TestTypeId { get; set; }
        public string TestName { get; set; }
        public string Category { get; set; }
        public string ReferenceRange { get; set; }
        public string Unit { get; set; }
        public List<TestResultHistoryViewModel> History { get; set; }
        public List<TestResultHistoryViewModel> RecentResults { get; set; }
        public TestResultTrendViewModel Trend { get; set; }
        public string TrendSummary { get; set; }
        public string TrendColor { get; set; }
    }

    // ============================================
    // TEST RESULT HISTORY
    // ============================================
    public class TestResultHistoryViewModel
    {
        public int TestRequestDetailId { get; set; }
        public DateTime TestDate { get; set; }
        public string ResultValue { get; set; }
        public double? NumericValue { get; set; }
        public string ReferenceRange { get; set; }
        public bool? IsAbnormal { get; set; }
        public string Status { get; set; }
        public string StatusColor { get; set; }
        public string TestRequestDate { get; set; }
        public string DateFormatted => TestDate.ToString("dd MMM yyyy");
        public string DisplayValue => $"{ResultValue} {Unit}";
        public string Unit { get; set; }
        public bool IsInRange { get; set; }
    }

    // ============================================
    // TEST RESULT TREND
    // ============================================
    public class TestResultTrendViewModel
    {
        public double FirstValue { get; set; }
        public double LastValue { get; set; }
        public double Change { get; set; }
        public double? ChangePercentage { get; set; }
        public string Direction { get; set; }  // "Up", "Down", "Stable"
        public string DirectionColor { get; set; }
        public string DirectionIcon { get; set; }
        public double Average { get; set; }
        public double MinValue { get; set; }
        public double MaxValue { get; set; }
        public List<double> Values { get; set; }
        public List<DateTime> Dates { get; set; }
    }

    // ============================================
    // TRENDING TEST
    // ============================================
    public class TrendingTestViewModel
    {
        public int TestTypeId { get; set; }
        public string TestName { get; set; }
        public string Category { get; set; }
        public int Frequency { get; set; }  // How many times tested
        public string Trend { get; set; }
        public string TrendColor { get; set; }
        public double? TrendPercentage { get; set; }
        public string TrendIcon { get; set; }
        public string LastResult { get; set; }
        public string ReferenceRange { get; set; }
        public bool? IsAbnormal { get; set; }
    }

    // ============================================
    // CHART DATA
    // ============================================
    public class ChartDataViewModel
    {
        public string ChartType { get; set; }  // "Line", "Bar"
        public List<string> Labels { get; set; }
        public List<ChartDatasetViewModel> Datasets { get; set; }
        public ChartOptionsViewModel Options { get; set; }
    }

    public class ChartDatasetViewModel
    {
        public string Label { get; set; }
        public List<double> Data { get; set; }
        public string BorderColor { get; set; }
        public string BackgroundColor { get; set; }
        public bool Fill { get; set; } = false;
        public int PointRadius { get; set; } = 4;
        public string PointBackgroundColor { get; set; }
        public List<string> PointColors { get; set; }
        public List<string> PointLabels { get; set; }  // For abnormal values
        public bool Tension { get; set; } = false;
    }

    public class ChartOptionsViewModel
    {
        public bool Responsive { get; set; } = true;
        public bool MaintainAspectRatio { get; set; } = false;
        public string Title { get; set; }
        public string XAxisLabel { get; set; } = "Date";
        public string YAxisLabel { get; set; } = "Result";
        public bool ShowLegend { get; set; } = true;
        public string LegendPosition { get; set; } = "top";
        public double? MinY { get; set; }
        public double? MaxY { get; set; }
        public List<AnnotationViewModel> Annotations { get; set; }
    }

    public class AnnotationViewModel
    {
        public double Value { get; set; }
        public string Label { get; set; }
        public string Color { get; set; }
        public string BorderColor { get; set; }
        public double BorderWidth { get; set; } = 2;
        public string BorderDash { get; set; } = "5,5";
    }
}