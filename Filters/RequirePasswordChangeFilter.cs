using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;

namespace NMHL.Filters
{
    public class RequirePasswordChangeFilter
        : IAsyncActionFilter
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;

        public RequirePasswordChangeFilter(
            ApplicationDbContext context,
            UserManager<IdentityUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext context,
            ActionExecutionDelegate next)
        {
            var user =
                await _userManager
                    .GetUserAsync(context.HttpContext.User);

            if (user == null)
            {
                await next();
                return;
            }

            var isPatient =
                await _userManager
                    .IsInRoleAsync(user, "Patient");

            if (!isPatient)
            {
                await next();
                return;
            }

            var patient =
                await _context.Patients
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p =>
                        p.IdentityUserId == user.Id);

            if (patient != null &&
                patient.MustChangePassword)
            {
                context.Result =
                    new RedirectToActionResult(
                        "ForceChangePassword",
                        "Account",
                        null);

                return;
            }

            await next();
        }
    }
}