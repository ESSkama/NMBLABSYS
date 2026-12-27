using System.Threading.Tasks;

namespace NMHL.Services
{
    public interface IEmailService
    {
        Task SendEmailAsync(string email, string subject, string htmlMessage);
        Task SendPasswordResetEmailAsync(string email, string resetLink);
        Task SendWelcomeEmailAsync(string email, string firstName, string lastName);
        Task SendStaffWelcomeEmailAsync(string email, string firstName, string lastName, string role);
        Task SendPatientAccountCreatedEmailAsync(string email, string firstName, string lastName, string temporaryPassword);
        Task SendDoctorAccountCreatedEmailAsync(string email, string firstName, string lastName, string password, string hpcsaNumber);
        Task SendDoctorPasswordResetEmailAsync(string email, string firstName, string lastName, string newPassword);
        Task SendTechnicianAccountCreatedEmailAsync(string email, string firstName, string lastName, string password, string employeeNumber);
       
        Task SendTechnicianPasswordResetEmailAsync(string email, string firstName, string lastName, string newPassword);

        // Returns true when SMTP accepts the email.
        // Returns false when a development preview is saved instead.
        // Throws an exception if sending or saving fails.
        Task<bool> SendEmailWithPdfAsync(
            string email,
            string subject,
            string htmlMessage,
            byte[] pdfBytes,
            string attachmentName);
    }
}

