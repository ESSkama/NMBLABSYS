using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;

namespace NMHL.Services;

// A pre-save lookup improves feedback; the database unique index handles races.
public static class CatalogueSave
{
    public static async Task<bool> TryAsync(ApplicationDbContext context, ModelStateDictionary modelState, string field)
    {
        try
        {
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException sql
            && sql.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627))
        {
            modelState.AddModelError(field,
                "This name already exists, including inactive records. Use the existing entry or reactivate it from Inactive Records.");
            return false;
        }
    }
}
