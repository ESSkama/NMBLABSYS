using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;

namespace NMHL.Filters;

public sealed class PatientFirstLoginFilter(ApplicationDbContext context) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext filterContext, ActionExecutionDelegate next)
    {
        var user = filterContext.HttpContext.User;
        var identityId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (user.Identity?.IsAuthenticated == true && user.IsInRole("Patient") && identityId != null &&
            await context.Patients.AnyAsync(p => p.IdentityUserId == identityId && p.MustChangePassword))
        {
            filterContext.Result = new RedirectToActionResult("FirstLoginChangePassword", "Account", null);
            return;
        }
        await next();
    }
}
