using System.ComponentModel.DataAnnotations;
namespace NMHL.Models
{
    // The existing Suburb.PostalCode remains the primary street code.
    public class SuburbPostalCode
    {
        public int SuburbPostalCodeId { get; set; }
        public int SuburbId { get; set; }
        public Suburb Suburb { get; set; } = null!;
        [Required, MaxLength(4), RegularExpression(@"^[0-9]{4}$")]
        public string Code { get; set; } = "";
        [Required, MaxLength(6)]
        public string Kind { get; set; } = "Street"; // Street or Box
    }
}
