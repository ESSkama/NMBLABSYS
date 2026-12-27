using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Models;
using NMHL.Models.ViewModels;
using NMHL.Services;
using QuestPDF.Fluent;
using static NMHL.Models.ViewModels.ManagerDashboardViewModel;

namespace NMHL.Controllers
{
    [Authorize(Policy = "ManagerOnly")]
    public class ManagerController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ManagerController> _logger;
        private readonly IEmailService _emailService;

        public ManagerController(
            UserManager<IdentityUser> userManager,
            ApplicationDbContext context,
            ILogger<ManagerController> logger,
            IEmailService emailService)
        {
            _userManager = userManager;
            _context = context;
            _logger = logger;
            _emailService = emailService;
        }

        // ============================================
        // DASHBOARD
        // ============================================
        // ============================================
        // DASHBOARD
        // ============================================
        public async Task<IActionResult> Dashboard()
        {
            var today = DateTime.Now;
            var startOfMonth = new DateTime(today.Year, today.Month, 1);

            // 👇 FETCH THE FIRST NAME FROM CLAIMS 👇
            var user = await _userManager.GetUserAsync(User);
            var claims = await _userManager.GetClaimsAsync(user);
            var firstNameClaim = claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.GivenName)?.Value;
            // 👆 END FETCH 👆

            // Get low stock items
            var lowStockItems = await _context.Consumables
                .Include(c => c.Supplier)
                .Where(c => c.QuantityOnHand <= c.ReorderLevel)
                .Select(c => new LowStockItem
                {
                    ConsumableName = c.ConsumableName,
                    Stock = c.QuantityOnHand,
                    ReorderLevel = c.ReorderLevel,
                    Status = c.QuantityOnHand == 0 ? "Out of Stock" :
                            c.QuantityOnHand < c.ReorderLevel * 0.5 ? "Critical" :
                            "Low Stock",
                    StatusClass = c.QuantityOnHand == 0 ? "danger" :
                                 c.QuantityOnHand < c.ReorderLevel * 0.5 ? "danger" :
                                 "warning",
                    ConsumableId = c.ConsumableId,
                    SupplierId = c.SupplierId,
                    SupplierName = c.Supplier.SupplierName
                })
                .ToListAsync();

            // Get active orders
            var activeOrders = await _context.Orders
                .Where(o => o.OrderStatus != OrderStatus.Complete &&
                           o.OrderStatus != OrderStatus.Cancelled)
                .OrderByDescending(o => o.DateCreated)
                .Select(o => new ActiveOrder
                {
                    OrderId = o.OrderId,
                    OrderNumber = o.OrderNumber,
                    Supplier = o.Supplier.SupplierName,
                    Date = o.DateCreated,
                    Status = o.OrderStatus.ToString(),
                    StatusClass = GetOrderStatusClass(o.OrderStatus)
                })
                .Take(5)
                .ToListAsync();

            // Get key suppliers
            var keySuppliers = await _context.Suppliers
                .Select(s => new SupplierInfo
                {
                    SupplierName = s.SupplierName,
                    ContactPerson = s.ContactPerson,
                    Email = s.Email,
                    ConsumablesSupplied = string.Join(", ", s.Consumables.Select(c => c.ConsumableName).Take(3)),
                    PendingOrder = s.Orders.Any(o => o.OrderStatus == OrderStatus.Ordered)
                        ? "Yes"
                        : s.Orders.Any(o => o.OrderStatus == OrderStatus.PartiallyComplete)
                            ? "Partial"
                            : "None"
                })
                .Take(5)
                .ToListAsync();

            // Get technician assignments
            var technicianAssignments = await _context.Technicians
                .Where(t => t.IsActive)
                .Select(t => new TechnicianAssignment
                {
                    TechnicianName = $"{t.FirstName} {t.LastName}",
                    AssignedTestTypes = string.Join(", ", t.TechnicianTestTypes.Select(tt => tt.TestType.TestName).Take(3))
                })
                .ToListAsync();

            var model = new ManagerDashboardViewModel
            {
                ManagerName = User.Identity.Name,

                // 👇 PASS THE NAME TO THE VIEW 👇
                FirstName = string.IsNullOrEmpty(firstNameClaim) ? "Laboratory Manager" : firstNameClaim,

                LowStockItems = lowStockItems,
                ActiveOrders = activeOrders,
                KeySuppliers = keySuppliers,
                TechnicianAssignments = technicianAssignments,

                // Stats
                TotalCategories = await _context.TestCategories.CountAsync(),
                TotalTestTypes = await _context.TestTypes.CountAsync(),
                TotalConsumables = await _context.Consumables.CountAsync(),
                LowStockCount = await _context.Consumables.CountAsync(c => c.QuantityOnHand <= c.ReorderLevel),
                TotalDoctors = await _context.Doctors.CountAsync(),
                TotalTechnicians = await _context.Technicians.CountAsync(),
                TotalSuppliers = await _context.Suppliers.CountAsync(),
                TotalOrders = await _context.Orders.CountAsync(),
                PendingOrders = await _context.Orders.CountAsync(o =>
                    o.OrderStatus == OrderStatus.Ordered ||
                    o.OrderStatus == OrderStatus.PartiallyComplete),
                CompletedOrders = await _context.Orders.CountAsync(o => o.OrderStatus == OrderStatus.Complete),
                TotalConsumableItems = await _context.Consumables.CountAsync(),
                NewOrdersThisMonth = await _context.Orders.CountAsync(o => o.DateCreated >= startOfMonth)
            };

            return View(model);
        }
        // ============================================
        // PROFILE - Manager's Own Profile
        // ============================================
        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var claims = await _userManager.GetClaimsAsync(user);
            var model = new ManagerProfileViewModel
            {
                FirstName = claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.GivenName)?.Value ?? "",
                LastName = claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.Surname)?.Value ?? "",
                Email = user.Email,
                UserName = user.UserName,
                PhoneNumber = user.PhoneNumber,
                IsEmailConfirmed = user.EmailConfirmed
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(ManagerProfileViewModel model)
        {
            ModelState.Remove("UserName");
            ModelState.Remove("IsEmailConfirmed");
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            model.FirstName = model.FirstName.Trim();
            model.LastName = model.LastName.Trim();
            model.Email = model.Email.Trim();
            model.PhoneNumber = model.PhoneNumber.Trim();

            var emailOwner = await _userManager.FindByEmailAsync(model.Email);
            if (emailOwner != null && emailOwner.Id != user.Id)
            {
                ModelState.AddModelError("Email", "This email is already taken.");
                return View(model);
            }

            // Save First Name and Surname to Claims
            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var givenType = System.Security.Claims.ClaimTypes.GivenName;
                var surnameType = System.Security.Claims.ClaimTypes.Surname;
                var nameClaims = await _context.UserClaims.Where(c => c.UserId == user.Id
                    && (c.ClaimType == givenType || c.ClaimType == surnameType)).ToListAsync();

                foreach (var item in new[] { (Type: givenType, Value: model.FirstName), (Type: surnameType, Value: model.LastName) })
                {
                    var matches = nameClaims.Where(c => c.ClaimType == item.Type).ToList();
                    if (matches.Count == 0)
                        _context.UserClaims.Add(new IdentityUserClaim<string> { UserId = user.Id, ClaimType = item.Type, ClaimValue = item.Value });
                    else
                    {
                        matches[0].ClaimValue = item.Value;
                        _context.UserClaims.RemoveRange(matches.Skip(1));
                    }
                }

                user.Email = model.Email;
                user.UserName = model.Email;
                user.PhoneNumber = model.PhoneNumber;

                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    foreach (var error in result.Errors) ModelState.AddModelError("", error.Description);
                    return View(model);
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Unable to save manager profile for {UserId}", user.Id);
                ModelState.AddModelError("", "Your profile could not be saved. Please try again.");
                return View(model);
            }

            // Refresh the user's sign-in so the new claims are loaded immediately
            var signInManager = HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();
            await signInManager.RefreshSignInAsync(user);

            TempData["SuccessMessage"] = "Profile updated successfully!";
            return RedirectToAction(nameof(Profile));
        }
        // ============================================
        // STAFF LIST
        // ============================================
        public async Task<IActionResult> StaffList()
        {
            var staff = new StaffListViewModel
            {
                Doctors = await _context.Doctors
                    .Select(d => new StaffMemberViewModel
                    {
                        Id = d.DoctorId,
                        FullName = $"{d.FirstName} {d.LastName}",
                        Email = d.Email,
                        PhoneNumber = d.PhoneNumber,
                        Role = "Doctor",
                        IsActive = d.IsActive,

                        CreatedDate = d.CreatedDate
                    })
                    .OrderBy(d => d.FullName)
                    .ToListAsync(),

                Technicians = await _context.Technicians
                    .Select(t => new StaffMemberViewModel
                    {
                        Id = t.TechnicianId,
                        FullName = $"{t.FirstName} {t.LastName}",
                        Email = t.Email,
                        PhoneNumber = t.ContactNumber,
                        Role = "Technician",
                        IsActive = t.IsActive,
                        EmployeeNumber = t.EmployeeNumber,
                        CreatedDate = t.CreatedDate
                    })
                    .OrderBy(t => t.FullName)
                    .ToListAsync()
            };

            return View(staff);
        }

        // ============================================
        // TEST CATEGORIES - List all
        // ============================================
        public async Task<IActionResult> TestCategories()
        {
            var categories = await _context.TestCategories
                .Include(c => c.TestTypes)
                .OrderBy(c => c.CategoryName)
                .ToListAsync();

            ViewBag.ExistingCategoryNames = categories
                .Select(c => c.CategoryName.ToLower())
                .ToList();

            return View(categories);
        }

        // ============================================
        // TEST CATEGORIES - CRUD
        // ============================================

        // GET: Create new category
        [HttpGet]
        public IActionResult CreateTestCategory()
        {
            return View();
        }
        // POST: Create new category
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTestCategory(CreateTestCategoryViewModel model)
        {
            model.CategoryName = model.CategoryName?.Trim();
            model.Description = model.Description?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(TestCategories));
            }

            // Duplicate Category Name check
            var existingName = await _context.TestCategories
                .FirstOrDefaultAsync(c => c.CategoryName.ToLower() == model.CategoryName.ToLower());

            if (existingName != null)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = $"A category named '{model.CategoryName}' already exists";
                return RedirectToAction(nameof(TestCategories));
            }

            // Duplicate Description check
            var existingDesc = await _context.TestCategories
                .FirstOrDefaultAsync(c => c.Description.ToLower() == model.Description.ToLower());

            if (existingDesc != null)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = "This description already exists";
                return RedirectToAction(nameof(TestCategories));
            }

            var category = new TestCategory
            {
                CategoryName = model.CategoryName,
                Description = model.Description,
                IsActive = true
            };

            _context.TestCategories.Add(category);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Category '{model.CategoryName}' created successfully!";
            return RedirectToAction(nameof(TestCategories));
        }

        // GET: Edit category
        [HttpGet]
        public async Task<IActionResult> EditTestCategory(int id)
        {
            var category = await _context.TestCategories.FindAsync(id);
            if (category == null)
            {
                return NotFound();
            }

            var model = new EditTestCategoryViewModel
            {
                TestCategoryId = category.TestCategoryId,
                CategoryName = category.CategoryName,
                Description = category.Description
            };

            return View(model);
        }

        // POST: Edit category
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditTestCategory(int id, EditTestCategoryViewModel model)
        {
            model.CategoryName = model.CategoryName?.Trim();
            model.Description = model.Description?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(TestCategories));
            }

            var category = await _context.TestCategories.FindAsync(id);
            if (category == null)
            {
                TempData["ErrorMessage"] = "Category not found.";
                return RedirectToAction(nameof(TestCategories));
            }

            // Duplicate Category Name check (exclude current record)
            var existingName = await _context.TestCategories
                .FirstOrDefaultAsync(c => c.CategoryName.ToLower() == model.CategoryName.ToLower()
                                       && c.TestCategoryId != id);

            if (existingName != null)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = $"A category named '{model.CategoryName}' already exists";
                return RedirectToAction(nameof(TestCategories));
            }

            // Duplicate Description check (exclude current record)
            var existingDesc = await _context.TestCategories
                .FirstOrDefaultAsync(c => c.Description.ToLower() == model.Description.ToLower()
                                       && c.TestCategoryId != id);

            if (existingDesc != null)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = "This description already exists";
                return RedirectToAction(nameof(TestCategories));
            }

            category.CategoryName = model.CategoryName;
            category.Description = model.Description;

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Category '{model.CategoryName}' updated successfully!";
            return RedirectToAction(nameof(TestCategories));
        }
        // ============================================
        // TEST CATEGORIES - Toggle Status (Soft Delete)
        // ============================================
        // POST: Toggle category status (Activate/Deactivate)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleTestCategoryStatus(int id)
        {
            var category = await _context.TestCategories.FindAsync(id);
            if (category == null)
            {
                return NotFound();
            }

            category.IsActive = !category.IsActive;
            await _context.SaveChangesAsync();

            // Silent — no toast for activate/deactivate
            return RedirectToAction(nameof(TestCategories));
        }

        // ============================================
        // TEST TYPES - List all with includes
        // ============================================
        public async Task<IActionResult> TestTypes(int? categoryId)
        {
            // ✅ ADD THIS LINE TO LOAD ViewBags
            LoadViewBags();

            var query = _context.TestTypes
                .Include(t => t.TestCategory)
                .Include(t => t.SampleType)
                .Include(t => t.TestTypeConsumables)
                    .ThenInclude(tc => tc.Consumable)
                .Include(t => t.TechnicianTestTypes)
                    .ThenInclude(tt => tt.Technician)
                .AsQueryable();

            if (categoryId.HasValue)
            {
                query = query.Where(t => t.TestCategoryId == categoryId.Value);
                var category = await _context.TestCategories.FindAsync(categoryId.Value);
                ViewBag.CategoryName = category?.CategoryName;
            }

            var testTypes = await query
                .OrderBy(t => t.TestName)
                .ToListAsync();

            return View(testTypes);
        }
        // ============================================
        // GET TEST TYPES BY CATEGORY (for Modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetTestTypesByCategory(int categoryId)
        {
            var testTypes = await _context.TestTypes
                .Where(t => t.TestCategoryId == categoryId)
                .Select(t => new
                {
                    t.TestTypeId,
                    t.TestName,
                    SampleType = t.SampleType != null ? t.SampleType.SampleTypeName : "N/A",
                    Unit = t.UnitsOfMeasurement ?? "N/A",  // ✅ FIXED: Use UnitsOfMeasurement
                    TurnaroundTime = t.TurnAroundTime.ToString() + " min",  // ✅ FIXED: Add "min"
                    IsActive = t.IsActive
                })
                .OrderBy(t => t.TestName)
                .ToListAsync();

            return Json(testTypes);
        }
        // ============================================
        // GET TECHNICIANS BY TEST TYPE (for Modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetTechniciansByTestType(int testId)
        {
            try
            {
                var technicians = await _context.TechnicianTestTypes
                    .Where(tt => tt.TestTypeId == testId)
                    .Include(tt => tt.Technician)
                    .Select(tt => new
                    {
                        technicianName = tt.Technician.FirstName + " " + tt.Technician.LastName,
                        firstName = tt.Technician.FirstName,
                        lastName = tt.Technician.LastName,
                        isActive = tt.Technician.IsActive
                    })
                    .ToListAsync();

                return Ok(technicians);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error getting technicians for test type {testId}: {ex.Message}");
                return StatusCode(500, new { error = "An error occurred while loading technicians." });
            }
        }
        // ============================================
        // TEST TYPES - CRUD
        // ============================================

        // GET: Create new test type
        [HttpGet]
        public IActionResult CreateTestType()
        {
            LoadViewBags();
            return View();
        }
        // POST: Create new test type
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTestType(CreateTestTypeViewModel model)
        {
            ModelState.Remove("ConsumableQuantities");
            ModelState.Remove("SelectedTechnicianIds");

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(TestTypes));
            }

            try
            {
                var existing = await _context.TestTypes
                    .FirstOrDefaultAsync(t => t.TestName.ToLower() == model.TestName.ToLower());

                if (existing != null)
                {
                    TempData["ReopenModal"] = "add";
                    TempData["FormErrors"] = $"A test type named '{model.TestName}' already exists";
                    return RedirectToAction(nameof(TestTypes));
                }

                var testType = new TestType
                {
                    TestName = model.TestName,
                    TestCategoryId = model.TestCategoryId,
                    SampleTypeId = model.SampleTypeId,
                    NormalRangeMin = model.NormalRangeMin,
                    NormalRangeMax = model.NormalRangeMax,
                    UnitsOfMeasurement = model.UnitsOfMeasurement,
                    TurnAroundTime = model.TurnAroundTime,
                    IsActive = true
                };

                _context.TestTypes.Add(testType);
                await _context.SaveChangesAsync();

                // 👇 READ FORM DATA DIRECTLY 👇
                var selectedConsumables = Request.Form["SelectedConsumableIds"].ToList();

                if (selectedConsumables != null && selectedConsumables.Any())
                {
                    foreach (var consumableIdStr in selectedConsumables)
                    {
                        if (int.TryParse(consumableIdStr, out int consumableId))
                        {
                            var qtyStr = Request.Form[$"ConsumableQuantities[{consumableId}]"].ToString();
                            int qty = int.TryParse(qtyStr, out int parsedQty) ? parsedQty : 1;

                            if (qty > 0)
                            {
                                _context.TestTypeConsumables.Add(new TestTypeConsumable
                                {
                                    TestTypeId = testType.TestTypeId,
                                    ConsumableId = consumableId,
                                    Quantity = qty
                                });
                            }
                        }
                    }
                }

                if (model.SelectedTechnicianIds != null && model.SelectedTechnicianIds.Any())
                {
                    foreach (var technicianId in model.SelectedTechnicianIds)
                    {
                        _context.TechnicianTestTypes.Add(new TechnicianTestType
                        {
                            TestTypeId = testType.TestTypeId,
                            TechnicianId = technicianId,
                            AssignedDate = DateTime.Now
                        });
                    }
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Test Type '{model.TestName}' created successfully!";
                return RedirectToAction(nameof(TestTypes));
            }
            catch (Exception ex)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = $"Error: {ex.Message}";
                return RedirectToAction(nameof(TestTypes));
            }
        }

        // GET: Edit test type
        // GET: Edit test type
        [HttpGet]
        public async Task<IActionResult> EditTestType(int id)
        {
            // ✅ FIRST: Load ViewBags
            LoadViewBags();

            var testType = await _context.TestTypes
                .Include(t => t.TestTypeConsumables)
                    .ThenInclude(tc => tc.Consumable)
                .Include(t => t.TechnicianTestTypes)
                .FirstOrDefaultAsync(t => t.TestTypeId == id);

            if (testType == null)
            {
                return NotFound();
            }

            // ✅ NOW ViewBag.Consumables is available
            var allConsumables = ViewBag.Consumables as List<Consumable> ?? new List<Consumable>();
            var existingQuantities = testType.TestTypeConsumables.ToDictionary(tc => tc.ConsumableId, tc => tc.Quantity);

            var model = new EditTestTypeViewModel
            {
                TestTypeId = testType.TestTypeId,
                TestName = testType.TestName,
                TestCategoryId = testType.TestCategoryId,
                SampleTypeId = testType.SampleTypeId,
                NormalRangeMin = testType.NormalRangeMin,
                NormalRangeMax = testType.NormalRangeMax,
                UnitsOfMeasurement = testType.UnitsOfMeasurement,
                TurnAroundTime = testType.TurnAroundTime,
                ConsumableQuantities = allConsumables.Select(c => new ConsumableQuantityViewModel
                {
                    ConsumableId = c.ConsumableId,
                    ConsumableName = c.ConsumableName,
                    Quantity = existingQuantities.ContainsKey(c.ConsumableId) ? existingQuantities[c.ConsumableId] : 1,
                    IsSelected = existingQuantities.ContainsKey(c.ConsumableId) && existingQuantities[c.ConsumableId] > 0
                }).ToList(),
                SelectedTechnicianIds = testType.TechnicianTestTypes.Select(tt => tt.TechnicianId).ToList()
            };

            return View(model);
        }
        // ============================================
        // GET TEST TYPE FOR EDIT — JSON (for modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetTestTypeForEditJson(int id)
        {
            var testType = await _context.TestTypes
                .Include(t => t.TestCategory)
                .Include(t => t.SampleType)
                .Include(t => t.TestTypeConsumables)
                    .ThenInclude(tc => tc.Consumable)
                .Include(t => t.TechnicianTestTypes)
                .FirstOrDefaultAsync(t => t.TestTypeId == id);

            if (testType == null)
            {
                return NotFound();
            }

            var allConsumables = await _context.Consumables
                .OrderBy(c => c.ConsumableName)
                .ToListAsync();

            var existingQuantities = testType.TestTypeConsumables
                .ToDictionary(tc => tc.ConsumableId, tc => tc.Quantity);

            var allTechnicians = await _context.Technicians
                .Where(t => t.IsActive)
                .OrderBy(t => t.FirstName)
                .ToListAsync();

            var selectedTechIds = testType.TechnicianTestTypes
                .Select(tt => tt.TechnicianId)
                .ToList();

            var result = new
            {
                testTypeId = testType.TestTypeId,
                testName = testType.TestName,
                testCategoryId = testType.TestCategoryId,
                sampleTypeId = testType.SampleTypeId,
                unitsOfMeasurement = testType.UnitsOfMeasurement,
                normalRangeMin = testType.NormalRangeMin,
                normalRangeMax = testType.NormalRangeMax,
                turnAroundTime = testType.TurnAroundTime,

                consumables = allConsumables.Select(c => new
                {
                    consumableId = c.ConsumableId,
                    consumableName = c.ConsumableName,
                    isSelected = existingQuantities.ContainsKey(c.ConsumableId),
                    quantity = existingQuantities.ContainsKey(c.ConsumableId)
                        ? existingQuantities[c.ConsumableId]
                        : 1
                }).ToList(),

                technicians = allTechnicians.Select(t => new
                {
                    technicianId = t.TechnicianId,
                    name = t.FirstName + " " + t.LastName,
                    isSelected = selectedTechIds.Contains(t.TechnicianId)
                }).ToList(),

                categories = await _context.TestCategories
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .Select(c => new { value = c.TestCategoryId, text = c.CategoryName })
                    .ToListAsync(),

                sampleTypes = await _context.SampleTypes
                    .Where(s => s.IsActive)
                    .OrderBy(s => s.SampleTypeName)
                    .Select(s => new { value = s.SampleTypeId, text = s.SampleTypeName })
                    .ToListAsync()
            };

            return Json(result);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditTestType(EditTestTypeViewModel model)
        {
            int id = model.TestTypeId;

            // Remove only Technicians from validation
            ModelState.Remove("SelectedTechnicianIds");

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                return RedirectToAction(nameof(TestTypes));
            }

            try
            {
                var testType = await _context.TestTypes
                    .Include(t => t.TestTypeConsumables)
                    .Include(t => t.TechnicianTestTypes)
                    .FirstOrDefaultAsync(t => t.TestTypeId == id);

                if (testType == null) return NotFound();

                // Update basic fields
                testType.TestName = model.TestName;
                testType.TestCategoryId = model.TestCategoryId;
                testType.SampleTypeId = model.SampleTypeId;
                testType.NormalRangeMin = model.NormalRangeMin;
                testType.NormalRangeMax = model.NormalRangeMax;
                testType.UnitsOfMeasurement = model.UnitsOfMeasurement;
                testType.TurnAroundTime = model.TurnAroundTime;

                // 1. Clear old data AND SAVE IMMEDIATELY
                _context.TestTypeConsumables.RemoveRange(testType.TestTypeConsumables);
                _context.TechnicianTestTypes.RemoveRange(testType.TechnicianTestTypes);
                await _context.SaveChangesAsync(); // 👈 PREVENTS EF TRACKING ERRORS

                // 2. Add new Consumables directly from the Model
                if (model.ConsumableQuantities != null && model.ConsumableQuantities.Any())
                {
                    foreach (var item in model.ConsumableQuantities.Where(c => c.IsSelected && c.Quantity > 0))
                    {
                        _context.TestTypeConsumables.Add(new TestTypeConsumable
                        {
                            TestTypeId = testType.TestTypeId,
                            ConsumableId = item.ConsumableId,
                            Quantity = item.Quantity
                        });
                    }
                }

                // 3. Add new Technicians
                if (model.SelectedTechnicianIds != null && model.SelectedTechnicianIds.Any())
                {
                    foreach (var techId in model.SelectedTechnicianIds)
                    {
                        _context.TechnicianTestTypes.Add(new TechnicianTestType
                        {
                            TestTypeId = testType.TestTypeId,
                            TechnicianId = techId,
                            AssignedDate = DateTime.Now
                        });
                    }
                }

                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Test Type '{model.TestName}' updated successfully!";
                return RedirectToAction(nameof(TestTypes));
            }
            catch (Exception ex)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = $"Error: {ex.Message}";
                return RedirectToAction(nameof(TestTypes));
            }
        }
        // ============================================
        // TEST TYPES - Toggle Status (Soft Delete/Restore)
        // ============================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleTestTypeStatus(int id)
        {
            var testType = await _context.TestTypes
                .Include(t => t.TestCategory)
                .FirstOrDefaultAsync(t => t.TestTypeId == id);

            if (testType == null)
            {
                return NotFound();
            }

            // Toggle the IsActive status
            testType.IsActive = !testType.IsActive;
            await _context.SaveChangesAsync();

            var status = testType.IsActive ? "restored" : "deactivated";
            // ✅ Toast Notification
            TempData["SuccessMessage"] = $"Test Type '{testType.TestName}' has been {status} successfully!";

            return RedirectToAction(nameof(TestTypes));
        }
        // ============================================
        // SUPPLIERS - CRUD
        // ============================================

        // GET: List all suppliers
        public async Task<IActionResult> Suppliers()
        {
            var suppliers = await _context.Suppliers
                .Include(s => s.Consumables)
                .OrderBy(s => s.SupplierName)
                .ToListAsync();
            return View(suppliers);
        }

        // GET: Create new supplier
        [HttpGet]
        public IActionResult CreateSupplier()
        {
            return View();
        }

        // POST: Create new supplier
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSupplier(CreateSupplierViewModel model)
        {
            model.SupplierName = model.SupplierName?.Trim();
            model.ContactPerson = model.ContactPerson?.Trim();
            model.Email = model.Email?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(Suppliers));
            }

            var existingName = await _context.Suppliers
                .FirstOrDefaultAsync(s => s.SupplierName.ToLower() == model.SupplierName.ToLower());

            if (existingName != null)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = $"A supplier named '{model.SupplierName}' already exists";
                return RedirectToAction(nameof(Suppliers));
            }

            var existingEmail = await _context.Suppliers
                .FirstOrDefaultAsync(s => s.Email.ToLower() == model.Email.ToLower());

            if (existingEmail != null)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = "This email is already used by another supplier";
                return RedirectToAction(nameof(Suppliers));
            }

            var supplier = new Supplier
            {
                SupplierName = model.SupplierName,
                ContactPerson = model.ContactPerson,
                Email = model.Email,
                IsActive = true
            };

            _context.Suppliers.Add(supplier);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Supplier '{model.SupplierName}' added successfully!";
            return RedirectToAction(nameof(Suppliers));
        }

        // GET: Edit supplier
        [HttpGet]
        public async Task<IActionResult> EditSupplier(int id)
        {
            var supplier = await _context.Suppliers.FindAsync(id);
            if (supplier == null)
            {
                return NotFound();
            }

            var model = new EditSupplierViewModel
            {
                SupplierId = supplier.SupplierId,
                SupplierName = supplier.SupplierName,
                ContactPerson = supplier.ContactPerson,
                Email = supplier.Email
            };

            return View(model);
        }
        // ============================================
        // GET SUPPLIER FOR EDIT — JSON (for modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetSupplierForEditJson(int id)
        {
            var supplier = await _context.Suppliers
                .FirstOrDefaultAsync(s => s.SupplierId == id);

            if (supplier == null)
            {
                return NotFound();
            }

            var result = new
            {
                supplierId = supplier.SupplierId,
                supplierName = supplier.SupplierName,
                contactPerson = supplier.ContactPerson,
                email = supplier.Email
            };

            return Json(result);
        }
        // ============================================
        // GET SUPPLIER CONSUMABLES — JSON (for modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetSupplierConsumablesJson(int id)
        {
            var consumables = await _context.Consumables
                .Where(c => c.SupplierId == id)
                .OrderBy(c => c.ConsumableName)
                .Select(c => c.ConsumableName)
                .ToListAsync();

            return Json(consumables);
        }
        // POST: Edit supplier
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSupplier(EditSupplierViewModel model)
        {
            int id = model.SupplierId;

            model.SupplierName = model.SupplierName?.Trim();
            model.ContactPerson = model.ContactPerson?.Trim();
            model.Email = model.Email?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(Suppliers));
            }

            var supplier = await _context.Suppliers.FindAsync(id);
            if (supplier == null)
            {
                TempData["ErrorMessage"] = "Supplier not found.";
                return RedirectToAction(nameof(Suppliers));
            }

            var existingName = await _context.Suppliers
                .FirstOrDefaultAsync(s => s.SupplierName.ToLower() == model.SupplierName.ToLower() && s.SupplierId != id);

            if (existingName != null)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = $"A supplier named '{model.SupplierName}' already exists";
                return RedirectToAction(nameof(Suppliers));
            }

            var existingEmail = await _context.Suppliers
                .FirstOrDefaultAsync(s => s.Email.ToLower() == model.Email.ToLower() && s.SupplierId != id);

            if (existingEmail != null)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = "This email is already used by another supplier";
                return RedirectToAction(nameof(Suppliers));
            }

            supplier.SupplierName = model.SupplierName;
            supplier.ContactPerson = model.ContactPerson;
            supplier.Email = model.Email;

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Supplier '{model.SupplierName}' updated successfully!";
            return RedirectToAction(nameof(Suppliers));
        }

        // ============================================
        // SUPPLIERS - Toggle Status (Soft Delete / Restore)
        // ============================================
        // POST: Toggle supplier status
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleSupplierStatus(int id)
        {
            var supplier = await _context.Suppliers.FindAsync(id);
            if (supplier == null)
            {
                TempData["ErrorMessage"] = "Supplier not found.";
                return RedirectToAction(nameof(Suppliers));
            }

            supplier.IsActive = !supplier.IsActive;
            await _context.SaveChangesAsync();

            // Silent — no toast for activate/deactivate
            return RedirectToAction(nameof(Suppliers));
        }
        // ============================================
        // REPORTS
        // ============================================
        [HttpGet]
        public IActionResult Reports()
        {
            var model = new ManagerReportsViewModel
            {
                FromDate = DateTime.Now.AddMonths(-1),
                ToDate = DateTime.Now
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reports(DateTime from, DateTime to)
        {
            var model = new ManagerReportsViewModel
            {
                FromDate = from,
                ToDate = to,
                GeneratedOn = DateTime.Now
            };
            // 1. Fetch the raw data from the database for the date range
            var rawTests = await _context.TestRequestDetails
                .Include(d => d.TestType)
                    .ThenInclude(t => t.TestCategory)
                .Where(d =>
                    d.TestCompletionDate != null &&
                    d.TestCompletionDate >= from &&
                    d.TestCompletionDate <= to.AddDays(1) &&
                    d.TestRequestDetailStatus == TestRequestDetailStatus.Completed)
                .ToListAsync();

            // 2. Group by Category, then by Test Name
            model.Rows = rawTests
                .GroupBy(d => d.TestType.TestCategory.CategoryName)
                .Select(categoryGroup => new CategoryReportRow
                {
                    CategoryName = categoryGroup.Key,
                    TestCount = categoryGroup.Count(), // Subtotal for category

                    // Here we group the tests inside the category
                    Tests = categoryGroup
                        .GroupBy(d => d.TestType.TestName)
                        .Select(testGroup => new TestReportRow
                        {
                            TestName = testGroup.Key,
                            TestCount = testGroup.Count()
                        })
                        .OrderBy(t => t.TestName)
                        .ToList()
                })
                .OrderBy(r => r.CategoryName)
                .ToList();

            model.TotalTests = model.Rows.Sum(r => r.TestCount);

            // Generate PDF using QuestPDF (must use await now)
            var pdfBytes = await GenerateReportPdf(model);

            return File(pdfBytes, "application/pdf",
                $"TestsPerformed_{model.FromDate:yyyyMMdd}_{model.ToDate:yyyyMMdd}.pdf");
        }

        private async Task<byte[]> GenerateReportPdf(ManagerReportsViewModel model)
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            const string Crimson = "#a01e2d";
            const string CrimsonDark = "#7a1522";
            const string CrimsonDeep = "#4a0c14";
            const string RoseSoft = "#fbf1ef";
            const string RoseTint = "#f4dfe1";
            const string Paper = "#ffffff"; // 👈 CHANGED TO PURE WHITE
            const string Ink = "#1e293b";
            const string Muted = "#64748b";
            const string Line = "#e2e8f0";
            const string LineStrong = "#cbd5e1";
            const string White = "#ffffff";

            // 1. Fetch the current user's claims to get their name
            var user = await _userManager.GetUserAsync(User);
            var claims = user != null ? await _userManager.GetClaimsAsync(user) : null;
            var firstName = claims?.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.GivenName)?.Value;
            var lastName = claims?.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.Surname)?.Value;
            var managerName = $"{firstName} {lastName}".Trim();

            // Fallback to "Laboratory Manager" if the name isn't found in the profile
            if (string.IsNullOrWhiteSpace(managerName))
            {
                managerName = "Laboratory Manager";
            }

            var document = QuestPDF.Fluent.Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(QuestPDF.Helpers.PageSizes.A4);
                    page.Margin(0);
                    page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink));

                    // ============================================
                    // HEADER
                    // ============================================
                    page.Header().Column(header =>
                    {
                        header.Item().ShowOnce().Column(firstPageHeader =>
                        {
                            // 1. Gray Box with Logo and Address
                            firstPageHeader.Item()
                                .Background("#f8f9fa") // Light gray background
                                .PaddingHorizontal(40)
                                .PaddingVertical(20)
                                .Row(row =>
                                {
                                    // Left Side: Logo (SVG Drop + Text)
                                    row.ConstantItem(160).Column(logo =>
                                    {
                                        // Exact SVG for the HemaLab logo (Blood drop with highlight)
                                        var dropSvg = @"
        <svg viewBox='0 0 24 24' xmlns='http://www.w3.org/2000/svg'>
            <path d='M12 2.69l5.66 5.66a8 8 0 1 1-11.31 0z' fill='#b02a37'/>
            <circle cx='10' cy='15' r='3' fill='#ffffff' opacity='0.9'/>
        </svg>";

                                        logo.Item().PaddingLeft(15).Width(35).Height(35).Svg(dropSvg);

                                        // HemaLab text (ALL RED)
                                        logo.Item().PaddingTop(5).PaddingLeft(15).Text(t =>
                                        {
                                            t.DefaultTextStyle(s => s.FontSize(24).Bold());
                                            t.Span("HemaLab").FontColor(Crimson); // 👈 ALL RED HERE
                                        });

                                        logo.Item().PaddingLeft(15).Text("Science with care").FontSize(10).FontColor(Muted);
                                    });
                                    // Right Side: Address
                                    row.RelativeItem().PaddingTop(5).Column(address =>
                                    {
                                        address.Item().Text("Nelson Mandela Bay Haematology Diagnostic Laboratories").FontSize(11).Bold().FontColor(Ink);
                                        address.Item().PaddingTop(4).Text("18 Marrow Lane, Summerstrand").FontSize(9).FontColor(Muted);
                                        address.Item().Text("Gqeberha, Eastern Cape, 6001, South Africa").FontSize(9).FontColor(Muted);
                                        address.Item().PaddingTop(2).Text("041 000 0000 | support@hemalab.com").FontSize(9).FontColor(Muted);
                                    });
                                });

                            // 2. Crimson Banner with Title
                            firstPageHeader.Item()
                                .Background(Crimson)
                                .PaddingHorizontal(40)
                                .PaddingVertical(12)
                                .Text("Tests Performed Report")
                                .FontSize(20)
                                .Bold()
                                .FontColor(White);

                            // 3. Meta Info (Generated Date & Section)
                            firstPageHeader.Item()
                                .Background(Paper)
                                .PaddingHorizontal(40)
                                .PaddingTop(10)
                                .PaddingBottom(10)
                                .Row(meta =>
                                {
                                    meta.RelativeItem().Text($"Generated: {model.GeneratedOn:dd MMM yyyy HH:mm}").FontSize(9).FontColor(Muted);
                                    meta.ConstantItem(200).AlignRight().Text("LABORATORY MANAGER").FontSize(9).Bold().FontColor(Ink);
                                });

                            // Bottom border line
                            firstPageHeader.Item().LineHorizontal(1).LineColor(LineStrong);
                        });

                        // Header for Page 2 onwards
                        header.Item().SkipOnce().PaddingHorizontal(40).PaddingTop(20).PaddingBottom(10).Row(row =>
                        {
                            row.RelativeItem().Text("Tests Performed Report").FontSize(14).Bold().FontColor(CrimsonDark);
                            row.RelativeItem().AlignRight().Text($"{model.FromDate:dd MMM yyyy} — {model.ToDate:dd MMM yyyy}").FontSize(9).FontColor(Muted);
                        });
                        header.Item().SkipOnce().PaddingHorizontal(40).LineHorizontal(1).LineColor(LineStrong);
                    });

                    // ============================================
                    // CONTENT
                    // ============================================
                    page.Content()
                        .Background(White) // 👈 FORCED PURE WHITE HERE
                        .PaddingHorizontal(40)
                        .PaddingTop(30)
                        .PaddingBottom(20)
                        .Column(col =>
                        {
                            col.Item().ShowOnce().PaddingTop(5);

                            // Summary Cards
                            col.Item().ShowOnce().Row(cards =>
                            {
                                cards.RelativeItem().PaddingRight(6).Background(White).Border(1).BorderColor(Line).Padding(14).Column(card =>
                                {
                                    card.Item().Text("DATE RANGE").FontSize(8).Bold().FontColor(Crimson);
                                    card.Item().PaddingTop(6).Text($"{model.FromDate:dd MMM}").FontSize(14).Bold().FontColor(Ink);
                                    card.Item().Text($"to {model.ToDate:dd MMM yyyy}").FontSize(9).FontColor(Muted);
                                });

                                cards.RelativeItem().PaddingHorizontal(6).Background(White).Border(1).BorderColor(Line).Padding(14).Column(card =>
                                {
                                    card.Item().Text("CATEGORIES").FontSize(8).Bold().FontColor(Crimson);
                                    card.Item().PaddingTop(6).Text(model.Rows.Count.ToString("N0")).FontSize(22).Bold().FontColor(Ink);
                                });

                                cards.RelativeItem().PaddingLeft(6).Background(White).Border(1).BorderColor(Line).Padding(14).Column(card =>
                                {
                                    card.Item().Text("TOTAL TESTS").FontSize(8).Bold().FontColor(Crimson);
                                    card.Item().PaddingTop(6).Text(model.TotalTests.ToString("N0")).FontSize(22).Bold().FontColor(Ink);
                                });
                            });

                            col.Item().ShowOnce().PaddingTop(20);

                            // Section Header
                            col.Item().Row(section =>
                            {
                                section.RelativeItem().Text("Test Categories Breakdown").FontSize(13).Bold().FontColor(CrimsonDark);
                                section.ConstantItem(100).AlignRight().Text($"{model.Rows.Count} categor{(model.Rows.Count == 1 ? "y" : "ies")}").FontSize(9).FontColor(Muted);
                            });

                            col.Item().PaddingTop(8).LineHorizontal(1).LineColor(LineStrong);
                            col.Item().PaddingTop(2);

                            // Table
                            if (model.Rows == null || !model.Rows.Any())
                            {
                                col.Item().PaddingTop(30).Padding(30).Background(White).Border(1).BorderColor(Line).AlignCenter().Column(empty =>
                                {
                                    empty.Item().AlignCenter().Text("No records found").FontSize(13).Bold().FontColor(Ink);
                                    empty.Item().PaddingTop(4).AlignCenter().Text("There are no completed tests for the selected date range.").FontSize(10).FontColor(Muted);
                                });
                            }
                            else
                            {
                                col.Item().PaddingTop(8).Table(table =>
                                {
                                    table.ColumnsDefinition(c =>
                                    {
                                        c.RelativeColumn(5);
                                        c.RelativeColumn(3);
                                    });

                                    table.Header(h =>
                                    {
                                        // 👈 CHANGED TABLE HEADERS TO GRAY INSTEAD OF RED
                                        h.Cell().Background("#f0f0f0").BorderBottom(2).BorderColor(Crimson).Padding(10).Text("CATEGORY / TEST NAME").FontSize(9).Bold().FontColor(CrimsonDark);
                                        h.Cell().Background("#f0f0f0").BorderBottom(2).BorderColor(Crimson).Padding(10).AlignRight().Text("TEST COUNT").FontSize(9).Bold().FontColor(CrimsonDark);
                                    });

                                    foreach (var category in model.Rows)
                                    {
                                        // 👈 REMOVED RED TINT FROM CATEGORY ROWS
                                        table.Cell().Background(White).BorderBottom(1).BorderColor(Line).BorderTop(1).BorderColor(LineStrong).Padding(8).Text(category.CategoryName).FontSize(11).Bold().FontColor(CrimsonDark);
                                        table.Cell().Background(White).BorderBottom(1).BorderColor(Line).BorderTop(1).BorderColor(LineStrong).Padding(8).AlignRight().Text("").FontSize(11).Bold();

                                        if (category.Tests != null && category.Tests.Any())
                                        {
                                            foreach (var test in category.Tests)
                                            {
                                                table.Cell().Background(White).BorderBottom(1).BorderColor(Line).PaddingVertical(6).PaddingLeft(25).Text($"- {test.TestName}").FontSize(10).FontColor(Ink);
                                                table.Cell().Background(White).BorderBottom(1).BorderColor(Line).Padding(6).AlignRight().Text(test.TestCount.ToString("N0")).FontSize(10).FontColor(Ink);
                                            }
                                        }

                                        // 👈 REMOVED RED TINT FROM SUBTOTALS
                                        table.Cell().Background(White).BorderBottom(1).BorderColor(LineStrong).Padding(8).AlignRight().Text($"Subtotal for {category.CategoryName}:").FontSize(9).Italic().FontColor(Muted);
                                        table.Cell().Background(White).BorderBottom(1).BorderColor(LineStrong).Padding(8).AlignRight().Text(category.TestCount.ToString("N0")).FontSize(10).Bold().FontColor(Ink);
                                    }

                                    // Grand Total Row (kept gray, not red)
                                    table.Cell().Background("#f0f0f0").BorderTop(2).BorderColor(Crimson).Padding(10).Text("TOTAL TESTS PERFORMED").FontSize(10).Bold().FontColor(CrimsonDark);
                                    table.Cell().Background("#f0f0f0").BorderTop(2).BorderColor(Crimson).Padding(10).AlignRight().Text(model.TotalTests.ToString("N0")).FontSize(10).Bold().FontColor(CrimsonDark);
                                });
                            }

                            // ---------- AUTHORISATION ----------
                            col.Item().PaddingTop(25);

                            col.Item().PreventPageBreak().Column(auth =>
                            {
                                auth.Item().Text("Authorised by").FontSize(8).Bold().FontColor(Muted);
                                auth.Item().PaddingTop(2).Text(managerName).FontSize(11).Bold().FontColor(Ink);
                                auth.Item().PaddingTop(2).Text($"Signed on {model.GeneratedOn:dd MMMM yyyy}").FontSize(9).FontColor(Muted);
                            });
                        });

                    // ============================================
                    // FOOTER
                    // ============================================
                    page.Footer().Column(footer =>
                    {
                        footer.Item().PaddingHorizontal(40).LineHorizontal(1).LineColor(Line);

                        footer.Item().PaddingHorizontal(40).PaddingTop(8).PaddingBottom(10).Row(row =>
                        {
                            row.RelativeItem().Column(left =>
                            {
                                left.Item().Text("NMB Haematology Laboratory").FontSize(8).Bold().FontColor(Ink);
                                left.Item().Text("HemaLab · Science with care").FontSize(7).FontColor(Muted);
                            });

                            row.ConstantItem(160).AlignRight().Text(t =>
                            {
                                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Muted));
                                t.Span("Page ");
                                t.CurrentPageNumber();
                                t.Span(" of ");
                                t.TotalPages();
                            });
                        });
                    });
                });
            });

            return document.GeneratePdf();
        }
        // ============================================
        // SAMPLE TYPES - CRUD
        // ============================================

        // GET: List all sample types
        public async Task<IActionResult> SampleTypes()
        {
            var sampleTypes = await _context.SampleTypes
                .OrderBy(s => s.SampleTypeName)
                .ToListAsync();
            return View(sampleTypes);
        }
        // ============================================
        // GET TEST TYPES BY SAMPLE TYPE (for Modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetTestTypesBySampleType(int sampleTypeId)
        {
            var testTypes = await _context.TestTypes
                .Where(t => t.SampleTypeId == sampleTypeId)
                .Select(t => new
                {
                    testTypeId = t.TestTypeId,
                    testName = t.TestName,
                    categoryName = t.TestCategory != null ? t.TestCategory.CategoryName : "Uncategorized",
                    isActive = t.IsActive
                })
                .OrderBy(t => t.testName)
                .ToListAsync();

            return Json(testTypes);
        }
        // POST: Create sample type
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSampleType(string SampleTypeName)
        {
            SampleTypeName = SampleTypeName?.Trim();

            if (string.IsNullOrWhiteSpace(SampleTypeName))
            {
                TempData["ErrorMessage"] = "Sample type name is required";
                return RedirectToAction(nameof(SampleTypes));
            }

            var existing = await _context.SampleTypes
                .FirstOrDefaultAsync(s => s.SampleTypeName.ToLower() == SampleTypeName.ToLower());

            if (existing != null)
            {
                TempData["ErrorMessage"] = $"A sample type named '{SampleTypeName}' already exists";
                return RedirectToAction(nameof(SampleTypes));
            }

            var sampleType = new SampleType
            {
                SampleTypeName = SampleTypeName,
                IsActive = true
            };

            _context.SampleTypes.Add(sampleType);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Sample type '{SampleTypeName}' added successfully!";
            return RedirectToAction(nameof(SampleTypes));
        }

        // POST: Edit sample type
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSampleType(int id, string SampleTypeName)
        {
            SampleTypeName = SampleTypeName?.Trim();

            if (string.IsNullOrWhiteSpace(SampleTypeName))
            {
                TempData["ErrorMessage"] = "Sample type name is required";
                return RedirectToAction(nameof(SampleTypes));
            }

            var sampleType = await _context.SampleTypes.FindAsync(id);
            if (sampleType == null)
            {
                TempData["ErrorMessage"] = "Sample type not found.";
                return RedirectToAction(nameof(SampleTypes));
            }

            var existing = await _context.SampleTypes
                .FirstOrDefaultAsync(s => s.SampleTypeName.ToLower() == SampleTypeName.ToLower() && s.SampleTypeId != id);

            if (existing != null)
            {
                TempData["ErrorMessage"] = $"A sample type named '{SampleTypeName}' already exists";
                return RedirectToAction(nameof(SampleTypes));
            }

            sampleType.SampleTypeName = SampleTypeName;
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Sample type '{SampleTypeName}' updated successfully!";
            return RedirectToAction(nameof(SampleTypes));
        }

        // POST: Toggle sample type status (Deactivate/Activate)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleSampleTypeStatus(int id)
        {
            var sampleType = await _context.SampleTypes.FindAsync(id);
            if (sampleType == null)
            {
                TempData["ErrorMessage"] = "Sample type not found.";
                return RedirectToAction(nameof(SampleTypes));
            }

            sampleType.IsActive = !sampleType.IsActive;
            await _context.SaveChangesAsync();

            var status = sampleType.IsActive ? "activated" : "deactivated";
            TempData["SuccessMessage"] = $"Sample type '{sampleType.SampleTypeName}' has been {status} successfully!";
            return RedirectToAction(nameof(SampleTypes));
        }

        // ============================================
        // CONSUMABLES - CRUD
        // ============================================
                public async Task<IActionResult> Consumables()
        {
            var consumables = await _context.Consumables
                .Include(c => c.Supplier)
                .Select(c => new ConsumableListViewModel
                {
                    Id = c.ConsumableId,
                    ConsumableName = c.ConsumableName,
                    QuantityOnHand = c.QuantityOnHand,
                    ReorderLevel = c.ReorderLevel,
                    SupplierName = c.Supplier.SupplierName,
                    IsActive = c.IsActive
                })
                .OrderBy(c => c.ConsumableName)
                .ToListAsync();

            // Supplier list for the modal dropdown (still List<Supplier> — the view handles it)
            ViewBag.Suppliers = await _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .ToListAsync();

            // Existing names for the duplicate check
            ViewBag.ExistingConsumableNames = consumables
                .Select(c => c.ConsumableName.ToLower())
                .ToList();

            return View(consumables);
        }
        [HttpGet]
        public IActionResult CreateConsumable()
        {
            ViewBag.Suppliers = _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .Select(s => new SelectListItem
                {
                    Value = s.SupplierId.ToString(),
                    Text = s.SupplierName
                })
                .ToList();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateConsumable(CreateConsumableViewModel model)
        {
            model.ConsumableName = model.ConsumableName?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(Consumables));
            }

            var existing = await _context.Consumables
                .FirstOrDefaultAsync(c => c.ConsumableName.ToLower() == model.ConsumableName.ToLower());

            if (existing != null)
            {
                TempData["ReopenModal"] = "add";
                TempData["FormErrors"] = $"A consumable named '{model.ConsumableName}' already exists";
                return RedirectToAction(nameof(Consumables));
            }

            var consumable = new Consumable
            {
                ConsumableName = model.ConsumableName,
                QuantityOnHand = model.QuantityOnHand,
                ReorderLevel = model.ReorderLevel,
                SupplierId = model.SupplierId,
                IsActive = true
            };

            _context.Consumables.Add(consumable);
            await _context.SaveChangesAsync();

            _logger.LogInformation($"Consumable '{model.ConsumableName}' added by Manager: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Consumable '{model.ConsumableName}' added successfully!";
            return RedirectToAction(nameof(Consumables));
        }

        [HttpGet]
        public async Task<IActionResult> EditConsumable(int id)
        {
            var consumable = await _context.Consumables.FindAsync(id);
            if (consumable == null)
            {
                return NotFound();
            }

            var model = new EditConsumableViewModel
            {
                ConsumableId = consumable.ConsumableId,
                ConsumableName = consumable.ConsumableName,
                QuantityOnHand = consumable.QuantityOnHand,
                ReorderLevel = consumable.ReorderLevel,
                SupplierId = consumable.SupplierId
            };

            // ✅ FIX: Create SelectList with the selected supplier pre-selected
            ViewBag.Suppliers = _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .Select(s => new SelectListItem
                {
                    Value = s.SupplierId.ToString(),
                    Text = s.SupplierName,
                    Selected = s.SupplierId == consumable.SupplierId  // ✅ This pre-selects the current supplier
                })
                .ToList();

            return View(model);
        }
        // ============================================
        // GET CONSUMABLE FOR EDIT — JSON (for modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetConsumableForEditJson(int id)
        {
            var consumable = await _context.Consumables
                .Include(c => c.Supplier)
                .FirstOrDefaultAsync(c => c.ConsumableId == id);

            if (consumable == null)
            {
                return NotFound();
            }

            var suppliers = await _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .Select(s => new { value = s.SupplierId, text = s.SupplierName })
                .ToListAsync();

            var result = new
            {
                consumableId = consumable.ConsumableId,
                consumableName = consumable.ConsumableName,
                quantityOnHand = consumable.QuantityOnHand,
                reorderLevel = consumable.ReorderLevel,
                supplierId = consumable.SupplierId,
                suppliers = suppliers
            };

            return Json(result);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditConsumable(EditConsumableViewModel model)
        {
            int id = model.ConsumableId;

            model.ConsumableName = model.ConsumableName?.Trim();

            if (!ModelState.IsValid)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = string.Join("|",
                    ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(Consumables));
            }

            var consumable = await _context.Consumables.FindAsync(id);
            if (consumable == null)
            {
                TempData["ErrorMessage"] = "Consumable not found.";
                return RedirectToAction(nameof(Consumables));
            }

            var existing = await _context.Consumables
                .FirstOrDefaultAsync(c => c.ConsumableName.ToLower() == model.ConsumableName.ToLower()
                                       && c.ConsumableId != id);

            if (existing != null)
            {
                TempData["ReopenModal"] = "edit";
                TempData["ReopenId"] = id;
                TempData["FormErrors"] = $"A consumable named '{model.ConsumableName}' already exists";
                return RedirectToAction(nameof(Consumables));
            }

            consumable.ConsumableName = model.ConsumableName;
            consumable.QuantityOnHand = model.QuantityOnHand;
            consumable.ReorderLevel = model.ReorderLevel;
            consumable.SupplierId = model.SupplierId;

            await _context.SaveChangesAsync();

            _logger.LogInformation($"Consumable '{model.ConsumableName}' updated by Manager: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Consumable '{model.ConsumableName}' updated successfully!";
            return RedirectToAction(nameof(Consumables));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConsumable(int id)
        {
            var consumable = await _context.Consumables
                .Include(c => c.OrderConsumables)
                .FirstOrDefaultAsync(c => c.ConsumableId == id);

            if (consumable == null)
            {
                return NotFound();
            }

            if (consumable.OrderConsumables.Any())
            {
                TempData["ErrorMessage"] = "Cannot delete consumable as it is linked to orders.";
                return RedirectToAction(nameof(Consumables));
            }

            _context.Consumables.Remove(consumable);
            await _context.SaveChangesAsync();

            _logger.LogInformation($"Consumable '{consumable.ConsumableName}' deleted by Manager: {User.Identity.Name}");
            TempData["SuccessMessage"] = $"Consumable '{consumable.ConsumableName}' deleted successfully!";
            return RedirectToAction(nameof(Consumables));
        }
        // ============================================
        // DEACTIVATE CONSUMABLE (Soft Delete)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeactivateConsumable(int id)
        {
            try
            {
                var consumable = await _context.Consumables.FindAsync(id);
                if (consumable == null)
                {
                    TempData["ErrorMessage"] = "Consumable not found!";
                    return RedirectToAction(nameof(Consumables));
                }

                // ✅ SOFT DELETE - Sets IsActive = false
                consumable.IsActive = false;
                await _context.SaveChangesAsync();

                _logger.LogInformation($"Consumable '{consumable.ConsumableName}' deactivated by Manager: {User.Identity.Name}");
                TempData["SuccessMessage"] = $"Consumable '{consumable.ConsumableName}' has been deactivated successfully!";
                return RedirectToAction(nameof(Consumables));
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error deactivating consumable: {ex.Message}");
                TempData["ErrorMessage"] = "Error deactivating consumable: " + ex.Message;
                return RedirectToAction(nameof(Consumables));
            }
        }
        // ============================================
        // ACTIVATE CONSUMABLE (Restore from soft delete)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ActivateConsumable(int id)
        {
            try
            {
                var consumable = await _context.Consumables.FindAsync(id);
                if (consumable == null)
                {
                    TempData["ErrorMessage"] = "Consumable not found!";
                    return RedirectToAction(nameof(Consumables));
                }

                consumable.IsActive = true;
                await _context.SaveChangesAsync();

                _logger.LogInformation($"Consumable '{consumable.ConsumableName}' activated by Manager: {User.Identity.Name}");
                TempData["SuccessMessage"] = $"Consumable '{consumable.ConsumableName}' has been activated successfully!";
                return RedirectToAction(nameof(Consumables));
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error activating consumable: {ex.Message}");
                TempData["ErrorMessage"] = "Error activating consumable: " + ex.Message;
                return RedirectToAction(nameof(Consumables));
            }
        }
        // ============================================
        // ADJUST STOCK - POST
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdjustStock(AdjustStockViewModel model)
        {
            if (model == null || model.ConsumableId == 0)
            {
                TempData["ErrorMessage"] = "Invalid request.";
                return RedirectToAction(nameof(Consumables));
            }

            var consumable = await _context.Consumables.FindAsync(model.ConsumableId);
            if (consumable == null)
            {
                TempData["ErrorMessage"] = "Consumable not found!";
                return RedirectToAction(nameof(Consumables));
            }

            int oldStock = consumable.QuantityOnHand;
            int newStock = oldStock;

            // Check which action was performed (using the "action" parameter from the submit button)
            var action = Request.Form["action"].ToString();

            switch (action)
            {
                case "increase":
                    if (model.IncreaseQuantity > 0)
                    {
                        newStock = oldStock + model.IncreaseQuantity;
                    }
                    else
                    {
                        TempData["ErrorMessage"] = "Please enter a valid quantity to add.";
                        return RedirectToAction(nameof(Consumables));
                    }
                    break;

                case "decrease":
                    if (model.DecreaseQuantity > 0)
                    {
                        if (model.DecreaseQuantity > oldStock)
                        {
                            TempData["ErrorMessage"] = $"Cannot remove {model.DecreaseQuantity} units. Only {oldStock} units available.";
                            return RedirectToAction(nameof(Consumables));
                        }
                        newStock = oldStock - model.DecreaseQuantity;
                    }
                    else
                    {
                        TempData["ErrorMessage"] = "Please enter a valid quantity to remove.";
                        return RedirectToAction(nameof(Consumables));
                    }
                    break;

                case "set":
                    if (model.SetQuantity >= 0)
                    {
                        newStock = model.SetQuantity;
                    }
                    else
                    {
                        TempData["ErrorMessage"] = "Please enter a valid quantity to set.";
                        return RedirectToAction(nameof(Consumables));
                    }
                    break;

                default:
                    TempData["ErrorMessage"] = "Invalid action.";
                    return RedirectToAction(nameof(Consumables));
            }

            // Update the stock
            consumable.QuantityOnHand = newStock;
            await _context.SaveChangesAsync();

            _logger.LogInformation($"Stock adjusted for '{consumable.ConsumableName}': {oldStock} → {newStock} by Manager: {User.Identity.Name}");

            TempData["SuccessMessage"] = $"Stock for '{consumable.ConsumableName}' adjusted from {oldStock} to {newStock} successfully!";
            return RedirectToAction(nameof(Consumables));
        }

        // ============================================
        // HELPER METHODS
        // ============================================
        private static string GetOrderStatusClass(OrderStatus status)
        {
            return status switch
            {
                OrderStatus.Ordered => "warning",
                OrderStatus.PartiallyComplete => "primary",
                OrderStatus.Complete => "success",
                OrderStatus.Cancelled => "danger",
                _ => "secondary"
            };
        }

        private void LoadViewBags()
        {
            try
            {
                // Categories
                ViewBag.Categories = _context.TestCategories
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CategoryName)
                    .Select(c => new SelectListItem
                    {
                        Value = c.TestCategoryId.ToString(),
                        Text = c.CategoryName
                    })
                    .ToList();

                // ✅ Sample Types - FROM DATABASE (not hardcoded)
                ViewBag.SampleTypes = _context.SampleTypes
                    .Where(s => s.IsActive)
                    .OrderBy(s => s.SampleTypeName)
                    .Select(s => new SelectListItem
                    {
                        Value = s.SampleTypeId.ToString(),
                        Text = s.SampleTypeName
                    })
                    .ToList();

                // ✅ Consumables - Get ALL consumables (no IsActive filter yet)
                ViewBag.Consumables = _context.Consumables
                    .OrderBy(c => c.ConsumableName)
                    .ToList();

                // ✅ Suppliers
                ViewBag.Suppliers = _context.Suppliers
                    .OrderBy(s => s.SupplierName)
                    .Select(s => new SelectListItem
                    {
                        Value = s.SupplierId.ToString(),
                        Text = s.SupplierName
                    })
                    .ToList();

                // ✅ Technicians - Only active ones
                ViewBag.Technicians = _context.Technicians
                    .Where(t => t.IsActive)
                    .OrderBy(t => t.FirstName)
                    .ToList();

                System.Diagnostics.Debug.WriteLine($"✅ LoadViewBags - Categories: {ViewBag.Categories?.Count ?? 0}");
                System.Diagnostics.Debug.WriteLine($"✅ LoadViewBags - SampleTypes: {ViewBag.SampleTypes?.Count ?? 0}");
                System.Diagnostics.Debug.WriteLine($"✅ LoadViewBags - Consumables: {ViewBag.Consumables?.Count ?? 0}");
                System.Diagnostics.Debug.WriteLine($"✅ LoadViewBags - Suppliers: {ViewBag.Suppliers?.Count ?? 0}");
                System.Diagnostics.Debug.WriteLine($"✅ LoadViewBags - Technicians: {ViewBag.Technicians?.Count ?? 0}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ LoadViewBags Error: {ex.Message}");
            }
        }

        // ============================================
        // MANAGE DOCTORS
        // ============================================

        // GET: List all doctors
        public async Task<IActionResult> ManageDoctors()
        {
            var doctors = await _context.Doctors
                .OrderBy(d => d.FirstName)
                .ToListAsync();

            return View(doctors);
        }
        // ============================================
        // GET DOCTOR FOR EDIT (AJAX)
        // ============================================
        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public async Task<IActionResult> GetDoctorForEdit(int id)
        {
            var doctor = await _context.Doctors
                .FirstOrDefaultAsync(d => d.DoctorId == id);

            if (doctor == null)
            {
                return Json(new { success = false, message = "Doctor not found." });
            }

            return Json(new
            {
                doctorId = doctor.DoctorId,
                firstName = doctor.FirstName,
                lastName = doctor.LastName,
                email = doctor.Email,
                phoneNumber = doctor.PhoneNumber,
                hpcsanumber = doctor.HPCSANumber
            });
        }
        // GET: Edit doctor
        [HttpGet]
        public async Task<IActionResult> EditDoctor(int id)
        {
            var doctor = await _context.Doctors.FindAsync(id);
            if (doctor == null)
            {
                return NotFound();
            }

            var model = new EditDoctorViewModel
            {
                DoctorId = doctor.DoctorId,
                FirstName = doctor.FirstName,
                LastName = doctor.LastName,
                Email = doctor.Email,
                PhoneNumber = doctor.PhoneNumber,
                HPCSANumber = doctor.HPCSANumber,


            };

            return View(model);
        }
        // POST: Edit doctor
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditDoctor(int id, EditDoctorViewModel model)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (ModelState.IsValid)
            {
                var doctor = await _context.Doctors.FindAsync(id);
                if (doctor == null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, message = "Doctor not found." });
                    }
                    return NotFound();
                }

                // Duplicate Email check (exclude current doctor)
                var existingEmail = await _userManager.FindByEmailAsync(model.Email);
                if (existingEmail != null && existingEmail.Id != doctor.IdentityUserId)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, field = "Email", message = "This email is already registered" });
                    }
                    ModelState.AddModelError("Email", "This email is already registered.");
                    return View(model);
                }

                // Duplicate HPCSA check (exclude current doctor)
                var existing = await _context.Doctors
                    .FirstOrDefaultAsync(d => d.HPCSANumber.ToLower() == model.HPCSANumber.ToLower()
                                           && d.DoctorId != id);

                if (existing != null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, field = "HPCSANumber", message = "A doctor with this HPCSA number already exists" });
                    }
                    ModelState.AddModelError("HPCSANumber", "A doctor with this HPCSA number already exists.");
                    return View(model);
                }
                // Duplicate phone check (exclude current doctor)
                var existingPhone = await _context.Doctors
                    .FirstOrDefaultAsync(d => d.PhoneNumber == model.PhoneNumber
                                           && d.DoctorId != id);

                if (existingPhone != null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, field = "PhoneNumber", message = "This contact number is already registered to another doctor" });
                    }
                    ModelState.AddModelError("PhoneNumber", "This contact number is already registered to another doctor.");
                    return View(model);
                }
                doctor.FirstName = model.FirstName;
                doctor.LastName = model.LastName;
                doctor.Email = model.Email;
                doctor.PhoneNumber = model.PhoneNumber;
                doctor.HPCSANumber = model.HPCSANumber;

                await _context.SaveChangesAsync();

                // Update Identity email if it changed
                var identityUser = await _userManager.FindByIdAsync(doctor.IdentityUserId);
                if (identityUser != null && identityUser.Email != model.Email)
                {
                    identityUser.Email = model.Email;
                    identityUser.UserName = model.Email;
                    await _userManager.UpdateAsync(identityUser);
                }

                if (isAjax)
                {
                    return Json(new { success = true, message = "Doctor updated successfully!" });
                }

                TempData["SuccessMessage"] = $"Doctor '{model.FirstName} {model.LastName}' updated successfully!";
                return RedirectToAction(nameof(ManageDoctors));
            }

            if (isAjax)
            {
                return Json(new { success = false, message = "Please check the form for errors." });
            }
            return View(model);
        }
        // POST: Reset Doctor Password
        [HttpPost]
        [Authorize(Policy = "ManagerOnly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetDoctorPassword(int id, string newPassword)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            var doctor = await _context.Doctors.FindAsync(id);
            if (doctor == null)
            {
                return Json(new { success = false, message = "Doctor not found." });
            }

            var user = await _userManager.FindByIdAsync(doctor.IdentityUserId);
            if (user == null)
            {
                return Json(new { success = false, message = "User account not found." });
            }

            // ✅ If newPassword is null or empty, generate one
            if (string.IsNullOrEmpty(newPassword))
            {
                newPassword = GenerateTemporaryPassword();
            }

            // ✅ Remove the password reset token requirement - just update password directly
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, newPassword);

            if (result.Succeeded)
            {
                doctor.MustChangePassword = true;
                await _context.SaveChangesAsync();

                // ✅ Fire-and-forget the email so the response returns immediately
                SendEmailInBackground(() =>
                    _emailService.SendDoctorPasswordResetEmailAsync(
                        user.Email,
                        doctor.FirstName,
                        doctor.LastName,
                        newPassword
                    ));

                return Json(new { success = true, message = $"Password for '{doctor.FirstName} {doctor.LastName}' has been reset and emailed." });
            }

            // ✅ Show the actual error
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            return Json(new { success = false, message = $"Failed to reset password: {errors}" });
        }
        // POST: Toggle Doctor status (Deactivate/Activate)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleDoctorStatus(int id)
        {
            var doctor = await _context.Doctors.FindAsync(id);
            if (doctor == null)
            {
                TempData["ErrorMessage"] = "Doctor not found.";
                return RedirectToAction(nameof(ManageDoctors));
            }

            doctor.IsActive = !doctor.IsActive;
            await _context.SaveChangesAsync();

            // Also toggle the Identity user lockout
            var user = await _userManager.FindByIdAsync(doctor.IdentityUserId);
            if (user != null)
            {
                if (doctor.IsActive)
                {
                    user.LockoutEnabled = false;
                    user.LockoutEnd = null;
                }
                else
                {
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.MaxValue;
                }
                await _userManager.UpdateAsync(user);
            }

            var status = doctor.IsActive ? "activated" : "deactivated";
            TempData["SuccessMessage"] = $"Doctor '{doctor.FirstName} {doctor.LastName}' has been {status} successfully!";
            return RedirectToAction(nameof(ManageDoctors));
        }

        // POST: Delete Doctor (Soft Delete)
        [HttpPost]
        [Authorize(Policy = "ManagerOnly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDoctor(int id)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            var doctor = await _context.Doctors.FindAsync(id);
            if (doctor == null)
            {
                return Json(new { success = false, message = "Doctor not found." });
            }

            // Soft delete - set IsActive to false
            doctor.IsActive = false;
            await _context.SaveChangesAsync();

            // Also disable the Identity user
            var user = await _userManager.FindByIdAsync(doctor.IdentityUserId);
            if (user != null)
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.MaxValue;
                await _userManager.UpdateAsync(user);
            }

            _logger.LogInformation($"Doctor '{doctor.FirstName} {doctor.LastName}' deactivated by Manager: {User.Identity.Name}");

            return Json(new { success = true, message = $"Doctor '{doctor.FirstName} {doctor.LastName}' has been deactivated." });
        }

        // ============================================
        // MANAGE TECHNICIANS
        // ============================================

        // GET: List all technicians
        public async Task<IActionResult> ManageTechnicians()
        {
            var technicians = await _context.Technicians
                .Include(t => t.TechnicianTestTypes)
                    .ThenInclude(tt => tt.TestType)
                .OrderBy(t => t.FirstName)
                .ToListAsync();

            var model = technicians.Select(t => new TechnicianListViewModel
            {
                Id = t.TechnicianId,
                FirstName = t.FirstName,
                LastName = t.LastName,
                FullName = $"{t.FirstName} {t.LastName}",
                IDNumber = t.IDNumber,
                EmployeeNumber = t.EmployeeNumber,
                Email = t.Email,
                PhoneNumber = t.ContactNumber,
                IsActive = t.IsActive,
                TestTypes = t.TechnicianTestTypes?.Select(tt => tt.TestType?.TestName).Where(n => n != null).ToList() ?? new List<string>()
            }).ToList();

            // ✅ ADD THIS LINE - Load test types for the Add Technician modal
            ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();

            return View(model);
        }
        // ============================================
        // GET TECHNICIAN FOR EDIT (AJAX)
        // ============================================
        [HttpGet]
        [Authorize(Policy = "ManagerOnly")]
        public async Task<IActionResult> GetTechnicianForEdit(int id)
        {
            var technician = await _context.Technicians
                .Include(t => t.TechnicianTestTypes)
                .ThenInclude(tt => tt.TestType)
                .FirstOrDefaultAsync(t => t.TechnicianId == id);

            if (technician == null)
            {
                return Json(new { success = false, message = "Technician not found." });
            }

            // ✅ FIX: Get all test types first, then check which ones are assigned
            var allTestTypes = await _context.TestTypes
                .OrderBy(t => t.TestName)
                .ToListAsync();

            var testTypes = allTestTypes.Select(t => new
            {
                testTypeId = t.TestTypeId,
                testName = t.TestName,
                isAssigned = technician.TechnicianTestTypes.Any(tt => tt.TestTypeId == t.TestTypeId)
            }).ToList();

            return Json(new
            {
                technicianId = technician.TechnicianId,
                firstName = technician.FirstName,
                lastName = technician.LastName,
                email = technician.Email,
                phoneNumber = technician.ContactNumber,
                idNumber = technician.IDNumber,
                employeeNumber = technician.EmployeeNumber,
                isActive = technician.IsActive,
                testTypes = testTypes
            });
        }
        // GET: Edit technician
        [HttpGet]
        public async Task<IActionResult> EditTechnician(int id)
        {
            var technician = await _context.Technicians
                .Include(t => t.TechnicianTestTypes)
                .FirstOrDefaultAsync(t => t.TechnicianId == id);

            if (technician == null)
            {
                return NotFound();
            }

            var model = new EditTechnicianViewModel
            {
                TechnicianId = technician.TechnicianId,
                FirstName = technician.FirstName,
                LastName = technician.LastName,
                Email = technician.Email,
                PhoneNumber = technician.ContactNumber,
                IDNumber = technician.IDNumber,
                EmployeeNumber = technician.EmployeeNumber,
                IsActive = technician.IsActive,
                SelectedTestTypeIds = technician.TechnicianTestTypes?.Select(tt => tt.TestTypeId).ToList() ?? new List<int>()
            };

            ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();
            return View(model);
        }

        // POST: Edit technician
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditTechnician(int id, EditTechnicianViewModel model)
        {
            // ✅ ADD THIS LINE - Remove validation for optional test types
            ModelState.Remove("SelectedTestTypeIds");

            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (ModelState.IsValid)
            {
                var technician = await _context.Technicians
                    .Include(t => t.TechnicianTestTypes)
                    .FirstOrDefaultAsync(t => t.TechnicianId == id);

                if (technician == null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, message = "Technician not found." });
                    }
                    return NotFound();
                }

                // Check for duplicate ID number
                var existingId = await _context.Technicians
                    .FirstOrDefaultAsync(t => t.IDNumber == model.IDNumber && t.TechnicianId != id);
                if (existingId != null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, message = "A technician with this ID number already exists." });
                    }
                    ModelState.AddModelError("IDNumber", "A technician with this ID number already exists.");
                    ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();
                    return View(model);
                }

                // Check for duplicate employee number
                var existingEmployee = await _context.Technicians
                    .FirstOrDefaultAsync(t => t.EmployeeNumber == model.EmployeeNumber && t.TechnicianId != id);
                if (existingEmployee != null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, message = "A technician with this employee number already exists." });
                    }
                    ModelState.AddModelError("EmployeeNumber", "A technician with this employee number already exists.");
                    ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();
                    return View(model);
                }
                // Check for duplicate phone number (exclude current technician)
                var existingPhone = await _context.Technicians
                    .FirstOrDefaultAsync(t => t.ContactNumber == model.PhoneNumber && t.TechnicianId != id);
                if (existingPhone != null)
                {
                    if (isAjax)
                    {
                        return Json(new { success = false, field = "PhoneNumber", message = "This contact number is already registered to another technician" });
                    }
                    ModelState.AddModelError("PhoneNumber", "This contact number is already registered to another technician.");
                    ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();
                    return View(model);
                }
                // Update technician - DO NOT change IsActive
                technician.FirstName = model.FirstName;
                technician.LastName = model.LastName;
                technician.Email = model.Email;
                technician.ContactNumber = model.PhoneNumber;
                technician.IDNumber = model.IDNumber;
                technician.EmployeeNumber = model.EmployeeNumber;

                // Update Test Types
                _context.TechnicianTestTypes.RemoveRange(technician.TechnicianTestTypes);
                if (model.SelectedTestTypeIds != null && model.SelectedTestTypeIds.Any())
                {
                    foreach (var testTypeId in model.SelectedTestTypeIds)
                    {
                        _context.TechnicianTestTypes.Add(new TechnicianTestType
                        {
                            TechnicianId = technician.TechnicianId,
                            TestTypeId = testTypeId,
                            AssignedDate = DateTime.Now
                        });
                    }
                }

                await _context.SaveChangesAsync();

                if (isAjax)
                {
                    return Json(new { success = true, message = "Technician updated successfully!" });
                }

                TempData["SuccessMessage"] = $"Technician '{model.FirstName} {model.LastName}' updated successfully!";
                return RedirectToAction(nameof(ManageTechnicians));
            }

            if (isAjax)
            {
                return Json(new { success = false, message = "Please check the form for errors." });
            }

            ViewBag.TestTypes = await _context.TestTypes.OrderBy(t => t.TestName).ToListAsync();
            return View(model);
        }

        // POST: Toggle technician status (Deactivate/Activate)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleTechnicianStatus(int id)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            var technician = await _context.Technicians.FindAsync(id);
            if (technician == null)
            {
                if (isAjax)
                {
                    return Json(new { success = false, message = "Technician not found." });
                }
                return NotFound();
            }

            technician.IsActive = !technician.IsActive;
            await _context.SaveChangesAsync();

            // Also toggle the Identity user lockout
            var user = await _userManager.FindByIdAsync(technician.IdentityUserId);
            if (user != null)
            {
                if (technician.IsActive)
                {
                    user.LockoutEnabled = false;
                    user.LockoutEnd = null;
                }
                else
                {
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.MaxValue;
                }
                await _userManager.UpdateAsync(user);
            }

            var status = technician.IsActive ? "activated" : "deactivated";

            if (isAjax)
            {
                return Json(new { success = true, message = $"Technician '{technician.FirstName} {technician.LastName}' has been {status} successfully!" });
            }

            TempData["SuccessMessage"] = $"Technician '{technician.FirstName} {technician.LastName}' status changed to {(technician.IsActive ? "Active" : "Inactive")}.";
            return RedirectToAction(nameof(ManageTechnicians));
        }

        // POST: Reset technician password
        [HttpPost]
        [Authorize(Policy = "ManagerOnly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetTechnicianPassword(int id, string newPassword)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            var technician = await _context.Technicians.FindAsync(id);
            if (technician == null)
            {
                if (isAjax)
                {
                    return Json(new { success = false, message = "Technician not found." });
                }
                TempData["ErrorMessage"] = "Technician not found.";
                return RedirectToAction(nameof(ManageTechnicians));
            }

            var user = await _userManager.FindByIdAsync(technician.IdentityUserId);
            if (user == null)
            {
                if (isAjax)
                {
                    return Json(new { success = false, message = "User account not found." });
                }
                TempData["ErrorMessage"] = "User account not found.";
                return RedirectToAction(nameof(ManageTechnicians));
            }

            // If newPassword is null or empty, generate one
            if (string.IsNullOrEmpty(newPassword))
            {
                newPassword = GenerateTemporaryPassword();
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, newPassword);

            if (result.Succeeded)
            {
                technician.MustChangePassword = true;
                await _context.SaveChangesAsync();

                // ✅ Fire-and-forget the email so the response returns immediately
                SendEmailInBackground(() =>
                    _emailService.SendTechnicianPasswordResetEmailAsync(
                        user.Email,
                        technician.FirstName,
                        technician.LastName,
                        newPassword
                    ));

                if (isAjax)
                {
                    return Json(new { success = true, message = $"Password for '{technician.FirstName} {technician.LastName}' has been reset and emailed." });
                }

                TempData["SuccessMessage"] = $"Password for '{technician.FirstName} {technician.LastName}' has been reset. New password emailed.";
                return RedirectToAction(nameof(ManageTechnicians));
            }

            var errors = string.Join(", ", result.Errors.Select(e => e.Description));

            if (isAjax)
            {
                return Json(new { success = false, message = $"Failed to reset password: {errors}" });
            }

            TempData["ErrorMessage"] = $"Failed to reset password: {errors}";
            return RedirectToAction(nameof(ManageTechnicians));
        }

        // POST: Delete technician
        [HttpPost]
        public async Task<IActionResult> DeleteTechnician(int id)
        {
            var technician = await _context.Technicians
                .Include(t => t.TechnicianTestTypes)
                .Include(t => t.Samples)
                .Include(t => t.TestRequestDetails)
                .Include(t => t.TestReviews)
                .FirstOrDefaultAsync(t => t.TechnicianId == id);

            if (technician == null)
            {
                return NotFound();
            }

            // Check if technician has related data
            if (technician.Samples.Any() || technician.TestRequestDetails.Any() || technician.TestReviews.Any())
            {
                TempData["ErrorMessage"] = "Cannot delete technician as they have related lab work.";
                return RedirectToAction(nameof(ManageTechnicians));
            }

            // Remove technician test type assignments
            _context.TechnicianTestTypes.RemoveRange(technician.TechnicianTestTypes);

            // Remove the Identity user
            var user = await _userManager.FindByIdAsync(technician.IdentityUserId);
            if (user != null)
            {
                await _userManager.DeleteAsync(user);
            }

            _context.Technicians.Remove(technician);
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Technician '{technician.FirstName} {technician.LastName}' deleted successfully!";
            return RedirectToAction(nameof(ManageTechnicians));
        }

        // ============================================
        // ADD TECHNICIAN - Redirect to Account Controller
        // ============================================
        public IActionResult AddTechnician()
        {
            return RedirectToAction("AddTechnician", "Account");
        }
        // ============================================
        // FIRE-AND-FORGET EMAIL HELPER
        // Sends the email in the background so the HTTP
        // response returns immediately.
        // ============================================
        private void SendEmailInBackground(Func<Task> emailTask)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await emailTask();
                }
                catch (Exception ex)
                {
                    _logger.LogError($"Background email failed: {ex.Message}");
                }
            });
        }
        // ============================================
        // HELPER - Generate Temporary Password
        // ============================================
        private string GenerateTemporaryPassword()
        {
            var random = new Random();
            var upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            var lower = "abcdefghijklmnopqrstuvwxyz";
            var digits = "0123456789";
            var special = "!@#$%^&*";

            var password = new char[10];
            password[0] = upper[random.Next(upper.Length)];
            password[1] = lower[random.Next(lower.Length)];
            password[2] = digits[random.Next(digits.Length)];
            password[3] = special[random.Next(special.Length)];

            var all = upper + lower + digits + special;
            for (int i = 4; i < 10; i++)
            {
                password[i] = all[random.Next(all.Length)];
            }

            return new string(password);
        }

        // ============================================
        // ORDERS - CRUD
        // ============================================

        // GET: List all orders
        public async Task<IActionResult> Orders()
        {
            var orders = await _context.Orders
                .Include(o => o.Supplier)
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .OrderBy(o => o.DateCreated)  // ✅ CHANGED: Oldest first
                .Select(o => new OrderListViewModel
                {
                    OrderId = o.OrderId,
                    OrderNumber = o.OrderNumber,
                    SupplierName = o.Supplier.SupplierName,
                    DateCreated = o.DateCreated,
                    DateCompleted = o.DateCompleted,
                    OrderStatus = o.OrderStatus.ToString(),
                    StatusClass = GetOrderStatusClass(o.OrderStatus),
                    TotalItems = o.OrderConsumables.Count,
                    Items = o.OrderConsumables.Select(oc => new OrderItemViewModel
                    {
                        ConsumableName = oc.Consumable.ConsumableName,
                        QuantityOrdered = oc.QuantityOrdered,
                        ItemStatus = oc.ItemStatus.ToString()
                    }).ToList()
                })
                .ToListAsync();

            // ✅ ADD THESE LINES FOR THE MODAL
            ViewBag.Suppliers = await _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .ToListAsync();

            ViewBag.Consumables = await _context.Consumables
                .Where(c => c.IsActive)
                .OrderBy(c => c.ConsumableName)
                .ToListAsync();

            return View(orders);
        }

        // GET: Create new order
        // GET: Create new order
        [HttpGet]
        public IActionResult CreateOrder()
        {
            ViewBag.Suppliers = _context.Suppliers
                .OrderBy(s => s.SupplierName)
                .ToList();

            ViewBag.Consumables = _context.Consumables
                .Where(c => c.IsActive)
                .OrderBy(c => c.ConsumableName)
                .ToList();

            return View();
        }

        // POST: Create new order
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateOrder(CreateOrderViewModel model)
        {
            if (ModelState.IsValid)
            {
                // ✅ FIX: Order number per supplier, not global
                var supplierOrderCount = await _context.Orders
                    .CountAsync(o => o.SupplierId == model.SupplierId) + 1;

                var orderNumber = $"ORD-{supplierOrderCount}";

                var order = new Order
                {
                    OrderNumber = orderNumber,
                    SupplierId = model.SupplierId,
                    DateCreated = DateTime.Now,
                    OrderStatus = OrderStatus.Ordered,
                    CancelReason = "",
                    DateCancelled = DateTime.Now
                };

                _context.Orders.Add(order);
                await _context.SaveChangesAsync();

                if (model.Items != null && model.Items.Any())
                {
                    foreach (var item in model.Items)
                    {
                        _context.OrderConsumables.Add(new OrderConsumable
                        {
                            OrderId = order.OrderId,
                            ConsumableId = item.ConsumableId,
                            QuantityOrdered = item.Quantity,
                            ItemStatus = ItemStatus.Ordered
                        });
                    }
                    await _context.SaveChangesAsync();
                }

                TempData["SuccessMessage"] = $"Order {orderNumber} created successfully!";
                return RedirectToAction(nameof(Orders));
            }

            ViewBag.Suppliers = _context.Suppliers.OrderBy(s => s.SupplierName).ToList();
            ViewBag.Consumables = _context.Consumables.OrderBy(c => c.ConsumableName).ToList();
            return View(model);
        }

        // GET: Order details
        [HttpGet]
        public async Task<IActionResult> OrderDetails(int id)
        {
            var order = await _context.Orders
                .Include(o => o.Supplier)
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == id);

            if (order == null)
            {
                return NotFound();
            }

            var model = new OrderListViewModel
            {
                OrderId = order.OrderId,
                OrderNumber = order.OrderNumber,
                SupplierName = order.Supplier.SupplierName,
                DateCreated = order.DateCreated,
                DateCompleted = order.DateCompleted,
                OrderStatus = order.OrderStatus.ToString(),
                StatusClass = GetOrderStatusClass(order.OrderStatus),
                TotalItems = order.OrderConsumables.Count,
                Items = order.OrderConsumables.Select(oc => new OrderItemViewModel
                {
                    ConsumableId = oc.ConsumableId,        // ✅ ADD THIS
                    ConsumableName = oc.Consumable.ConsumableName,
                    QuantityOrdered = oc.QuantityOrdered,
                    ItemStatus = oc.ItemStatus.ToString(),
                    DateReceived = oc.DateReceived,
                    DateCancelled = oc.DateCancelled,
                    CancelReason = oc.CancelReason
                }).ToList()
            };

            return View(model);
        }

        // POST: Cancel order (with reason)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelOrder(int id, string reason)
        {
            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                .FirstOrDefaultAsync(o => o.OrderId == id);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (order.OrderStatus == OrderStatus.Complete || order.OrderStatus == OrderStatus.Cancelled)
            {
                TempData["ErrorMessage"] = "Cannot cancel a completed or already cancelled order.";
                return RedirectToAction(nameof(Orders));
            }
            if (order.OrderStatus == OrderStatus.PartiallyComplete)
            {
                TempData["ErrorMessage"] = "This order is partially complete. Cancel the remaining items individually instead of cancelling the whole order.";
                return RedirectToAction(nameof(Orders));
            }
            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["ErrorMessage"] = "A cancellation reason is required.";
                return RedirectToAction(nameof(Orders));
            }

            // Cancel the order
            order.OrderStatus = OrderStatus.Cancelled;
            order.DateCancelled = DateTime.Now;
            order.CancelReason = reason;

            // Cancel all items that are not already Received
            var cancelledCount = 0;
            foreach (var item in order.OrderConsumables)
            {
                if (item.ItemStatus != ItemStatus.Received)
                {
                    item.ItemStatus = ItemStatus.Cancelled;
                    item.DateCancelled = DateTime.Now;
                    item.CancelReason = reason;
                    cancelledCount++;
                }
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Order {order.OrderNumber} has been cancelled. {cancelledCount} item(s) cancelled.";
            return RedirectToAction(nameof(Orders));
        }

        // POST: Mark order as complete (Receive)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CompleteOrder(int id)
        {
            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == id);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (order.OrderStatus == OrderStatus.Complete || order.OrderStatus == OrderStatus.Cancelled)
            {
                TempData["ErrorMessage"] = "Order is already completed or cancelled.";
                return RedirectToAction(nameof(Orders));
            }

            // Get all items that are still Ordered (not yet received)
            var orderedItems = order.OrderConsumables.Where(oc => oc.ItemStatus == ItemStatus.Ordered).ToList();

            if (!orderedItems.Any())
            {
                TempData["ErrorMessage"] = "All items are already received.";
                return RedirectToAction(nameof(Orders));
            }

            // Receive the first ordered item (or all - let's do all for simplicity)
            foreach (var item in orderedItems)
            {
                item.ItemStatus = ItemStatus.Received;
                item.DateReceived = DateTime.Now;

                // Update stock
                var consumable = item.Consumable;
                if (consumable != null)
                {
                    consumable.QuantityOnHand += item.QuantityOrdered;
                }
            }

            // Check if all items are now received
            var allReceived = order.OrderConsumables.All(oc => oc.ItemStatus == ItemStatus.Received);

            if (allReceived)
            {
                order.OrderStatus = OrderStatus.Complete;
                order.DateCompleted = DateTime.Now;
                TempData["SuccessMessage"] = $"Order {order.OrderNumber} is now COMPLETE! All items received.";
            }
            else
            {
                order.OrderStatus = OrderStatus.PartiallyComplete;
                TempData["SuccessMessage"] = $"Order {order.OrderNumber} is now PARTIALLY COMPLETE. Some items still pending.";
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Orders));
        }
        // ============================================
        // GET ORDER ITEMS (for Receive Modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetOrderItems(int orderId)
        {
            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == orderId);

            if (order == null)
            {
                return Json(new List<object>());
            }

            var items = order.OrderConsumables.Select(oc => new
            {
                consumableId = oc.ConsumableId,
                consumableName = oc.Consumable?.ConsumableName ?? "Unknown",
                quantityOrdered = oc.QuantityOrdered,
                itemStatus = oc.ItemStatus.ToString()
            }).ToList();

            return Json(items);
        }
        // ============================================
        // GET ORDER DETAILS AS JSON (for View Modal)
        // ============================================
        [HttpGet]
        public async Task<IActionResult> GetOrderDetailsJson(int id)
        {
            var order = await _context.Orders
                .Include(o => o.Supplier)
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == id);

            if (order == null)
            {
                return NotFound();
            }

            var result = new
            {
                orderId = order.OrderId,
                orderNumber = order.OrderNumber,
                supplierName = order.Supplier != null ? order.Supplier.SupplierName : "-",
                dateCreated = order.DateCreated.ToString(),
                dateCompleted = order.DateCompleted.ToString(),
                dateCancelled = order.DateCancelled.ToString(),
                cancelReason = order.CancelReason ?? "",
                orderStatus = order.OrderStatus.ToString(),
                statusClass = GetOrderStatusClass(order.OrderStatus),
                totalItems = order.OrderConsumables.Count,
                items = order.OrderConsumables.Select(oc => new
                {
                    consumableId = oc.ConsumableId,
                    consumableName = oc.Consumable != null ? oc.Consumable.ConsumableName : "Unknown",
                    quantityOrdered = oc.QuantityOrdered,
                    itemStatus = oc.ItemStatus.ToString(),
                    dateReceived = oc.DateReceived.ToString(),
                    dateCancelled = oc.DateCancelled.ToString(),
                    cancelReason = oc.CancelReason ?? ""
                }).ToList()
            };

            return Json(result);
        }

        // ============================================
        // RECEIVE ORDER ITEMS (Selected Items - Modal)
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceiveOrderItems(int orderId, List<int> itemIds)
        {
            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == orderId);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (order.OrderStatus == OrderStatus.Complete || order.OrderStatus == OrderStatus.Cancelled)
            {
                TempData["ErrorMessage"] = "Order is already completed or cancelled.";
                return RedirectToAction(nameof(Orders));
            }

            if (itemIds == null || !itemIds.Any())
            {
                TempData["ErrorMessage"] = "No items selected to receive.";
                return RedirectToAction(nameof(Orders));
            }

            var receivedCount = 0;

            foreach (var item in order.OrderConsumables)
            {
                if (itemIds.Contains(item.ConsumableId) && item.ItemStatus != ItemStatus.Received)
                {
                    item.ItemStatus = ItemStatus.Received;
                    item.DateReceived = DateTime.Now;
                    receivedCount++;

                    var consumable = item.Consumable;
                    if (consumable != null)
                    {
                        consumable.QuantityOnHand += item.QuantityOrdered;
                    }
                }
            }

            if (receivedCount == 0)
            {
                TempData["ErrorMessage"] = "No items were received.";
                return RedirectToAction(nameof(Orders));
            }

            var allItems = order.OrderConsumables;
            var allCancelled = allItems.All(oc => oc.ItemStatus == ItemStatus.Cancelled);
            var anyOrdered = allItems.Any(oc => oc.ItemStatus == ItemStatus.Ordered);

            if (allCancelled)
            {
                order.OrderStatus = OrderStatus.Cancelled;
                order.DateCancelled = DateTime.Now;
                TempData["SuccessMessage"] = $"Order {order.OrderNumber} has been cancelled.";
            }
            else if (anyOrdered)
            {
                order.OrderStatus = OrderStatus.PartiallyComplete;
                TempData["SuccessMessage"] = $"Order {order.OrderNumber} is now PARTIALLY COMPLETE. {receivedCount} item(s) received.";
            }
            else
            {
                order.OrderStatus = OrderStatus.Complete;
                order.DateCompleted = DateTime.Now;
                TempData["SuccessMessage"] = $"Order {order.OrderNumber} is now COMPLETE! All items processed.";
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Orders));
        }
        // ============================================
        // RECEIVE SINGLE ORDER ITEM
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReceiveOrderItem(int orderId, int consumableId)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == orderId);

            if (order == null)
            {
                if (isAjax) return Json(new { success = false, message = "Order not found." });
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction(nameof(Orders));
            }

            var item = order.OrderConsumables.FirstOrDefault(oc => oc.ConsumableId == consumableId);
            if (item == null)
            {
                if (isAjax) return Json(new { success = false, message = "Item not found." });
                TempData["ErrorMessage"] = "Item not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (item.ItemStatus == ItemStatus.Received || item.ItemStatus == ItemStatus.Cancelled)
            {
                if (isAjax) return Json(new { success = false, message = "Item is already received or cancelled." });
                TempData["ErrorMessage"] = "Item is already received or cancelled.";
                return RedirectToAction(nameof(Orders));
            }

            item.ItemStatus = ItemStatus.Received;
            item.DateReceived = DateTime.Now;

            var consumable = item.Consumable;
            if (consumable != null)
            {
                consumable.QuantityOnHand += item.QuantityOrdered;
            }

            var allItems = order.OrderConsumables;
            var allCancelled = allItems.All(oc => oc.ItemStatus == ItemStatus.Cancelled);
            var anyOrdered = allItems.Any(oc => oc.ItemStatus == ItemStatus.Ordered);

            if (allCancelled)
            {
                order.OrderStatus = OrderStatus.Cancelled;
                order.DateCancelled = DateTime.Now;
            }
            else if (anyOrdered)
            {
                order.OrderStatus = OrderStatus.PartiallyComplete;
            }
            else
            {
                order.OrderStatus = OrderStatus.Complete;
                order.DateCompleted = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            if (isAjax)
            {
                return Json(new { success = true, message = $"'{consumable?.ConsumableName}' received." });
            }

            TempData["SuccessMessage"] = $"Item '{consumable?.ConsumableName}' marked as received.";
            return RedirectToAction(nameof(Orders));
        }

        // ============================================
        // CANCEL SINGLE ORDER ITEM
        // ============================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelOrderItem(int orderId, int consumableId, string reason)
        {
            var order = await _context.Orders
                .Include(o => o.OrderConsumables)
                    .ThenInclude(oc => oc.Consumable)
                .FirstOrDefaultAsync(o => o.OrderId == orderId);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["ErrorMessage"] = "A cancellation reason is required.";
                return RedirectToAction(nameof(Orders));
            }

            var item = order.OrderConsumables.FirstOrDefault(oc => oc.ConsumableId == consumableId);
            if (item == null)
            {
                TempData["ErrorMessage"] = "Item not found!";
                return RedirectToAction(nameof(Orders));
            }

            if (item.ItemStatus == ItemStatus.Received || item.ItemStatus == ItemStatus.Cancelled)
            {
                TempData["ErrorMessage"] = "Item is already received or cancelled.";
                return RedirectToAction(nameof(Orders));
            }

            item.ItemStatus = ItemStatus.Cancelled;
            item.DateCancelled = DateTime.Now;
            item.CancelReason = reason;

            var allItems = order.OrderConsumables;
            var allCancelled = allItems.All(oc => oc.ItemStatus == ItemStatus.Cancelled);
            var anyOrdered = allItems.Any(oc => oc.ItemStatus == ItemStatus.Ordered);

            if (allCancelled)
            {
                order.OrderStatus = OrderStatus.Cancelled;
                order.DateCancelled = DateTime.Now;
            }
            else if (anyOrdered)
            {
                order.OrderStatus = OrderStatus.PartiallyComplete;
            }
            else
            {
                order.OrderStatus = OrderStatus.Complete;
                order.DateCompleted = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Orders));
        }
    }
}