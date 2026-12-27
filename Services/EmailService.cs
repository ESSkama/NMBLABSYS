using System.Text.Encodings.Web;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace NMHL.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        // Password reset links should expire after 15 minutes.
        // This must ALSO be configured in your token provider.
        private const int PasswordResetExpirationMinutes = EmailSecuritySettings.ExpirationMinutes;

        public EmailService(
            IConfiguration configuration,
            ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        // ============================================================
        // MAIN EMAIL METHOD
        // ============================================================

        public async Task SendEmailAsync(
            string email,
            string subject,
            string htmlMessage)
        {
            htmlMessage = EnsureBrandedEmail(subject, htmlMessage);
            bool useRealEmail =
                _configuration.GetValue<bool>("EmailSettings:UseRealEmail");

            _logger.LogInformation(
                "Attempting to send email to {Email}. UseRealEmail: {UseRealEmail}",
                email,
                useRealEmail);

            if (useRealEmail)
            {
                await SendRealEmailAsync(
                    email,
                    subject,
                    htmlMessage);
            }
            else
            {
                await SendDebugEmailAsync(
                    email,
                    subject,
                    htmlMessage);
            }
        }

        public async Task<bool> SendEmailWithPdfAsync(
    string email,
    string subject,
    string htmlMessage,
    byte[] pdfBytes,
    string attachmentName)
        {
            if (string.IsNullOrWhiteSpace(email))
                throw new ArgumentException("Recipient email is required.");

            if (pdfBytes == null || pdfBytes.Length == 0)
                throw new ArgumentException("The PDF attachment is empty.");

            // Accept a filename, not a directory path.
            if (string.IsNullOrWhiteSpace(attachmentName) ||
                attachmentName.Contains('/') ||
                attachmentName.Contains('\\') ||
                attachmentName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !attachmentName.EndsWith(
                    ".pdf",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Provide a valid PDF filename, for example Results-123.pdf.");
            }

            bool useRealEmail =
                _configuration.GetValue<bool>("EmailSettings:UseRealEmail");

            var senderEmail = _configuration["EmailSettings:SenderEmail"];

            // A fictional sender is sufficient for local previews.
            if (!useRealEmail && string.IsNullOrWhiteSpace(senderEmail))
                senderEmail = "preview@example.test";

            if (string.IsNullOrWhiteSpace(senderEmail))
            {
                throw new InvalidOperationException(
                    "EmailSettings:SenderEmail is not configured.");
            }

            var message = new MimeMessage();

            message.From.Add(new MailboxAddress("HemaLab", senderEmail));
            message.To.Add(MailboxAddress.Parse(email));
            message.Subject = subject;
            message.Date = DateTimeOffset.Now;
            message.MessageId = MimeKit.Utils.MimeUtils.GenerateMessageId();

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = EnsureBrandedEmail(subject, htmlMessage)
            };

            bodyBuilder.Attachments.Add(
                attachmentName,
                pdfBytes,
                new ContentType("application", "pdf"));

            message.Body = bodyBuilder.ToMessageBody();

            try
            {
                // ----------------------------------------------------
                // LOCAL PREVIEW: no email is sent.
                // Save outside the project and outside wwwroot.
                // ----------------------------------------------------
                if (!useRealEmail)
                {
                    var previewId =
                        $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";

                    var previewDirectory = Path.Combine(
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.LocalApplicationData),
                        "NMHL",
                        "EmailPreviews",
                        previewId);

                    Directory.CreateDirectory(previewDirectory);

                    var pdfPath = Path.Combine(
                        previewDirectory,
                        attachmentName);

                    var emailPath = Path.Combine(
                        previewDirectory,
                        "message.eml");

                    // Save the standalone PDF so it can be opened directly.
                    await File.WriteAllBytesAsync(pdfPath, pdfBytes);

                    // Save the email, including its actual PDF attachment.
                    await message.WriteToAsync(emailPath);

                    _logger.LogInformation(
                        "Email was NOT sent. PDF and email preview saved in {Folder}",
                        previewDirectory);

                    return false;
                }

                // ----------------------------------------------------
                // SMTP DELIVERY
                // ----------------------------------------------------
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var smtpPortValue = _configuration["EmailSettings:SmtpPort"];
                var senderPassword = _configuration["EmailSettings:SenderPassword"];

                if (string.IsNullOrWhiteSpace(smtpServer))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SmtpServer is not configured.");
                }

                if (!int.TryParse(smtpPortValue, out int smtpPort) ||
                    smtpPort < 1 ||
                    smtpPort > 65535)
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SmtpPort is invalid.");
                }

                if (string.IsNullOrWhiteSpace(senderPassword))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SenderPassword is not configured.");
                }

                using var client = new SmtpClient();

                client.Timeout = 20000;

                // Port 465 uses TLS immediately.
                // Other ports use STARTTLS, matching your existing setup.
                var security = smtpPort == 465
                    ? SecureSocketOptions.SslOnConnect
                    : SecureSocketOptions.StartTls;

                await client.ConnectAsync(
                    smtpServer,
                    smtpPort,
                    security);

                await client.AuthenticateAsync(
                    senderEmail,
                    senderPassword);

                await client.SendAsync(message);

                // SMTP has accepted the message at this point.
                // A disconnect failure must not be reported as a send failure.
                try
                {
                    await client.DisconnectAsync(true);
                }
                catch (Exception disconnectError)
                {
                    _logger.LogWarning(
                        disconnectError,
                        "SMTP accepted the PDF email, but disconnect failed.");
                }

                _logger.LogInformation(
                    "SMTP accepted the email with PDF attachment.");

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to send or save the PDF email.");

                // Let the controller report notification failure accurately.
                throw;
            }
        }

        // ============================================================
        // REAL EMAIL
        // ============================================================

        private async Task SendRealEmailAsync(
            string email,
            string subject,
            string htmlMessage)
        {
            try
            {
                var smtpServer =
                    _configuration["EmailSettings:SmtpServer"];

                var smtpPortValue =
                    _configuration["EmailSettings:SmtpPort"];

                var senderEmail =
                    _configuration["EmailSettings:SenderEmail"];

                var senderPassword =
                    _configuration["EmailSettings:SenderPassword"];

                if (string.IsNullOrWhiteSpace(smtpServer))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SmtpServer is not configured.");
                }

                if (!int.TryParse(
                        smtpPortValue,
                        out int smtpPort))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SmtpPort is not configured correctly.");
                }

                if (string.IsNullOrWhiteSpace(senderEmail))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SenderEmail is not configured.");
                }

                if (string.IsNullOrWhiteSpace(senderPassword))
                {
                    throw new InvalidOperationException(
                        "EmailSettings:SenderPassword is not configured.");
                }

                _logger.LogInformation(
                    "Connecting to SMTP server {SmtpServer}:{SmtpPort}",
                    smtpServer,
                    smtpPort);

                var message = new MimeMessage();

                message.From.Add(
                    new MailboxAddress(
                        "HemaLab",
                        senderEmail));

                message.To.Add(
                    MailboxAddress.Parse(email));

                message.Subject = subject;

                message.Body = new TextPart("html")
                {
                    Text = htmlMessage
                };

                using var client = new SmtpClient();

                client.Timeout = 20000;

                // STARTTLS on port 587
                await client.ConnectAsync(
                    smtpServer,
                    smtpPort,
                    SecureSocketOptions.StartTls);

                await client.AuthenticateAsync(
                    senderEmail,
                    senderPassword);

                await client.SendAsync(message);

                await client.DisconnectAsync(true);

                _logger.LogInformation(
                    "Email sent successfully to {Email}",
                    email);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to send email to {Email}",
                    email);

                throw;
            }
        }

        // ============================================================
        // DEBUG EMAIL
        // ============================================================

        private async Task SendDebugEmailAsync(
            string email,
            string subject,
            string htmlMessage)
        {
            Console.WriteLine();
            Console.WriteLine("=================================================");
            Console.WriteLine("HEMA LAB — DEVELOPMENT EMAIL");
            Console.WriteLine("=================================================");
            Console.WriteLine($"TO      : {email}");
            Console.WriteLine($"SUBJECT : {subject}");
            Console.WriteLine("=================================================");
            Console.WriteLine(htmlMessage);
            Console.WriteLine("=================================================");
            Console.WriteLine();

            try
            {
                var logPath = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "email_log.txt");

                var logEntry =
                    "\n\n" +
                    "=================================================\n" +
                    "HEMA LAB — DEVELOPMENT EMAIL\n" +
                    "=================================================\n" +
                    $"TO      : {email}\n" +
                    $"SUBJECT : {subject}\n" +
                    $"TIME    : {DateTime.Now}\n" +
                    "=================================================\n" +
                    htmlMessage +
                    "\n=================================================\n";

                await File.AppendAllTextAsync(
                    logPath,
                    logEntry);

                _logger.LogInformation(
                    "Development email logged to {LogPath}",
                    logPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to log development email.");
            }

            await Task.CompletedTask;
        }

        // ============================================================
        // PASSWORD RESET LINK
        // ============================================================

        public async Task SendPasswordResetEmailAsync(
            string email,
            string resetLink)
        {
            var safeResetLink = Encode(resetLink);

            var subject =
                "Reset your HemaLab password";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    We received a request to reset the password for your
                    <strong>HemaLab</strong> account.
                </p>

                <p style=""margin:0 0 24px 0;"">
                    Use the button below to create a new password.
                    For your security, this password reset link will expire in
                    <strong>{PasswordResetExpirationMinutes} minutes</strong>.
                </p>

                {BuildPrimaryButton(
                    safeResetLink,
                    "Reset Password")}

                {BuildInfoBox(
                    "Security reminder",
                    "If you did not request a password reset, you can safely ignore this email. Your current password will remain unchanged.")}

                <p style=""margin:24px 0 0 0;font-size:12px;line-height:1.7;color:#777;"">
                    For security reasons, do not forward this email or share the reset link with anyone.
                </p>
            ";

            var message = BuildBrandedEmail(
                "Reset your HemaLab password securely.",
                "ACCOUNT SECURITY",
                "Password Reset Request",
                content,
                $"This password reset link expires in {PasswordResetExpirationMinutes} minutes.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // PATIENT WELCOME EMAIL
        // ============================================================

        public async Task SendWelcomeEmailAsync(
            string email,
            string firstName,
            string lastName)
        {
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);

            var subject =
                "Welcome to HemaLab";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>{safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Welcome to <strong>HemaLab</strong>, the digital laboratory
                    system of Nelson Mandela Bay Haematology Diagnostic Laboratories.
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your account has been registered successfully and you can
                    now sign in using your registered email address and password.
                </p>

                {BuildInfoBox(
                    "Keep your account secure",
                    "Never share your password with another person. If you believe your account may have been compromised, reset your password immediately.")}

                <p style=""margin:20px 0 0 0;"">
                    We look forward to providing you with a clear and convenient
                    way to manage your laboratory information.
                </p>

                <p style=""margin:24px 0 0 0;"">
                    Kind regards,<br />
                    <strong>HemaLab</strong><br />
                    Nelson Mandela Bay Haematology Diagnostic Laboratories
                </p>
            ";

            var message = BuildBrandedEmail(
                "Welcome to HemaLab.",
                "WELCOME TO HEMALAB",
                "Your account is ready",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // STAFF WELCOME EMAIL
        // ============================================================

        public async Task SendStaffWelcomeEmailAsync(
            string email,
            string firstName,
            string lastName,
            string role)
        {
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safeRole = Encode(role);

            var subject =
                $"Welcome to HemaLab — {role} Account";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>{safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your HemaLab account has been created successfully.
                </p>

                {BuildInfoBox(
                    "Account type",
                    $"Your account has been registered as <strong>{safeRole}</strong>.")}

                <p style=""margin:20px 0;"">
                    You may sign in using your registered email address and the
                    password provided by the system administrator.
                </p>

                <p style=""margin:0 0 20px 0;"">
                    For security, please change your temporary password after
                    your first successful sign-in.
                </p>

                <p style=""margin:24px 0 0 0;"">
                    Kind regards,<br />
                    <strong>HemaLab</strong><br />
                    Nelson Mandela Bay Haematology Diagnostic Laboratories
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab staff account has been created.",
                "ACCOUNT CREATED",
                "Welcome to HemaLab",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // PATIENT ACCOUNT CREATED
        // ============================================================

        public async Task SendPatientAccountCreatedEmailAsync(
            string email,
            string firstName,
            string lastName,
            string temporaryPassword)
        {
            var safeEmail = Encode(email);
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safeTemporaryPassword =
                Encode(temporaryPassword);

            var subject =
                "Your HemaLab account has been created";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Hello <strong>{safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    A healthcare provider has created a HemaLab account for you.
                    Your initial login details are provided below.
                </p>

                {BuildCredentialsBox(
                    safeEmail,
                    safeTemporaryPassword)}

                {BuildInfoBox(
                    "First login required",
                    "The temporary password is intended for your first sign-in only. You will be required to create a new password before continuing.")}

                <div style=""margin:22px 0 0 0;"">

                    <p style=""margin:0 0 8px 0;font-weight:700;color:#17202b;"">
                        First login
                    </p>

                    <ol style=""margin:0;padding-left:20px;color:#5f666d;font-size:13px;line-height:1.8;"">
                        <li>Open the HemaLab sign-in page.</li>
                        <li>Enter your email address.</li>
                        <li>Enter the temporary password above.</li>
                        <li>Create a new password when prompted.</li>
                        <li>Sign in again using your new password.</li>
                    </ol>

                </div>

                <p style=""margin:24px 0 0 0;font-size:12px;line-height:1.7;color:#777;"">
                    If you were not expecting this account, please contact the laboratory.
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab account details are ready.",
                "ACCOUNT CREATED",
                "Your HemaLab account is ready",
                content,
                "Please keep your temporary credentials confidential.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // DOCTOR ACCOUNT CREATED
        // ============================================================

        public async Task SendDoctorAccountCreatedEmailAsync(
            string email,
            string firstName,
            string lastName,
            string password,
            string hpcsaNumber)
        {
            var safeEmail = Encode(email);
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safePassword = Encode(password);
            var safeHpcsaNumber = Encode(hpcsaNumber);

            var loginUrl =
                _configuration["AppSettings:BaseUrl"]
                ?? "https://localhost:7021";

            loginUrl =
                loginUrl.TrimEnd('/') +
                "/Account/Login";

            var safeLoginUrl = Encode(loginUrl);

            var subject =
                "Your HemaLab Doctor Account Has Been Created";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>Dr. {safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your doctor account has been created successfully by the
                    Laboratory Manager.
                </p>

                {BuildCredentialsBox(
                    safeEmail,
                    safePassword,
                    safeHpcsaNumber,
                    "HPCSA Number")}

                {BuildInfoBox(
                    "First login required",
                    "For security, you will be required to change the temporary password when you first sign in.")}

                {BuildPrimaryButton(
                    safeLoginUrl,
                    "Sign In to HemaLab")}

                <p style=""margin:24px 0 0 0;"">
                    If you have any questions regarding your account,
                    please contact the Laboratory Manager.
                </p>

                <p style=""margin:24px 0 0 0;"">
                    Kind regards,<br />
                    <strong>HemaLab</strong><br />
                    Nelson Mandela Bay Haematology Diagnostic Laboratories
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab doctor account has been created.",
                "DOCTOR ACCOUNT",
                "Welcome to HemaLab",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // DOCTOR PASSWORD RESET
        // ============================================================

        public async Task SendDoctorPasswordResetEmailAsync(
            string email,
            string firstName,
            string lastName,
            string newPassword)
        {
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safeEmail = Encode(email);
            var safePassword = Encode(newPassword);

            var subject =
                "HemaLab — Password Reset";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>Dr. {safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your HemaLab password has been reset by an authorised
                    system user.
                </p>

                {BuildCredentialsBox(
                    safeEmail,
                    safePassword)}

                {BuildInfoBox(
                    "Action required",
                    "Please change this temporary password when you next sign in.")}

                <p style=""margin:24px 0 0 0;font-size:12px;line-height:1.7;color:#777;"">
                    If you did not expect your password to be reset, please
                    contact the Laboratory Manager immediately.
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab password has been reset.",
                "ACCOUNT SECURITY",
                "Password Reset",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // TECHNICIAN ACCOUNT CREATED
        // ============================================================

        public async Task SendTechnicianAccountCreatedEmailAsync(
            string email,
            string firstName,
            string lastName,
            string password,
            string employeeNumber)
        {
            var safeEmail = Encode(email);
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safePassword = Encode(password);
            var safeEmployeeNumber = Encode(employeeNumber);

            var loginUrl =
                _configuration["AppSettings:BaseUrl"]
                ?? "https://localhost:7021";

            loginUrl =
                loginUrl.TrimEnd('/') +
                "/Account/Login";

            var safeLoginUrl = Encode(loginUrl);

            var subject =
                "Your HemaLab Technician Account Has Been Created";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>{safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your technician account has been created successfully by
                    the Laboratory Manager.
                </p>

                {BuildCredentialsBox(
                    safeEmail,
                    safePassword,
                    safeEmployeeNumber,
                    "Employee Number")}

                {BuildInfoBox(
                    "First login required",
                    "For security, you will be required to change the temporary password when you first sign in.")}

                {BuildPrimaryButton(
                    safeLoginUrl,
                    "Sign In to HemaLab")}

                <p style=""margin:24px 0 0 0;"">
                    If you have any questions regarding your account,
                    please contact the Laboratory Manager.
                </p>

                <p style=""margin:24px 0 0 0;"">
                    Kind regards,<br />
                    <strong>HemaLab</strong><br />
                    Nelson Mandela Bay Haematology Diagnostic Laboratories
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab technician account has been created.",
                "TECHNICIAN ACCOUNT",
                "Welcome to HemaLab",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // TECHNICIAN PASSWORD RESET
        // ============================================================

        public async Task SendTechnicianPasswordResetEmailAsync(
            string email,
            string firstName,
            string lastName,
            string newPassword)
        {
            var safeFirstName = Encode(firstName);
            var safeLastName = Encode(lastName);
            var safeEmail = Encode(email);
            var safePassword = Encode(newPassword);

            var subject =
                "HemaLab — Password Reset";

            var content = $@"
                <p style=""margin:0 0 20px 0;"">
                    Dear <strong>{safeFirstName} {safeLastName}</strong>,
                </p>

                <p style=""margin:0 0 20px 0;"">
                    Your HemaLab password has been reset by an authorised
                    system user.
                </p>

                {BuildCredentialsBox(
                    safeEmail,
                    safePassword)}

                {BuildInfoBox(
                    "Action required",
                    "Please change this temporary password when you next sign in.")}

                <p style=""margin:24px 0 0 0;font-size:12px;line-height:1.7;color:#777;"">
                    If you did not expect your password to be reset, please
                    contact the Laboratory Manager immediately.
                </p>
            ";

            var message = BuildBrandedEmail(
                "Your HemaLab password has been reset.",
                "ACCOUNT SECURITY",
                "Password Reset",
                content,
                "This is an automated message. Please do not reply to this email.");

            await SendEmailAsync(
                email,
                subject,
                message);
        }

        // ============================================================
        // BRANDED EMAIL TEMPLATE
        // ============================================================

        // All outbound messages use the same welcome-email shell, including
        // controller notifications and emails carrying PDF attachments.
        private static string EnsureBrandedEmail(string subject, string contentHtml)
        {
            if (contentHtml.Contains("<!-- HEMALAB-BRANDED-EMAIL -->", StringComparison.Ordinal))
                return contentHtml;

            return BuildBrandedEmail(
                subject,
                "HEMALAB NOTIFICATION",
                subject,
                contentHtml,
                "This is an automated message. Please do not reply to this email.");
        }

        private static string BuildBrandedEmail(
            string preheader,
            string eyebrow,
            string title,
            string contentHtml,
            string footerText)
        {
            var safePreheader = Encode(preheader);
            var safeEyebrow = Encode(eyebrow);
            var safeTitle = Encode(title);
            var safeFooterText = Encode(footerText);

            return $@"
<!DOCTYPE html>
<!-- HEMALAB-BRANDED-EMAIL -->
<html lang=""en"">

<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <meta name=""x-apple-disable-message-reformatting"">

    <title>{safeTitle} | HemaLab</title>

    <style>
        @media only screen and (max-width: 620px) {{
            .email-shell {{
                width: 100% !important;
            }}

            .email-padding {{
                padding-left: 22px !important;
                padding-right: 22px !important;
            }}

            .email-title {{
                font-size: 28px !important;
            }}

            .credential-value {{
                word-break: break-word !important;
            }}

            .mobile-button {{
                width: 100% !important;
            }}
        }}
    </style>

</head>

<body style=""margin:0;padding:0;background:#f4eee5;font-family:Arial,Helvetica,sans-serif;color:#27313b;"">

    <!-- Preheader -->
    <div style=""display:none;max-height:0;overflow:hidden;opacity:0;color:transparent;"">
        {safePreheader}
    </div>

    <table role=""presentation""
           width=""100%""
           cellpadding=""0""
           cellspacing=""0""
           border=""0""
           style=""width:100%;background:#f4eee5;margin:0;padding:0;"">

        <tr>

            <td align=""center""
                style=""padding:34px 14px;"">

                <table role=""presentation""
                       class=""email-shell""
                       width=""600""
                       cellpadding=""0""
                       cellspacing=""0""
                       border=""0""
                       style=""width:600px;max-width:600px;background:#ffffff;border-radius:18px;overflow:hidden;box-shadow:0 12px 35px rgba(23,32,43,0.10);"">

                    <!-- HEADER -->
                    <tr>

                        <td style=""background:#8f1838;padding:26px 34px;"">

                            <table role=""presentation""
                                   width=""100%""
                                   cellpadding=""0""
                                   cellspacing=""0""
                                   border=""0"">

                                <tr>

                                    <td align=""left"">

                                        <table role=""presentation""
                                               cellpadding=""0""
                                               cellspacing=""0""
                                               border=""0"">

                                            <tr>

                                                <td valign=""middle"">

                                                    <div style=""width:40px;height:40px;border-radius:12px;background:#ffffff;display:inline-block;text-align:center;line-height:40px;font-family:Georgia,serif;font-size:21px;font-weight:bold;color:#8f1838;"">
                                                        H
                                                    </div>

                                                </td>

                                                <td style=""padding-left:11px;"">

                                                    <div style=""font-family:Georgia,'Times New Roman',serif;font-size:28px;line-height:1;color:#ffffff;font-weight:bold;"">
                                                        Hema<span style=""color:#f2c6d0;"">Lab</span>
                                                    </div>

                                                    <div style=""margin-top:4px;font-family:Arial,Helvetica,sans-serif;font-size:9px;letter-spacing:1.5px;text-transform:uppercase;color:#f8dde3;"">
                                                        Haematology Laboratory System
                                                    </div>

                                                </td>

                                            </tr>

                                        </table>

                                    </td>

                                </tr>

                            </table>

                        </td>

                    </tr>

                    <!-- ACCENT -->
                    <tr>
                        <td style=""height:4px;background:#70122d;font-size:0;line-height:0;"">
                            &nbsp;
                        </td>
                    </tr>

                    <!-- CONTENT -->
                    <tr>

                        <td class=""email-padding""
                            style=""padding:38px 42px 34px 42px;"">

                            <div style=""font-family:Arial,Helvetica,sans-serif;font-size:10px;line-height:1.4;font-weight:bold;letter-spacing:1.7px;color:#8f1838;text-transform:uppercase;margin-bottom:10px;"">
                                {safeEyebrow}
                            </div>

                            <h1 class=""email-title""
                                style=""margin:0 0 20px 0;font-family:Georgia,'Times New Roman',serif;font-size:34px;line-height:1.12;font-weight:bold;color:#17202b;"">
                                {safeTitle}
                            </h1>

                            <div style=""font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.8;color:#5f666d;"">
                                {contentHtml}
                            </div>

                        </td>

                    </tr>

                    <!-- FOOTER -->
                    <tr>

                        <td class=""email-padding""
                            style=""padding:0 42px 30px 42px;"">

                            <table role=""presentation""
                                   width=""100%""
                                   cellpadding=""0""
                                   cellspacing=""0""
                                   border=""0"">

                                <tr>

                                    <td style=""height:1px;background:#ebe4dc;font-size:0;line-height:0;"">
                                        &nbsp;
                                    </td>

                                </tr>

                                <tr>

                                    <td style=""padding-top:21px;text-align:center;"">

                                        <div style=""font-family:Georgia,'Times New Roman',serif;font-size:18px;line-height:1.3;font-weight:bold;color:#17202b;"">
                                            Nelson Mandela Bay Haematology Diagnostic Laboratories
                                        </div>

                                        <div style=""margin-top:6px;font-family:Arial,Helvetica,sans-serif;font-size:11px;line-height:1.6;color:#858b91;"">
                                            HemaLab laboratory system
                                        </div>

                                        <div style=""margin-top:10px;font-family:Arial,Helvetica,sans-serif;font-size:10px;line-height:1.6;color:#a0a5a9;"">
                                            {safeFooterText}
                                        </div>

                                    </td>

                                </tr>

                            </table>

                        </td>

                    </tr>

                </table>

            </td>

        </tr>

    </table>

</body>
</html>
";
        }

        // ============================================================
        // PRIMARY BUTTON
        // ============================================================

        private static string BuildPrimaryButton(
            string url,
            string text)
        {
            var safeUrl = Encode(url);
            var safeText = Encode(text);

            return $@"
                <table role=""presentation""
                       cellpadding=""0""
                       cellspacing=""0""
                       border=""0""
                       style=""margin:26px 0 28px 0;"">

                    <tr>

                        <td class=""mobile-button""
                            style=""background:#8f1838;border-radius:10px;"">

                            <a href=""{safeUrl}""
                               target=""_blank""
                               style=""display:inline-block;padding:15px 26px;background:#8f1838;border-radius:10px;color:#ffffff;text-decoration:none;font-family:Arial,Helvetica,sans-serif;font-size:13px;font-weight:bold;"">
                                {safeText}
                            </a>

                        </td>

                    </tr>

                </table>
            ";
        }

        // ============================================================
        // INFORMATION BOX
        // ============================================================

        private static string BuildInfoBox(
            string title,
            string message)
        {
            var safeTitle = Encode(title);

            return $@"
                <table role=""presentation""
                       width=""100%""
                       cellpadding=""0""
                       cellspacing=""0""
                       border=""0""
                       style=""margin:24px 0 0 0;background:#f7eef1;border:1px solid #e1c4cd;border-left:4px solid #8f1838;border-radius:10px;"">

                    <tr>

                        <td style=""padding:16px 17px;"">

                            <div style=""font-family:Arial,Helvetica,sans-serif;font-size:12px;line-height:1.5;font-weight:bold;color:#17202b;margin-bottom:4px;"">
                                {safeTitle}
                            </div>

                            <div style=""font-family:Arial,Helvetica,sans-serif;font-size:12px;line-height:1.7;color:#6f767d;"">
                                {message}
                            </div>

                        </td>

                    </tr>

                </table>
            ";
        }

        // ============================================================
        // CREDENTIAL BOX
        // ============================================================

        private static string BuildCredentialsBox(
            string email,
            string password,
            string additionalValue = null,
            string additionalLabel = null)
        {
            string additionalRow = string.Empty;

            if (!string.IsNullOrWhiteSpace(additionalValue) &&
                !string.IsNullOrWhiteSpace(additionalLabel))
            {
                additionalRow = $@"
                    <tr>

                        <td style=""padding:7px 0;font-size:12px;color:#777;"">
                            <strong>{Encode(additionalLabel)}:</strong>
                        </td>

                        <td align=""right""
                            class=""credential-value""
                            style=""padding:7px 0;font-size:12px;color:#17202b;font-weight:bold;"">
                            {Encode(additionalValue)}
                        </td>

                    </tr>
                ";
            }

            return $@"
                <table role=""presentation""
                       width=""100%""
                       cellpadding=""0""
                       cellspacing=""0""
                       border=""0""
                       style=""margin:24px 0;background:#fbf9f6;border:1px solid #e3ddd5;border-radius:12px;"">

                    <tr>

                        <td style=""padding:18px 20px 8px 20px;"">

                            <div style=""font-family:Arial,Helvetica,sans-serif;font-size:11px;line-height:1.4;font-weight:bold;letter-spacing:1px;text-transform:uppercase;color:#8f1838;"">
                                Account Credentials
                            </div>

                        </td>

                    </tr>

                    <tr>

                        <td style=""padding:0 20px 17px 20px;"">

                            <table role=""presentation""
                                   width=""100%""
                                   cellpadding=""0""
                                   cellspacing=""0""
                                   border=""0"">

                                {additionalRow}

                                <tr>

                                    <td style=""padding:7px 0;font-size:12px;color:#777;"">
                                        <strong>Email:</strong>
                                    </td>

                                    <td align=""right""
                                        class=""credential-value""
                                        style=""padding:7px 0;font-size:12px;color:#17202b;font-weight:bold;"">
                                        {Encode(email)}
                                    </td>

                                </tr>

                                <tr>

                                    <td style=""padding:7px 0;font-size:12px;color:#777;"">
                                        <strong>Temporary Password:</strong>
                                    </td>

                                    <td align=""right""
                                        class=""credential-value""
                                        style=""padding:7px 0;font-size:14px;color:#8f1838;font-weight:bold;letter-spacing:0.3px;"">
                                        {Encode(password)}
                                    </td>

                                </tr>

                            </table>

                        </td>

                    </tr>

                </table>
            ";
        }

        // ============================================================
        // HTML ENCODING
        // ============================================================

        private static string Encode(string value)
        {
            return HtmlEncoder.Default.Encode(
                value ?? string.Empty);
        }
    }
}