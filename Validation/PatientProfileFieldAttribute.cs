using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NMHL.Validation;

[AttributeUsage(AttributeTargets.Property)]
public sealed class PatientProfileFieldAttribute : ValidationAttribute, IClientModelValidator
{
    public string Kind { get; }
    public PatientProfileFieldAttribute(string kind) { Kind = kind; }
    public override bool IsValid(object? value)
    {
        if (value == null || string.IsNullOrWhiteSpace(value.ToString())) return true;
        var text = value.ToString()!;
        return Kind switch
        {
            "name" => Regex.IsMatch(text.Trim(), @"^[\p{L}][\p{L}\p{M} '\u2019\-]*$"),
            "clinician" => Regex.IsMatch(text.Trim(), @"^[\p{L}][\p{L}\p{M} .'\u2019\-]*$"),
            "street" => Regex.IsMatch(text, @"[\p{L}0-9]") && !Regex.IsMatch(text, @"\p{Cc}"),
            _ => false
        };
    }
    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes.TryAdd("data-val-patientprofile", FormatErrorMessage(context.ModelMetadata.GetDisplayName()));
        context.Attributes.TryAdd("data-val-patientprofile-kind", Kind);
    }
}
