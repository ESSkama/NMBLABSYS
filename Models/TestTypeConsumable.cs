namespace NMHL.Models
{
    public class TestTypeConsumable
    {
        //PK
        public int TestTypeConsumableId { get; set; }


        //FK(s)
        public int TestTypeId { get; set; }
        public TestType TestType { get; set; }
        public int ConsumableId { get; set; }
        public int Quantity { get; set; } = 1;
        public Consumable Consumable { get; set; }

    }
}
