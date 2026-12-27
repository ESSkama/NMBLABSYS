using System.ComponentModel.DataAnnotations;
namespace NMHL.Models.ViewModels
{
    public class CityViewModel
    {
        public int CityId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Select a province.")]
        [Display(Name = "Province")]
        public int ProvinceId { get; set; }

        [Required(ErrorMessage = "City or town name is required")]
        [MaxLength(100)]
        [Display(Name = "City / Town")]
        [NMHL.Validation.AdminField("place", ErrorMessage = "Use letters, spaces, apostrophes, hyphens or brackets for the city name. The first letter must be uppercase.")]
        public string CityName { get; set; } = string.Empty;
    }
}
