using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Order
    {
        //PK
        public int OrderId { get; set; }


        //FK
        public int SupplierId { get; set; }
        public Supplier Supplier { get; set; }


        //Properties
        [MaxLength(20)]
        public string OrderNumber { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime? DateCompleted { get; set; }
        public OrderStatus OrderStatus { get; set; }
        public string CancelReason { get; set; }
        public DateTime DateCancelled { get; set; }


        //Navigation Properties
        public ICollection<OrderConsumable> OrderConsumables { get; set; }
    }

   
}
