using System;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class TestResultHistoryEntry
    {
        public int TestResultHistoryEntryId { get; set; }

        // Link history to the test, without a direct patient relationship.
        public int TestRequestDetailId { get; set; }

        public TestRequestDetail TestRequestDetail { get; set; } = null!;

        // Examples: Captured, Returned, Revised, Verified, DoctorNote.
        [Required]
        [MaxLength(50)]
        public string Action { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; } = DateTime.Now;

        // Populate these from the authenticated account on the server.
        [Required]
        [MaxLength(450)]
        public string ActorUserId { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string ActorName { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string ActorRole { get; set; } = string.Empty;

        // Result before and after the action.
        public string? PreviousResultValue { get; set; }
        public string? NewResultValue { get; set; }

        public string? PreviousResultNotes { get; set; }
        public string? NewResultNotes { get; set; }

        public ResultFlag? PreviousResultFlag { get; set; }
        public ResultFlag? NewResultFlag { get; set; }

        // Verification state before and after the action.
        public VerificationStatus? PreviousVerificationStatus { get; set; }
        public VerificationStatus? NewVerificationStatus { get; set; }

        // Return reason, revision explanation, or verification comment.
        public string? ActionNotes { get; set; }

        // Doctor's note associated with this event, when applicable.
        public string? DoctorNotes { get; set; }
    }
}
