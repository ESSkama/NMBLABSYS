namespace NMHL.Models
{
    public class TechnicianTestType
    {
        /*Because Technicians and TestTypes have a many-to-many relationship, we need to create a join table to represent the relationship between them (having just a attribute will not suffice). This join table will have FK(s) referencing both the Technician and TestType tables, allowing us to associate multiple technicians with multiple test types whilst keeping record and not overwriting the allocation everytime.

        We will be using composite key for this join table, which will be a combination of the TechnicianId and TestTypeId. This will ensure that each technician can only be assigned to a specific test type once, preventing duplicate assignments.*/

        //FK(s)
        public int TechnicianId { get; set; }
        public Technician Technician { get; set; }
        public int TestTypeId { get; set; }
        public TestType TestType { get; set; }


        //Properties
        public DateTime AssignedDate { get; set; } = DateTime.Now;
    }
}
