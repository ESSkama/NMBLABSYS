namespace NMHL.Models.ViewModels;

// Presentation data only: this does not create or change a database table.
public class PatientResultContextViewModel
{
    public string Age { get; set; } = "Not recorded";
    public DateTime TestDate { get; set; }
    public bool UsesRequestDate { get; set; }
    public DateTime HistoryAsOf { get; set; }
    public string ReferenceRange { get; set; } = "Not recorded";
    public string Units { get; set; } = "";
    public List<string> Conditions { get; set; } = new();
    public List<string> Medications { get; set; } = new();
    public List<string> Allergies { get; set; } = new();
    public List<PatientResultNoteViewModel> Notes { get; set; } = new();
    public static string ListText(IEnumerable<string> items) => items.Any()
        ? string.Join("; ", items) : "None recorded as current";
    public IEnumerable<string> ReportLines()
    {
        yield return "Age: " + Age;
        yield return $"Current medical history • {HistoryAsOf:dd MMM yyyy}";
        yield return "Conditions: " + ListText(Conditions);
        yield return "Medications: " + ListText(Medications);
        yield return "Allergies: " + ListText(Allergies);
        foreach (var group in Notes.GroupBy(n => n.Heading))
        {
            yield return group.Key;
            foreach (var author in group.GroupBy(n => n.Author))
                yield return author.Key + "\n" + string.Join("\n\n", author.Select(n => n.Text).Distinct());
        }
    }
}
public class PatientResultNoteViewModel
{
    public string Heading { get; set; } = "";
    public string Author { get; set; } = "Not recorded";
    public DateTime? RecordedAt { get; set; }
    public string Text { get; set; } = "";
    public string DateLabel => RecordedAt?.ToString("dd MMM yyyy HH:mm") ?? "Date not recorded";
}
