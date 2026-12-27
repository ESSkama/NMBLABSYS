using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NMHL.Validation;

// Validates input format; it does not validate clinical suitability or geographical accuracy.
[AttributeUsage(AttributeTargets.Property)]
public sealed class AdminFieldAttribute : ValidationAttribute, IClientModelValidator
{
    public string Kind { get; }
    public AdminFieldAttribute(string kind) { Kind = kind; }
    public override bool IsValid(object? value)
    {
        if (value == null || string.IsNullOrWhiteSpace(value.ToString())) return true; // Required owns mandatory fields.
        var text = value.ToString()!.Trim();
        if (Kind is "name" or "place" or "text" or "capital")
        {
            var firstLetter = Regex.Match(text, @"\p{L}");
            if (!firstLetter.Success || !Regex.IsMatch(firstLetter.Value, @"^[\p{Lu}\p{Lt}]$")) return false;
        }
        return Kind switch
        {
            "text" or "capital" => true,
            "place" => Regex.IsMatch(text, @"^(?=.*[\p{L}])[\p{L}\p{M} .,'’()\-]+$"),
            "name" => Regex.IsMatch(text, @"^(?=.*[\p{L}])[\p{L}\p{M}0-9 .,'’()/&+%\-]+$"),
            "strength" => Regex.IsMatch(text, @"^[0-9]+(?:[.,][0-9]+)?\s*(?:micrograms?|milligrams?|mcg|ug|µg|μg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|%)(?:\s*/\s*(?:[0-9]+(?:[.,][0-9]+)?\s*)?(?:micrograms?|milligrams?|mcg|ug|µg|μg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|tablet|capsule|dose|patch|actuation))?(?:\s*\+\s*[0-9]+(?:[.,][0-9]+)?\s*(?:micrograms?|milligrams?|mcg|ug|µg|μg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|%)(?:\s*/\s*(?:[0-9]+(?:[.,][0-9]+)?\s*)?(?:micrograms?|milligrams?|mcg|ug|µg|μg|ng|mg|kg|g|mmol|mol|mEq|IU|units?|U|mL|L|tablet|capsule|dose|patch|actuation))?)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                && Regex.Matches(text, @"[0-9]+(?:[.,][0-9]+)?").Cast<Match>()
                    .All(m => decimal.TryParse(m.Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var amount) && amount > 0),
            "form" => Forms.Contains(text, StringComparer.OrdinalIgnoreCase),
            "frequency" => Frequencies.Contains(text, StringComparer.OrdinalIgnoreCase),
            "timing" => Timings.Contains(text, StringComparer.OrdinalIgnoreCase),
            _ => false
        };
    }
    private static readonly string[] Forms = { "Tablet", "Capsule", "Liquid", "Syrup", "Injection", "Cream", "Ointment", "Drops", "Inhaler", "Suppository" };
    private static readonly string[] Frequencies = { "Once daily", "Twice daily", "Three times daily", "Four times daily", "Every 4 hours", "Every 6 hours", "Every 8 hours", "As needed", "Weekly", "Monthly", "As prescribed" };
    private static readonly string[] Timings = { "With meals", "Before meals", "After meals", "On empty stomach", "Morning", "Evening", "Before bed", "Morning & evening", "As needed", "Any time", "As prescribed" };
    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes.TryAdd("data-val-adminfield", FormatErrorMessage(context.ModelMetadata.GetDisplayName()));
        context.Attributes.TryAdd("data-val-adminfield-kind", Kind);
    }
}
