using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Patient
    {
        public int PatientId { get; set; }

        [Required, MaxLength(50)]
        public string FirstName { get; set; }

        [Required, MaxLength(50)]
        public string LastName { get; set; }

        [Required, MaxLength(13)]
        public string IDNumber { get; set; }

        [Required]
        public DateOnly DOB { get; set; }

        [Required, MaxLength(15)]
        public string PhoneNumber { get; set; }

        [Required, EmailAddress, MaxLength(50)]
        public string Email { get; set; }

        public string? StreetAddress { get; set; }
        public string? Suburb { get; set; }
        public string? PostalCode { get; set; }
        public string? City { get; set; } = "Gqeberha (Port Elizabeth)";
        public string? Province { get; set; } = string.Empty;
        public string? Country { get; set; } = "South Africa";

        public string IdentityUserId { get; set; }
        public IdentityUser IdentityUser { get; set; }

        // Doctor who originally created this patient account.
        // Null means the patient account was created outside the Doctor subsystem.
        public int? CreatedByDoctorId { get; set; }
        public Doctor? CreatedByDoctor { get; set; }

        public DateTime RegistrationDate { get; set; } = DateTime.Now;
        public bool MustChangePassword { get; set; } = true;

        public string FullName => $"{FirstName} {LastName}";
        public int Age
        {
            get
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                var age = today.Year - DOB.Year;
                if (DOB > today.AddYears(-age)) age--;
                return age;
            }
        }

        // Navigation Properties
        public ICollection<PatientCondition> PatientConditions { get; set; }
        public ICollection<PatientAllergy> PatientAllergies { get; set; }
        public ICollection<PatientMedication> PatientMedications { get; set; }
        public ICollection<TestRequest> TestRequests { get; set; }
        // access granted by this patient to doctors
        public ICollection<TestRequestAccess> AccessGrants { get; set; }

        //consent audit history for this patient
        public ICollection<ConsentLog> ConsentLogs { get; set; }
        public ICollection<Notification> Notifications { get; set; }
    }
}