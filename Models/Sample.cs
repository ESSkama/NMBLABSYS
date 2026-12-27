using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Sample
    {
        //PK
        public int SampleId { get; set; }

        //FK(s)
        public int? TechnicianId { get; set; }
        public Technician? Technician { get; set; }
        public int TestRequestId { get; set; }
        public TestRequest TestRequest { get; set; }

        // Each newly-created sample is linked to the specific requested test
        // that requires it. Nullable keeps older records compatible.
        public int? TestRequestDetailId { get; set; }
        public TestRequestDetail? TestRequestDetail { get; set; }

        public int SampleTypeId { get; set; }
        public SampleType SampleType { get; set; }

        //Properties 
        [MaxLength(13)]
        public string SampleBarcode { get; set; }
        public DateTime? DateReceived { get; set; }
    }
}
