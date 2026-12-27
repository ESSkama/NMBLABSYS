using NMHL.Models;
using System.ComponentModel.DataAnnotations;

namespace NMHL.Models.ViewModels
{
    // ============================================
    // MANAGER DASHBOARD
    // ============================================
    public class ManagerDashboardViewModel
    {

        public string ManagerName { get; set; }
        public string FirstName { get; set; }
        public List<LowStockItem> LowStockItems { get; set; }
        public List<ActiveOrder> ActiveOrders { get; set; }
        public List<SupplierInfo> KeySuppliers { get; set; }
        public List<TechnicianAssignment> TechnicianAssignments { get; set; }

        //Profile
        public string Email { get; set; }
        public string PhoneNumber { get; set; }
        public bool PhoneNumberConfirmed { get; set; }
        public bool EmailConfirmed { get; set; }
        public DateTime? LastLoginDate { get; set; }
        public int AccessFailedCount { get; set; }
        public bool TwoFactorEnabled { get; set; }
        // Stats
        public int TotalCategories { get; set; }
        public int TotalTestTypes { get; set; }
        public int TotalConsumables { get; set; }
        public int LowStockCount { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalTechnicians { get; set; }
        public int TotalSuppliers { get; set; }
        public int TotalOrders { get; set; }
        public int PendingOrders { get; set; }
        public int CompletedOrders { get; set; }
        public int TotalConsumableItems { get; set; }
        public int NewOrdersThisMonth { get; set; }
    }

    public class LowStockItem
    {
        public string ConsumableName { get; set; }
        public int Stock { get; set; }
        public int ReorderLevel { get; set; }
        public string Status { get; set; }
        public string StatusClass { get; set; }
        public int ConsumableId { get; set; }        // ✅ ADD THIS
        public int SupplierId { get; set; }          // ✅ ADD THIS
        public string SupplierName { get; set; }     // ✅ ADD THIS
    }

    public class ActiveOrder
    {
        public int OrderId { get; set; }          // ✅ MUST HAVE THIS
        public string OrderNumber { get; set; }
        public string Supplier { get; set; }
        public DateTime Date { get; set; }
        public string Status { get; set; }
        public string StatusClass { get; set; }
    }

    public class SupplierInfo
    {
        public string SupplierName { get; set; }
        public string ContactPerson { get; set; }
        public string Email { get; set; }
        public string ConsumablesSupplied { get; set; }
        public string PendingOrder { get; set; }
    }

    public class TechnicianAssignment
    {
        public string TechnicianName { get; set; }
        public string AssignedTestTypes { get; set; }
    }

    // ============================================
    // STAFF LIST
    // ============================================
    public class StaffListViewModel
    {
        public List<StaffMemberViewModel> Doctors { get; set; }
        public List<StaffMemberViewModel> Technicians { get; set; }
    }

    public class StaffMemberViewModel
    {
        public int Id { get; set; }
        public string FullName { get; set; }
        public string Email { get; set; }
        public string PhoneNumber { get; set; }
        public string Role { get; set; }
        public bool IsActive { get; set; }
        public string Specialization { get; set; }
        public string EmployeeNumber { get; set; }
        public DateTime CreatedDate { get; set; }
    }

    // ============================================
    // REPORTS
    // ============================================
    public class ManagerReportsViewModel
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public DateTime GeneratedOn { get; set; } = DateTime.Now;
        public int TotalTests { get; set; }
        public List<CategoryReportRow> Rows { get; set; } = new List<CategoryReportRow>();
    }

    public class CategoryReportRow
    {
        public string CategoryName { get; set; } = "";
        public int TestCount { get; set; }

        // This holds the specific tests under this category
        public List<TestReportRow> Tests { get; set; } = new List<TestReportRow>();
    }

    // Add this new class right below it
    public class TestReportRow
    {
        public string TestName { get; set; } = "";
        public int TestCount { get; set; }
    }

    // ============================================
    // CONSUMABLES - CRUD
    // ============================================
    public class ConsumableListViewModel
    {
        public int Id { get; set; }
        public string ConsumableName { get; set; }
        public int QuantityOnHand { get; set; }
        public int ReorderLevel { get; set; }
        public string SupplierName { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class CreateConsumableViewModel
    {
        [Required(ErrorMessage = "Consumable name is required")]
        [Display(Name = "Consumable Name")]
        public string ConsumableName { get; set; }

        [Required(ErrorMessage = "Quantity is required")]
        [Range(0, int.MaxValue, ErrorMessage = "Quantity must be a positive number")]
        [Display(Name = "Quantity On Hand")]
        public int QuantityOnHand { get; set; }

        [Required(ErrorMessage = "Reorder level is required")]
        [Range(0, int.MaxValue, ErrorMessage = "Reorder level must be a positive number")]
        [Display(Name = "Reorder Level")]
        public int ReorderLevel { get; set; }

        [Required(ErrorMessage = "Supplier is required")]
        [Display(Name = "Supplier")]
        public int SupplierId { get; set; }
    }

    public class EditConsumableViewModel
    {
        public int ConsumableId { get; set; }

        [Required(ErrorMessage = "Consumable name is required")]
        [Display(Name = "Consumable Name")]
        public string ConsumableName { get; set; }

        [Required(ErrorMessage = "Quantity is required")]
        [Range(0, int.MaxValue, ErrorMessage = "Quantity must be a positive number")]
        [Display(Name = "Quantity On Hand")]
        public int QuantityOnHand { get; set; }

        [Required(ErrorMessage = "Reorder level is required")]
        [Range(0, int.MaxValue, ErrorMessage = "Reorder level must be a positive number")]
        [Display(Name = "Reorder Level")]
        public int ReorderLevel { get; set; }

        [Required(ErrorMessage = "Supplier is required")]
        [Display(Name = "Supplier")]
        public int SupplierId { get; set; }
    }

    // ============================================
    // TEST CATEGORIES - CRUD
    // ============================================
    public class CreateTestCategoryViewModel
    {
        [Required(ErrorMessage = "Category name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "Category name must be between 2 and 50 characters.")]
        [Display(Name = "Category Name")]
        public string CategoryName { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(250, MinimumLength = 2,
            ErrorMessage = "Description must be between 2 and 250 characters.")]
        [Display(Name = "Description")]
        public string Description { get; set; }
    }

    public class EditTestCategoryViewModel
    {
        public int TestCategoryId { get; set; }

        [Required(ErrorMessage = "Category name is required.")]
        [StringLength(50, MinimumLength = 2,
            ErrorMessage = "Category name must be between 2 and 50 characters.")]
        [Display(Name = "Category Name")]
        public string CategoryName { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(250, MinimumLength = 2,
            ErrorMessage = "Description must be between 2 and 250 characters.")]
        [Display(Name = "Description")]
        public string Description { get; set; }
    }
    // ============================================
    // TEST TYPES - CRUD
    // ============================================
    // ============================================
    // TEST TYPES - CRUD
    // ============================================
    public class CreateTestTypeViewModel
    {
        [Required(ErrorMessage = "Test name is required")]
        [Display(Name = "Test Name")]
        public string TestName { get; set; }

        [Required(ErrorMessage = "Category is required")]
        [Display(Name = "Category")]
        public int TestCategoryId { get; set; }

        [Required(ErrorMessage = "Sample Type is required")]
        [Display(Name = "Sample Type")]
        public int SampleTypeId { get; set; }

        [Required(ErrorMessage = "Unit of measurement is required")]
        [Display(Name = "Unit of Measurement")]
        public string UnitsOfMeasurement { get; set; }

        [Required(ErrorMessage = "Normal range minimum is required")]
        [Display(Name = "Normal Range Min")]
        public decimal NormalRangeMin { get; set; }

        [Required(ErrorMessage = "Normal range maximum is required")]
        [Display(Name = "Normal Range Max")]
        public decimal NormalRangeMax { get; set; }

        [Required(ErrorMessage = "Turnaround time is required")]
        [Display(Name = "Turnaround Time (minutes)")]
        public int TurnAroundTime { get; set; }

        // ✅ REPLACE THIS: Old property
        // [Display(Name = "Consumables")]
        // public List<int> SelectedConsumableIds { get; set; } = new List<int>();

        // ✅ WITH THIS: New property for consumables with quantities
        [Display(Name = "Consumables")]
        public List<ConsumableQuantityViewModel> ConsumableQuantities { get; set; } = new List<ConsumableQuantityViewModel>();

        [Display(Name = "Technicians")]
        public List<int> SelectedTechnicianIds { get; set; } = new List<int>();
    }

    // ✅ ADD THIS NEW CLASS at the bottom of the file (or in a separate file)
    public class ConsumableQuantityViewModel
    {
        public int ConsumableId { get; set; }
        public string? ConsumableName { get; set; }  // ✅ Make it nullable with ?
        public int Quantity { get; set; } = 1;
        public bool IsSelected { get; set; } = false;
    }

    public class EditTestTypeViewModel
    {
        public int TestTypeId { get; set; }

        [Required(ErrorMessage = "Test name is required")]
        [Display(Name = "Test Name")]
        public string TestName { get; set; }

        [Required(ErrorMessage = "Category is required")]
        [Display(Name = "Category")]
        public int TestCategoryId { get; set; }

        [Required(ErrorMessage = "Sample Type is required")]
        [Display(Name = "Sample Type")]
        public int SampleTypeId { get; set; }

        [Required(ErrorMessage = "Unit of measurement is required")]
        [Display(Name = "Unit of Measurement")]
        public string UnitsOfMeasurement { get; set; }

        [Required(ErrorMessage = "Normal range minimum is required")]
        [Display(Name = "Normal Range Min")]
        public decimal NormalRangeMin { get; set; }

        [Required(ErrorMessage = "Normal range maximum is required")]
        [Display(Name = "Normal Range Max")]
        public decimal NormalRangeMax { get; set; }

        [Required(ErrorMessage = "Turnaround time is required")]
        [Display(Name = "Turnaround Time (minutes)")]
        public int TurnAroundTime { get; set; }

        [Display(Name = "Consumables")]
        public List<ConsumableQuantityViewModel> ConsumableQuantities { get; set; } = new List<ConsumableQuantityViewModel>();

        [Display(Name = "Technicians")]
        public List<int> SelectedTechnicianIds { get; set; } = new List<int>();
    }

    // ============================================
    // SUPPLIERS - CRUD
    // ============================================
    public class CreateSupplierViewModel
    {
        [Required(ErrorMessage = "Supplier name is required")]
        [Display(Name = "Supplier Name")]
        public string SupplierName { get; set; }

        [Required(ErrorMessage = "Contact person is required")]
        [Display(Name = "Contact Person")]
        public string ContactPerson { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }
    }

    public class EditSupplierViewModel
    {
        public int SupplierId { get; set; }

        [Required(ErrorMessage = "Supplier name is required")]
        [Display(Name = "Supplier Name")]
        public string SupplierName { get; set; }

        [Required(ErrorMessage = "Contact person is required")]
        [Display(Name = "Contact Person")]
        public string ContactPerson { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }
    }

    // ============================================
    // MANAGE DOCTORS - CRUD
    // ============================================
    public class EditDoctorViewModel
    {
        public int DoctorId { get; set; }

        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Contact number is required")]
        [Display(Name = "Contact Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Contact number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Contact number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "HPCSA number is required")]
        [Display(Name = "HPCSA Number")]
        public string HPCSANumber { get; set; }


    }

    // ============================================
    // MANAGE TECHNICIANS
    // ============================================
    public class TechnicianListViewModel
    {
        public int Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string FullName { get; set; }
        public string IDNumber { get; set; }
        public string EmployeeNumber { get; set; }
        public string Email { get; set; }
        public string PhoneNumber { get; set; }
        public bool IsActive { get; set; }
        public List<string> TestTypes { get; set; }
    }

    public class EditTechnicianViewModel
    {
        public int TechnicianId { get; set; }

        [Required(ErrorMessage = "First name is required")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Contact number is required")]
        [Display(Name = "Contact Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Contact number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Contact number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "ID number is required")]
        [Display(Name = "SA ID Number")]
        public string IDNumber { get; set; }

        [Required(ErrorMessage = "Employee number is required")]
        [Display(Name = "Employee Number")]
        public string EmployeeNumber { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; }

        [Display(Name = "Test Types")]
        public List<int> SelectedTestTypeIds { get; set; }
    }
    // ============================================
    // ORDERS - ViewModels
    // ============================================

    public class OrderListViewModel
    {
        public int OrderId { get; set; }
        public string OrderNumber { get; set; }
        public string SupplierName { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime? DateCompleted { get; set; }
        public string OrderStatus { get; set; }
        public string StatusClass { get; set; }
        public int TotalItems { get; set; }
        public List<OrderItemViewModel> Items { get; set; }
    }

    public class OrderItemViewModel
    {
        public int ConsumableId { get; set; }        // ✅ ADD THIS
        public string ConsumableName { get; set; }
        public int QuantityOrdered { get; set; }
        public string ItemStatus { get; set; }
        public DateTime? DateReceived { get; set; }
        public DateTime? DateCancelled { get; set; }
        public string CancelReason { get; set; }
    }

    public class CreateOrderViewModel
    {
        [Required(ErrorMessage = "Supplier is required")]
        [Display(Name = "Supplier")]
        public int SupplierId { get; set; }

        [Display(Name = "Order Items")]
        public List<OrderItemCreateViewModel> Items { get; set; }
    }

    public class OrderItemCreateViewModel
    {
        [Required(ErrorMessage = "Consumable is required")]
        [Display(Name = "Consumable")]
        public int ConsumableId { get; set; }

        [Required(ErrorMessage = "Quantity is required")]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1")]
        [Display(Name = "Quantity")]
        public int Quantity { get; set; }
    }
    // ============================================
    // ADJUST STOCK
    // ============================================
    public class AdjustStockViewModel
    {
        public int ConsumableId { get; set; }
        public string ConsumableName { get; set; }
        public int CurrentStock { get; set; }
        public int ReorderLevel { get; set; }
        public string SupplierName { get; set; }

        [Display(Name = "Increase Quantity")]
        public int IncreaseQuantity { get; set; }

        [Display(Name = "Decrease Quantity")]
        public int DecreaseQuantity { get; set; }

        [Display(Name = "Set to Specific Value")]
        public int SetQuantity { get; set; }
    }
    // ============================================
    // MANAGER PROFILE
    // ============================================
    public class ManagerProfileViewModel
    {
        [Required(ErrorMessage = "Name is required.")]
        [StringLength(100)]
        [Display(Name = "Name")]
        public string FirstName { get; set; } = "";

        [Required(ErrorMessage = "Surname is required.")]
        [StringLength(100)]
        [Display(Name = "Surname")]
        public string LastName { get; set; } = "";

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [Display(Name = "Email Address")]
        public string Email { get; set; }

        [Display(Name = "Username")]
        public string UserName { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [Display(Name = "Phone Number")]
        [StringLength(10, MinimumLength = 10, ErrorMessage = "Phone number must be exactly 10 digits")]
        [RegularExpression(@"^0[0-9]{9}$", ErrorMessage = "Phone number must start with 0 and contain exactly 10 digits")]
        public string PhoneNumber { get; set; }

        [Display(Name = "Email Confirmed")]
        public bool IsEmailConfirmed { get; set; }
    }
}