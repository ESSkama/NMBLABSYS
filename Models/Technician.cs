using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Technician
    {
        // PK
        public int TechnicianId { get; set; }

        // Properties
        public string FirstName { get; set; }
        public string LastName { get; set; }

        [MaxLength(13)]
        public string IDNumber { get; set; }

        [MaxLength(8)]
        public string EmployeeNumber { get; set; }

        [MaxLength(50)]
        public string Email { get; set; }

        public string ContactNumber { get; set; }
        // ❌ REMOVE THIS: public string PasswordHash { get; set; }

        // Link to Identity User
        public string IdentityUserId { get; set; }

        // Additional properties for tracking
        public DateTime CreatedDate { get; set; }
        public string CreatedBy { get; set; }
        public bool IsActive { get; set; } = true;

        // Attribute is used to ensure the technician changes password at 1st login
        public bool MustChangePassword { get; set; } = true;

        // Navigation Properties
        public ICollection<Sample> Samples { get; set; }
        public ICollection<TestRequestDetail> TestRequestDetails { get; set; }
        public ICollection<TestReview> TestReviews { get; set; }
        public ICollection<TechnicianTestType> TechnicianTestTypes { get; set; }
    }
}