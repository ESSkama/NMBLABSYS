using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using NMHL.Models;

namespace NMHL.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        // Landing page for guests, dashboard redirect for logged-in users
        public IActionResult Index()
        {
            if (User.Identity != null && User.Identity.IsAuthenticated)
            {
                if (User.IsInRole("Admin")) return RedirectToAction("Dashboard", "Admin");
                if (User.IsInRole("Manager")) return RedirectToAction("Dashboard", "Manager");
                if (User.IsInRole("Doctor")) return RedirectToAction("Dashboard", "Doctor");
                if (User.IsInRole("Technician")) return RedirectToAction("Dashboard", "Technician");
                if (User.IsInRole("Patient")) return RedirectToAction("Dashboard", "Patient");
            }

            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}