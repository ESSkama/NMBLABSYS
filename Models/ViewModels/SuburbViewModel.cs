using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    public class SuburbViewModel
    {
        public int SuburbId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Please select a province")]
        [Display(Name = "Province")]
        public int ProvinceId { get; set; }

        [Required(ErrorMessage = "Enter at least one postal code")]
        [MaxLength(500)]
        [Display(Name = "Postal codes")]
        [RegularExpression(@"^\s*[0-9]{4}(?:[\s,;]+[0-9]{4})*\s*$",
            ErrorMessage = "Enter four-digit postal codes, separated by commas or new lines.")]
        public string PostalCodesText { get; set; } = "";

        [Required(ErrorMessage = "Suburb name is required")]
        [Display(Name = "Suburb Name")]
        [MaxLength(50)]
        [NMHL.Validation.AdminField("name", ErrorMessage = "Suburb names must contain letters; numbers and common punctuation are allowed. The first letter must be uppercase.")]
        public string SuburbName { get; set; }

        // Compatibility with the existing database's single-code column.
        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string PostalCode { get; set; } = "";

        [Range(1, int.MaxValue, ErrorMessage = "Please select a city or town")]
        [Display(Name = "City / Town")]
        public int CityId { get; set; }

        [Display(Name = "Is Active")]
        public bool IsActive { get; set; } = true;

        public string CityName { get; set; }
        public string ProvinceName { get; set; }
        public string Status => IsActive ? "Active" : "Inactive";
        public string StatusColor => IsActive ? "success" : "secondary";

        public List<string> PostalCodes { get; set; } = new();
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string AllPostalCodes => string.Join(", ", new[] { PostalCode }.Concat(PostalCodes)
            .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().OrderBy(c => c));


        public int PatientCount { get; set; }

        // Audit trail for soft delete / restore
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
    }
}