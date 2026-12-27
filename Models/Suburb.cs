namespace NMHL.Models
{
    public class Suburb
    {
        public int SuburbId { get; set; }
        public string SuburbName { get; set; }
        public string PostalCode { get; set; }
        public ICollection<SuburbPostalCode> PostalCodes { get; set; } = new List<SuburbPostalCode>();
        public int CityId { get; set; }
        public City City { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string CreatedBy { get; set; }
        public DateTime? UpdatedDate { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
