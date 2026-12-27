using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;

namespace NMHL.Services;

public static class PatientResultContextBuilder
{
    public static async Task<Dictionary<int, PatientResultContextViewModel>> BuildAsync(
        ApplicationDbContext db, int patientId, IEnumerable<int> detailIds)
    {
        var ids = detailIds.Distinct().ToArray();
        var result = new Dictionary<int, PatientResultContextViewModel>();
        if (ids.Length == 0) return result;
        // Repeat the per-test access guard here: callers cannot obtain context for hidden results.
        var details = await db.TestRequestDetails.AsNoTracking()
            .Where(d => ids.Contains(d.TestRequestDetailId) && d.TestRequest.PatientId == patientId
                && d.ReleasedToPatient && d.TestRequestDetailStatus == TestRequestDetailStatus.Completed
                && d.VerificationStatus == VerificationStatus.Verified
                && d.ResultValue != null && d.ResultValue.Trim() != "")
            .Include(d => d.TestRequest).ThenInclude(r => r.Patient)
            .Include(d => d.TestRequest).ThenInclude(r => r.Doctor)
            .Include(d => d.TestType).Include(d => d.Technician)
            .Include(d => d.VerifiedByTechnician).ToListAsync();
        if (details.Count == 0) return result;
        var today = PatientDateClock.Today;
        // Catalogue deactivation must not erase existing patient medical associations.
        var conditions = await db.PatientConditions.AsNoTracking()
            .Where(c => c.PatientId == patientId && c.IsActive)
            .OrderBy(c => c.Condition.ConditionName).Select(c => c.Condition.ConditionName).ToListAsync();
        var allergies = await db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.IsActive)
            .OrderBy(a => a.Allergy.AllergyName).Select(a => a.Allergy.AllergyName).ToListAsync();
        var medications = await db.PatientMedications.AsNoTracking()
            .Where(m => m.PatientId == patientId && m.IsActive && m.StartDate < today.AddDays(1)
                && (!m.EndDate.HasValue || m.EndDate >= today))
            .OrderBy(m => m.Medication.MedicationName)
            .Select(m => new { m.Medication.MedicationName, m.Dosage, m.Frequency }).ToListAsync();
        var eligibleIds = details.Select(d => d.TestRequestDetailId).ToArray();
        var history = await db.TestResultHistoryEntries.AsNoTracking()
            .Where(h => eligibleIds.Contains(h.TestRequestDetailId)
                && h.Action == "Verified")
            .OrderBy(h => h.OccurredAt).ThenBy(h => h.TestResultHistoryEntryId).ToListAsync();
        foreach (var detail in details)
        {
            var date = detail.TestCompletionDate ?? detail.TestRequest.RequestDate;
            var context = new PatientResultContextViewModel
            {
                TestDate = date,
                UsesRequestDate = !detail.TestCompletionDate.HasValue,
                Age = AgeAt(detail.TestRequest.Patient.DOB, DateOnly.FromDateTime(today)),
                HistoryAsOf = today,
                Conditions = conditions,
                Allergies = allergies,
                Medications = medications.Select(m => string.Join(" · ",
                    new[] { m.MedicationName, m.Dosage, m.Frequency }.Where(v => !string.IsNullOrWhiteSpace(v)))).ToList(),
                ReferenceRange = string.IsNullOrWhiteSpace(detail.ReferenceRange) ? "Not recorded" : detail.ReferenceRange,
                Units = detail.TestType.UnitsOfMeasurement ?? ""
            };
            var doctor = detail.TestRequest.Doctor == null ? "Not recorded"
                : "Dr " + detail.TestRequest.Doctor.FirstName + " " + detail.TestRequest.Doctor.LastName;
            var technician = detail.Technician == null ? "Not recorded"
                : detail.Technician.FirstName + " " + detail.Technician.LastName;
            // Show the latest result note once, attributed to its actual author.
            Add(context, "Technician notes", technician, detail.TestCompletionDate,
                string.IsNullOrWhiteSpace(detail.ResultNotes) ? "No notes recorded." : detail.ResultNotes);

            // ReviewNotes holds a return reason and is cleared on verification.
            // The verifying technician's actual note is saved as ActionNotes on the Verified event.
            var verification = history.LastOrDefault(h => h.TestRequestDetailId == detail.TestRequestDetailId
                && detail.VerifiedByTechnician != null
                && h.ActorUserId == detail.VerifiedByTechnician.IdentityUserId
                && h.NewResultValue == detail.ResultValue
                && (!detail.VerificationDateTime.HasValue || h.OccurredAt >= detail.VerificationDateTime.Value)
                && (!detail.PatientReleaseDate.HasValue || h.OccurredAt <= detail.PatientReleaseDate.Value));
            if (detail.VerifiedByTechnician != null)
            {
                var note = verification?.ActionNotes;
                // This is an automatic audit message, not a clinical comment.
                if (string.IsNullOrWhiteSpace(note) || note.Trim() == "Result independently verified.")
                    note = "No notes recorded.";
                Add(context, "Technician notes",
                    detail.VerifiedByTechnician.FirstName + " " + detail.VerifiedByTechnician.LastName,
                    verification?.OccurredAt, note);
            }
            Add(context, "Doctor notes", doctor, detail.TestRequest.RequestDate, detail.TestRequest.ClinicalNotes);
            Add(context, "Doctor notes", doctor, detail.PatientReleaseDate, detail.PatientReleaseNote);
            if (!context.Notes.Any(n => n.Heading == "Doctor notes"))
                Add(context, "Doctor notes", doctor, null, "No notes recorded.");
            result.Add(detail.TestRequestDetailId, context);
        }
        return result;
    }
    private static void Add(PatientResultContextViewModel context, string heading, string? author, DateTime? date, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        // Do not repeat identical notes by the same author.
        if (context.Notes.Any(n => n.Heading == heading && n.Author == author && n.Text == text.Trim())) return;
        context.Notes.Add(new PatientResultNoteViewModel
        {
            Heading = heading,
            Author = string.IsNullOrWhiteSpace(author) ? "Not recorded" : author,
            RecordedAt = date,
            Text = text.Trim()
        });
    }
    public static string AgeAt(DateOnly dob, DateOnly date)
    {
        if (dob == default || dob > date) return "Not recorded";
        var years = date.Year - dob.Year;
        if (dob.AddYears(years) > date) years--;
        if (years > 0) return years + (years == 1 ? " year" : " years");
        var months = (date.Year - dob.Year) * 12 + date.Month - dob.Month;
        if (dob.AddMonths(months) > date) months--;
        return months > 0 ? months + (months == 1 ? " month" : " months")
            : (date.DayNumber - dob.DayNumber) + " days";
    }
}
