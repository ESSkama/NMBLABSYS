using Microsoft.AspNetCore.Mvc.Rendering;
using NMHL.Models;

namespace NMHL.Models.ViewModels
{
    // =========================================================
    // CLINICAL INFORMATION
    // These are display models, not database entities.
    // =========================================================

    public class TechnicianConditionItemViewModel
    {
        public int PatientConditionId { get; set; }

        public string ConditionName { get; set; } = string.Empty;

        public DateTime DiagnosisDate { get; set; }

        public string? DiagnosedBy { get; set; }

        public bool IsActive { get; set; }

        public DateTime? DiscontinuedDate { get; set; }

        public string? DiscontinuedReason { get; set; }

        public bool IsCurrent =>
            IsActive && !DiscontinuedDate.HasValue;

        public string StatusText =>
            IsCurrent ? "Active" : "Inactive / discontinued";
    }

    public class TechnicianAllergyItemViewModel
    {
        public int PatientAllergyId { get; set; }

        public string AllergyName { get; set; } = string.Empty;

        public AllergySeverity Severity { get; set; }
            = AllergySeverity.Unknown;

        public string? ReactionDescription { get; set; }

        public DateTime? FirstReactionDate { get; set; }

        public string? DiagnosedBy { get; set; }

        public bool IsActive { get; set; }

        public DateTime? DeactivatedDate { get; set; }

        public string? DeactivatedReason { get; set; }

        public bool IsCurrent =>
            IsActive && !DeactivatedDate.HasValue;

        public string StatusText =>
            IsCurrent ? "Active" : "Inactive";
    }

    public class TechnicianMedicationItemViewModel
    {
        public int PatientMedicationId { get; set; }

        public string MedicationName { get; set; } = string.Empty;

        public string Dosage { get; set; } = string.Empty;

        public string Frequency { get; set; } = string.Empty;

        public string? Timing { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        public string? Notes { get; set; }

        public string? PrescribedBy { get; set; }

        public bool IsActive { get; set; }

        public DateTime? DiscontinuedDate { get; set; }

        public string? DiscontinuedReason { get; set; }

        // Use the clinical information's retrieval date when
        // separating current medication from other records.
        public bool IsCurrentOn(DateTime date)
        {
            return IsActive
                && !DiscontinuedDate.HasValue
                && StartDate.Date <= date.Date
                && (!EndDate.HasValue || EndDate.Value.Date >= date.Date);
        }

        public string GetStatusText(DateTime date)
        {
            if (!IsActive || DiscontinuedDate.HasValue)
                return "Inactive / discontinued";

            if (StartDate.Date > date.Date)
                return "Scheduled";

            if (EndDate.HasValue && EndDate.Value.Date < date.Date)
                return "Ended";

            return "Current";
        }
    }

    // =========================================================
    // PENDING REQUESTS AND SAMPLE RECEIPT
    // =========================================================

    public class PendingRequestListViewModel
    {
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public TestRequestUrgency Urgency { get; set; }
        public int TotalSamples { get; set; }
        public int ReceivedSamples { get; set; }
    }

    public class ReceiveRequestViewModel
    {
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }

        public string PatientName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;

        public TestRequestUrgency Urgency { get; set; }
        public TestRequestStatus Status { get; set; }

        // =========================================================
        // CLINICAL INFORMATION
        // Loaded by the controller as soon as the technician is
        // working the request. Patient identity is never included.
        // =========================================================
        public int? PatientAge { get; set; }

        public string? ClinicalNotes { get; set; }

        // Existing name-only lists retained during the update.
        public List<string> PatientConditions { get; set; } = new();

        public List<string> PatientAllergies { get; set; } = new();

        public List<string> PatientMedications { get; set; } = new();

        // Detailed clinical records, including historical entries.
        public List<TechnicianConditionItemViewModel> ConditionDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianAllergyItemViewModel> AllergyDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianMedicationItemViewModel> MedicationDetails
        {
            get;
            set;
        } = new();

        public DateTime? ClinicalInformationRetrievedAt { get; set; }

        public bool HasClinicalInformation =>
            ConditionDetails.Any()
            || AllergyDetails.Any()
            || MedicationDetails.Any()
            || PatientConditions.Any()
            || PatientAllergies.Any()
            || PatientMedications.Any()
            || !string.IsNullOrWhiteSpace(ClinicalNotes);

        // =========================================================
        // SAMPLES
        // =========================================================
        public List<SampleRowViewModel> Samples { get; set; } = new();

        // Set by the controller when at least one eligible test
        // has its own required sample received and not rejected.
        public bool CanSelectTests { get; set; }
    }

    public class SampleRowViewModel
    {
        public int SampleId { get; set; }

        // Identifies the specific test requiring this sample.
        public int? TestRequestDetailId { get; set; }
        public string TestName { get; set; } = string.Empty;

        public string SampleBarcode { get; set; } = string.Empty;

        public int SampleTypeId { get; set; }
        public string SampleTypeName { get; set; } = string.Empty;

        public DateTime? DateReceived { get; set; }

        public string ReceivedByTechnicianName { get; set; }
            = string.Empty;

        // Loaded from the existing test history records.
        // These are display properties, not new database columns.
        public bool IsRejected { get; set; }

        public string? RejectionReason { get; set; }
        public DateTime? DateRejected { get; set; }
        public string? RejectedByName { get; set; }

        public bool IsReceived =>
            DateReceived.HasValue && !IsRejected;

        // Set by the controller after checking sample and test state.
        public bool CanReceive { get; set; }
        public bool CanReject { get; set; }
        public bool CanEditBarcode { get; set; }

        // Explains why an action is unavailable, when necessary.
        public string? ActionUnavailableReason { get; set; }
    }

    public class PendingSamplesViewModel
    {
        public string? SearchTerm { get; set; }
        public TestRequestUrgency? Urgency { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        public List<PendingRequestListViewModel> Requests { get; set; }
            = new();

        public List<SelectListItem> UrgencyOptions { get; set; }
            = new();

        public bool HasActiveFilters =>
            !string.IsNullOrWhiteSpace(SearchTerm)
            || Urgency.HasValue
            || FromDate.HasValue
            || ToDate.HasValue;
    }

    // =========================================================
    // WORKLIST
    // =========================================================

    public class WorklistViewModel
    {
        public string? SearchTerm { get; set; }
        public TestRequestUrgency? Urgency { get; set; }
        public TestRequestStatus? Status { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        public List<WorklistRowViewModel> Requests { get; set; }
            = new();

        public List<SelectListItem> UrgencyOptions { get; set; }
            = new();

        public List<SelectListItem> StatusOptions { get; set; }
            = new();

        public bool HasAny => Requests.Any();

        public bool HasActiveFilters =>
            !string.IsNullOrWhiteSpace(SearchTerm)
            || Urgency.HasValue
            || Status.HasValue
            || FromDate.HasValue
            || ToDate.HasValue;
    }

    public class WorklistRowViewModel
    {
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public TestRequestUrgency Urgency { get; set; }
        public TestRequestStatus RequestStatus { get; set; }

        public int AvailableToMe { get; set; }
        public int InProgressByMe { get; set; }
    }

    // =========================================================
    // AVAILABLE TESTS
    // =========================================================

    public class AvailableTestsViewModel
    {
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; } = string.Empty;

        public DateTime RequestDate { get; set; }

        public string PatientName { get; set; } = string.Empty;
        public int? PatientAge { get; set; }

        public string DoctorName { get; set; } = string.Empty;

        public TestRequestUrgency Urgency { get; set; }

        public TestRequestStatus Status { get; set; }

        public string? ClinicalNotes { get; set; }

        // Kept while we update the existing controller and views.
        public List<string> PatientConditions { get; set; } = new();

        public List<string> PatientAllergies { get; set; } = new();

        public List<string> PatientMedications { get; set; } = new();

        // Detailed clinical records.
        public List<TechnicianConditionItemViewModel> ConditionDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianAllergyItemViewModel> AllergyDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianMedicationItemViewModel> MedicationDetails
        {
            get;
            set;
        } = new();

        public DateTime? ClinicalInformationRetrievedAt { get; set; }

        // The controller must set this after checking access.
        // Empty medical records must not determine permission.
        public bool CanShowPatientContext { get; set; }

        public bool HasClinicalInformation =>
            ConditionDetails.Any()
            || AllergyDetails.Any()
            || MedicationDetails.Any()
            || PatientConditions.Any()
            || PatientAllergies.Any()
            || PatientMedications.Any()
            || !string.IsNullOrWhiteSpace(ClinicalNotes);

        public List<TestDetailRowViewModel> Tests { get; set; }
            = new();
    }

    public class TestDetailRowViewModel
    {
        public int TestRequestDetailId { get; set; }
        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string Units { get; set; } = string.Empty;

        public decimal NormalRangeMin { get; set; }
        public decimal NormalRangeMax { get; set; }
        public int TurnAroundTime { get; set; }

        public TestRequestDetailStatus DetailStatus { get; set; }
        public VerificationStatus VerificationStatus { get; set; }

        public int? TechnicianId { get; set; }
        public string? TechnicianName { get; set; }

        public DateTime? TestStartDate { get; set; }
        public DateTime? ExpectedCompletion { get; set; }

        public bool IsOverdue { get; set; }
        public bool CanBeSelectedByMe { get; set; }
        public bool IsAssignedToMe { get; set; }
        public bool IsAssignedToOther { get; set; }
        public bool AlreadyCompleted { get; set; }
    }

    // =========================================================
    // IN-PROGRESS TESTS
    // =========================================================

    public class InProgressTestsViewModel
    {
        public string? SearchTerm { get; set; }
        public TestRequestUrgency? Urgency { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        public List<InProgressTestRowViewModel> Tests { get; set; }
            = new();

        public List<SelectListItem> UrgencyOptions { get; set; }
            = new();

        public bool HasAny => Tests.Any();

        public bool HasActiveFilters =>
            !string.IsNullOrWhiteSpace(SearchTerm)
            || Urgency.HasValue
            || FromDate.HasValue
            || ToDate.HasValue;
    }

    public class InProgressTestRowViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }
        public DateTime RequestDate { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public TestRequestUrgency Urgency { get; set; }

        public DateTime? TestStartDate { get; set; }
        public DateTime? ExpectedCompletion { get; set; }
        public bool IsOverdue { get; set; }
    }

    // =========================================================
    // CAPTURE RESULT
    // =========================================================

    public class CaptureResultViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; } = string.Empty;

        public string PatientName { get; set; } = string.Empty;
        public int? PatientAge { get; set; }

        public string DoctorName { get; set; } = string.Empty;

        public string? ClinicalNotes { get; set; }

        // Existing name-only lists retained during the update.
        public List<string> PatientConditions { get; set; } = new();

        public List<string> PatientAllergies { get; set; } = new();

        public List<string> PatientMedications { get; set; } = new();

        // Detailed clinical records.
        public List<TechnicianConditionItemViewModel> ConditionDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianAllergyItemViewModel> AllergyDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianMedicationItemViewModel> MedicationDetails
        {
            get;
            set;
        } = new();

        public DateTime? ClinicalInformationRetrievedAt { get; set; }

        public bool HasClinicalInformation =>
            ConditionDetails.Any()
            || AllergyDetails.Any()
            || MedicationDetails.Any()
            || PatientConditions.Any()
            || PatientAllergies.Any()
            || PatientMedications.Any()
            || !string.IsNullOrWhiteSpace(ClinicalNotes);

        // Test details.
        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string Units { get; set; } = string.Empty;

        public decimal NormalRangeMin { get; set; }
        public decimal NormalRangeMax { get; set; }

        public string? NormalQualitativeValue { get; set; }

        public bool IsQualitative =>
            !string.IsNullOrWhiteSpace(NormalQualitativeValue);

        // Previously saved values.
        public string? ResultValue { get; set; }
        public string? ResultNotes { get; set; }

        // Form inputs.
        public string InputResultValue { get; set; } = string.Empty;

        public string? InputResultNotes { get; set; }
    }

    // =========================================================
    // PENDING VERIFICATIONS
    // =========================================================

    public class PendingVerificationsViewModel
    {
        public string? SearchTerm { get; set; }
        public TestRequestUrgency? Urgency { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        public List<PendingVerificationRowViewModel> Tests { get; set; }
            = new();

        public List<SelectListItem> UrgencyOptions { get; set; }
            = new();

        public bool HasAny => Tests.Any();

        public bool HasActiveFilters =>
            !string.IsNullOrWhiteSpace(SearchTerm)
            || Urgency.HasValue
            || FromDate.HasValue
            || ToDate.HasValue;
    }

    public class PendingVerificationRowViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; } = string.Empty;
        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string PerformedBy { get; set; } = string.Empty;

        // Date the result was captured, not verified.
        public DateTime? CompletedDate { get; set; }

        public TestRequestUrgency Urgency { get; set; }
        public bool IsAbnormal { get; set; }

        public bool IsPerformedByMe { get; set; }
        public bool CanVerify { get; set; }

        public string VerificationMessage => IsPerformedByMe
            ? "Awaiting another technician"
            : CanVerify
                ? "Ready for your verification"
                : "Awaiting an authorised technician";
    }

    // =========================================================
    // RESULTS RETURNED FOR REVIEW
    // =========================================================

    public class ToBeReviewedViewModel
    {
        public string? SearchTerm { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }

        public List<ToBeReviewedRowViewModel> Tests { get; set; }
            = new();

        public bool HasAny => Tests.Any();

        public bool HasActiveFilters =>
            !string.IsNullOrWhiteSpace(SearchTerm)
            || FromDate.HasValue
            || ToDate.HasValue;
    }

    public class ToBeReviewedRowViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }
        public string TestName { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public string ReturnedBy { get; set; } = string.Empty;
        public DateTime? ReturnedDate { get; set; }
        public string LastNote { get; set; } = string.Empty;
    }

    // =========================================================
    // VERIFY / REVISE RESULT
    // =========================================================

    public class VerifyResultViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }

        public string RequestNumber { get; set; } = string.Empty;

        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string Units { get; set; } = string.Empty;

        public decimal NormalRangeMin { get; set; }
        public decimal NormalRangeMax { get; set; }

        public string? NormalQualitativeValue { get; set; }

        public bool IsQualitative =>
            !string.IsNullOrWhiteSpace(NormalQualitativeValue);

        public string PatientName { get; set; } = string.Empty;
        public int? PatientAge { get; set; }

        public string DoctorName { get; set; } = string.Empty;

        public string? ClinicalNotes { get; set; }

        // Existing name-only lists retained during the update.
        public List<string> PatientConditions { get; set; } = new();

        public List<string> PatientAllergies { get; set; } = new();

        public List<string> PatientMedications { get; set; } = new();

        // Detailed clinical records.
        public List<TechnicianConditionItemViewModel> ConditionDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianAllergyItemViewModel> AllergyDetails
        {
            get;
            set;
        } = new();

        public List<TechnicianMedicationItemViewModel> MedicationDetails
        {
            get;
            set;
        } = new();

        public DateTime? ClinicalInformationRetrievedAt { get; set; }

        public bool HasClinicalInformation =>
            ConditionDetails.Any()
            || AllergyDetails.Any()
            || MedicationDetails.Any()
            || PatientConditions.Any()
            || PatientAllergies.Any()
            || PatientMedications.Any()
            || !string.IsNullOrWhiteSpace(ClinicalNotes);

        // Captured result.
        public string? ResultValue { get; set; }
        public string? ResultNotes { get; set; }
        public ResultFlag? ResultFlag { get; set; }
        public string? ReferenceRange { get; set; }
        public DateTime? TestCompletionDate { get; set; }

        public string PerformedBy { get; set; } = string.Empty;

        // Existing review history.
        public List<TestReviewItemViewModel> Reviews { get; set; }
            = new();
        public List<TestResultHistoryItemViewModel> ResultHistory { get; set; } = new();
        // Revision form.
        public bool IsRevisionMode { get; set; }
        public string? InputResultValue { get; set; }
        public string? InputResultNotes { get; set; }
    }

    public class TestResultHistoryItemViewModel
    {
        public int TestResultHistoryEntryId { get; set; }

        public string Action { get; set; } = string.Empty;
        public DateTime OccurredAt { get; set; }

        public string ActorName { get; set; } = string.Empty;
        public string ActorRole { get; set; } = string.Empty;

        public string? PreviousResultValue { get; set; }
        public string? NewResultValue { get; set; }

        public string? PreviousResultNotes { get; set; }
        public string? NewResultNotes { get; set; }

        public ResultFlag? PreviousResultFlag { get; set; }
        public ResultFlag? NewResultFlag { get; set; }

        public VerificationStatus? PreviousVerificationStatus { get; set; }
        public VerificationStatus? NewVerificationStatus { get; set; }

        public string? ActionNotes { get; set; }
        public string? DoctorNotes { get; set; }
    }

    public class TestReviewItemViewModel
    {
        public string ReviewerName { get; set; } = string.Empty;
        public DateTime ReviewDate { get; set; }
        public string ReviewNotes { get; set; } = string.Empty;
    }

    // =========================================================
    // TECHNICIAN DASHBOARD
    // =========================================================

    public class TechnicianDashboardViewModel
    {
        public string TechnicianName { get; set; } = string.Empty;

        // Unfiltered counts.
        public int StatUrgentCount { get; set; }
        public int OverdueCount { get; set; }
        public int NearingLimitCount { get; set; }
        public int InProgressCount { get; set; }
        public int AwaitingVerificationCount { get; set; }
        public int AwaitingRevisionCount { get; set; }

        // Filters.
        public TestRequestUrgency? Urgency { get; set; }
        public int? CategoryId { get; set; }
        public string? DueWindow { get; set; }
        public int? RequestNumber { get; set; }

        // Dropdown options.
        public List<SelectListItem> UrgencyOptions { get; set; }
            = new();

        public List<SelectListItem> CategoryOptions { get; set; }
            = new();

        public List<SelectListItem> DueWindowOptions { get; set; }
            = new();

        public bool HasActiveFilters =>
            Urgency.HasValue
            || CategoryId.HasValue
            || (
                !string.IsNullOrWhiteSpace(DueWindow)
                && DueWindow != "any"
            )
            || RequestNumber.HasValue;

        // Filtered lists.
        public List<DashboardTestRowViewModel> InProgress { get; set; }
            = new();

        public List<DashboardTestRowViewModel> WaitingToBeSelected
        {
            get;
            set;
        } = new();

        public List<DashboardTestRowViewModel> AwaitingVerification
        {
            get;
            set;
        } = new();

        public List<DashboardTestRowViewModel> AwaitingRevision
        {
            get;
            set;
        } = new();

        // Counts after filtering.
        public int InProgressTotal { get; set; }
        public int WaitingToBeSelectedTotal { get; set; }
        public int AwaitingVerificationTotal { get; set; }
        public int AwaitingRevisionTotal { get; set; }
    }

    public class DashboardTestRowViewModel
    {
        public int TestRequestDetailId { get; set; }
        public int TestRequestId { get; set; }
        public string TestName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string PatientName { get; set; } = string.Empty;
        public TestRequestUrgency Urgency { get; set; }
        public DateTime? ExpectedCompletion { get; set; }
        public bool IsOverdue { get; set; }
        public bool IsNearingLimit { get; set; }
    }

    public class DashboardListSectionViewModel
    {
        public string Title { get; set; } = string.Empty;
        public string IconClass { get; set; } = string.Empty;
        public string ViewAllAction { get; set; } = string.Empty;

        public List<DashboardTestRowViewModel> Items { get; set; }
            = new();

        public int TotalCount { get; set; }
    }
}