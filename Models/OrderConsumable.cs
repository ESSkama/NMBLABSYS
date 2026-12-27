namespace NMHL.Models
{
    public class OrderConsumable
    {
        //PK
        public int OrderConsumableId { get; set; }


        //FK(s)
        public int OrderId { get; set; }
        public Order Order { get; set; }
        public int ConsumableId { get; set; }
        public Consumable Consumable { get; set; }


        //Properties
        public int QuantityOrdered { get; set; }
        public ItemStatus ItemStatus { get; set; }
        public DateTime? DateReceived { get; set; }
        public string? CancelReason { get; set; }
        public DateTime? DateCancelled { get; set; }
    }

   
}
