using System.ComponentModel.DataAnnotations;

namespace NMHL.Models
{
    public class Supplier
    {
        //PK
        public int SupplierId { get; set; }


        //Properties
        [MaxLength(50)]
        public string SupplierName { get; set; }
        public string ContactPerson { get; set; }
        public string Email { get; set; }
        public bool IsActive { get; set; } = true;


        //Navigation Properties
        public ICollection<Consumable> Consumables { get; set; }
        public ICollection<Order> Orders { get; set; }
    }
}
