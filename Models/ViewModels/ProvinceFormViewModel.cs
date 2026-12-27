using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    public class ProvinceFormViewModel
    {
        public int ProvinceId { get; set; }

        [Required(ErrorMessage = "Province name is required.")]
        [StringLength(100)]
        [RegularExpression(@"^[A-Za-zÀ-ÖØ-öø-ÿ]+(?:[ '\-][A-Za-zÀ-ÖØ-öø-ÿ]+)*$", ErrorMessage = "Use letters, spaces, apostrophes or hyphens for the province name.")]
        [Display(Name = "Province name")]
        [NMHL.Validation.AdminField("capital", ErrorMessage = "The first letter of the province name must be uppercase.")]
        public string ProvinceName { get; set; } = "";

        [Required(ErrorMessage = "Province code is required.")]
        [RegularExpression(@"^[A-Za-z]{2,5}$", ErrorMessage = "Use two to five letters for the province code, for example EC or KZN.")]
        [Display(Name = "Province code")]
        public string ProvinceCode { get; set; } = "";
    }
}
