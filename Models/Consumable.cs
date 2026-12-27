using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Consumable
    {
        //PK
        public int ConsumableId { get; set; }

        //FK
        public int SupplierId { get; set; }
        public Supplier Supplier { get; set; }

        //Properties
        [MaxLength(50)]
        public string ConsumableName { get; set; }
        public int ReorderLevel { get; set; }
        public int QuantityOnHand { get; set; }
        public bool IsActive { get; set; } = true;


        //Navigation Properties
        public ICollection<TestTypeConsumable> TestTypeConsumables { get; set; }
        public ICollection<OrderConsumable> OrderConsumables { get; set; }
    }
}
