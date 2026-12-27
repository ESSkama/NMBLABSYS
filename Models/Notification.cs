using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Notification
    {
        //PK
        public int NotificationId { get; set; }

        //FK(s)
        public int? TestRequestId { get; set; }
        public TestRequest? TestRequest { get; set; }

        public int? PatientId { get; set; }
        public Patient? Patient { get; set; }

        public int? DoctorId { get; set; }
        public Doctor? Doctor { get; set; }

        //Properties
        [Required, MaxLength(50)]
        public string NotificationType { get; set; }

        public string? DoctorsNote { get; set; }

        [Required, MaxLength(50)]
        public string Status { get; set; }

        public DateTime DateSent { get; set; } = DateTime.Now;
    }
}
