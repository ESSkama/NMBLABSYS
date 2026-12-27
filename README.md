# NMB-HLabSys: Haematology Laboratory Test Request Management System

A web-based system for managing haematology test requests, from the doctor’s order through sample processing and verification to the patient’s results.

Built by a group of four for **ONP400 (Applied Project: Software Development)** at Nelson Mandela University. The laboratory in the project scenario, Nelson Mandela Bay Haematology Diagnostic Laboratories, currently relies on paper forms and e-mail. The project aligns with **UN SDG 3: Good Health and Well-Being**.

## My contribution: Doctor subsystem

I was responsible for the Doctor subsystem.

- **Patient records:** register and edit patients, and regenerate a temporary password before first login.
- **Clinical history:** capture and maintain conditions, allergies and medication, including deactivating, reactivating, discontinuing and restarting entries.
- **Test requests:** create requests with urgency, clinical notes, test types and sample barcodes.
- **Tracking:** follow request statuses and cancel eligible requests.
- **Results:** review results with abnormal values highlighted, download PDFs, release results to patients and request a follow-up meeting.
- **Alerts:** see recent abnormal results for tests you ordered.
- **Consent:** ask patients for access to previous results and protected records.
- **Reports:** generate a PDF of submitted test requests for a date range.

## The rest of the system

| Role | Main responsibilities |
| --- | --- |
| Laboratory Manager | Test catalogue, staff, consumables, suppliers, stock orders and reports |
| Lab Technician | Sample receipt, test processing, result capture, two-step verification, dashboard and reports |
| Patient | Registration, medical history, results, trend graphs, consent and reports |
| Admin | Categorised lists of conditions, allergies and medication |

## Tech stack

- ASP.NET Core MVC (.NET 8) with Razor views
- Entity Framework Core 8 and SQL Server
- ASP.NET Core Identity with role-based access control
- QuestPDF for PDF reports
- MailKit for e-mail

## Getting started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server (Express, Developer or LocalDB)

### Setup

1. Clone the repository.

   ```bash
   git clone https://github.com/ESSkama/NMBLABSYS.git
   cd NMBLABSYS
   ```

2. Store your local settings with user secrets, so they stay out of Git.

   ```bash
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=HemaLab;Trusted_Connection=True;MultipleActiveResultSets=true"
   dotnet user-secrets set "EmailSettings:UseRealEmail" "false"
   ```

3. Create the database.

   ```bash
   dotnet tool restore
   dotnet ef database update
   ```

4. To create demo accounts, set `Development__SeedDemoAccounts` to `true` in `Properties/launchSettings.json`.

5. Run the application and open `https://localhost:7021`.

   ```bash
   dotnet run --launch-profile https
   ```

### Demo accounts (local development only)

| Role | E-mail | Password |
| --- | --- | --- |
| Admin | admin@hemalab.com | Admin@123 |
| Manager | manager@hemalab.com | Manager@123 |
| Doctor | doctor@hemalab.com | Doctor@123 |

Patients can register themselves, and the manager can create technician & doctor accounts.

### Sending real e-mail

Set `EmailSettings:UseRealEmail` to `true`, then supply `SmtpServer`, `SmtpPort`, `SenderEmail` and `SenderPassword` through user secrets.

## Disclaimer

This is an academic project and is not intended for clinical use. Do not enter real patient information.
