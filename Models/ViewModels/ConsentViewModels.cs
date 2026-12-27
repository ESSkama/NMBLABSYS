using NMHL.Models;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // CONSENT MANAGEMENT DASHBOARD
    // ============================================
    public class ConsentDashboardViewModel
    {
        public Patient Patient { get; set; }
        public int TotalActiveAccess { get; set; }
        public int TotalRevokedAccess { get; set; }
        public int TotalDoctorsWithAccess { get; set; }
        public List<DoctorAccessViewModel> ActiveAccess { get; set; }
        public List<DoctorAccessViewModel> RevokedAccess { get; set; }
        public List<ConsentLogViewModel> RecentActivity { get; set; }
    }

    // ============================================
    // DOCTOR ACCESS VIEW
    // ============================================
    public class DoctorAccessViewModel
    {
        public int TestRequestAccessId { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; }
        public string DoctorEmail { get; set; }
        public string DoctorSpecialization { get; set; }
        public string DoctorPhone { get; set; }
        public int TestRequestId { get; set; }
        public string TestRequestDate { get; set; }
        public string TestRequestStatus { get; set; }
        public int TestCount { get; set; }
        public AccessStatus Status { get; set; }
        public string StatusDisplay => Status.ToString();
        public string StatusColor => Status == AccessStatus.Active ? "success" : "danger";
        public DateTime GrantedDate { get; set; }
        public DateTime? RevokedDate { get; set; }
        public string RevokedReason { get; set; }
        public string SharedTests { get; set; }
        public string GrantedDateFormatted => GrantedDate.ToString("dd MMM yyyy HH:mm");
        public string RevokedDateFormatted => RevokedDate?.ToString("dd MMM yyyy HH:mm") ?? "N/A";
    }

    // ============================================
    // GRANT ACCESS VIEW
    // ============================================
    public class GrantAccessViewModel
    {
        public int PatientId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Please select a doctor")]
        [Display(Name = "Doctor")]
        public int DoctorId { get; set; }

        [Required(ErrorMessage = "Please select at least one test request")]
        [MinLength(1, ErrorMessage = "Please select at least one test request")]
        [Display(Name = "Test Requests")]
        public List<int> SelectedTestRequestIds { get; set; }

        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public List<DoctorSelectViewModel> AvailableDoctors { get; set; } = new();
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public List<TestRequestSelectViewModel> AvailableTestRequests { get; set; } = new();
    }

    public class DoctorSelectViewModel
    {
        public int DoctorId { get; set; }
        public string FullName { get; set; }
        public string Email { get; set; }
        public string Specialization { get; set; }
        public string DisplayName => $"{FullName} - {Specialization} ({Email})";
    }

    public class TestRequestSelectViewModel
    {
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string Status { get; set; }
        public int TestCount { get; set; }
        public List<string> TestNames { get; set; }
        public string DisplayName => $"Request #{TestRequestId} - {RequestDate:dd MMM yyyy} ({TestCount} tests)";
        public string RequestDateFormatted => RequestDate.ToString("dd MMM yyyy");
    }

    // ============================================
    // CONSENT LOG VIEW
    // ============================================
    public class ConsentLogViewModel
    {
        public int ConsentLogId { get; set; }
        public string Action { get; set; }
        public string DoctorName { get; set; }
        public string TestRequestDetails { get; set; }
        public string Details { get; set; }
        public DateTime ActionDate { get; set; }
        public string PerformedBy { get; set; }
        public string ActionDateFormatted => ActionDate.ToString("dd MMM yyyy HH:mm");
        public string ActionIcon => Action switch
        {
            "Granted" => "fa-check-circle text-success",
            "Requested" => "fa-user-shield text-warning",
            _ => "fa-times-circle text-danger"
        };

        public string ActionColor => Action switch
        {
            "Granted" => "success",
            "Requested" => "warning",
            _ => "danger"
        };
    }

    // ============================================
    // REVOKE ACCESS VIEW
    // ============================================
    public class RevokeAccessViewModel
    {
        public int TestRequestAccessId { get; set; }
        public int PatientId { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; }
        public int TestRequestId { get; set; }
        public string TestRequestDate { get; set; }

        [Display(Name = "Reason for Revoking")]
        [MaxLength(500)]
        public string RevokeReason { get; set; }
    }
}