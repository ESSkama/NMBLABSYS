namespace NMHL.Models
{
    public class TestReview
    {
        //PK
        public int TestReviewId { get; set; }

        //FK(s)
        public int TestRequestDetailId { get; set; }
        public TestRequestDetail TestRequestDetail { get; set; }
        public int ReviewerTechnicianId { get; set; }
        public Technician ReviewerTechnician { get; set; }

        //Properties
        public string ReviewNotes { get; set; }
        public DateTime ReviewDate { get; set; }
    }
}
