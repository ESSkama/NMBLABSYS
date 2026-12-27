using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
namespace NMHL.Validation;
public static class MedicationChoices
{
    public static readonly string[] Frequencies = { "Once daily", "Twice daily", "Three times daily", "Four times daily", "Every 4 hours", "Every 6 hours", "Every 8 hours", "As needed", "Weekly", "Monthly" };
    public static readonly string[] Timings = { "With meals", "Before meals", "After meals", "On empty stomach", "Morning", "Evening", "Before bed", "Morning & evening", "As needed", "Any time" };
}
[AttributeUsage(AttributeTargets.Property)]
public sealed class MedicalHistoryFieldAttribute : ValidationAttribute, IClientModelValidator
{
    public string Kind { get; }
    public MedicalHistoryFieldAttribute(string kind) { Kind = kind; }
    private const string Units = @"(?:mcg|mg|g|µg|μg|ug|ml|l|%|units?|tablets?|capsules?|drops?|puffs?|inhalers?|suppositor(?:y|ies)|injections?|cream|ointment|syrup|liquid)";
    public override bool IsValid(object? value)
    {
        if (value == null || string.IsNullOrEmpty(value.ToString())) return true;
        var text = value.ToString()!.Trim();
        return Kind switch
        {
            "dose" => Regex.IsMatch(text, @"^[0-9]+(?:[.,][0-9]+)?\s*" + Units
                + @"(?:\s*/\s*(?:[0-9]+(?:[.,][0-9]+)?\s*)?" + Units
                + @")?(?:\s+(?:Tablet|Capsule|Liquid|Syrup|Injection|Cream|Ointment|Drops|Inhaler|Suppository))?$", RegexOptions.IgnoreCase)
                && Regex.Matches(text, @"[0-9]+(?:[.,][0-9]+)?").Cast<Match>().All(m =>
                    decimal.TryParse(m.Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var number) && number > 0),
            "frequency" => MedicationChoices.Frequencies.Contains(text, StringComparer.OrdinalIgnoreCase),
            "timing" => MedicationChoices.Timings.Contains(text, StringComparer.OrdinalIgnoreCase),
            _ => false
        };
    }
    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes.TryAdd("data-val-medicalhistory", FormatErrorMessage(context.ModelMetadata.GetDisplayName()));
        context.Attributes.TryAdd("data-val-medicalhistory-kind", Kind);
    }
}
