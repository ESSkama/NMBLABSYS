using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NMHL.Data;
using NMHL.Filters;
using NMHL.Models;
using NMHL.Services;
using System.Globalization;

// ============================================================
// FORCE DECIMAL SEPARATOR TO USE DOT (.) INSTEAD OF COMMA (,)
// ============================================================

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

// Initialise QuestPDF before any report is requested.
// Uses the Community licence tier already configured in this project.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// ADD SERVICES TO THE CONTAINER
// ============================================================

// 1. Add MVC Controllers with Views
builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

// ============================================================
// 2. REGISTER DBCONTEXT
// ============================================================

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// ============================================================
// 4. CONFIGURE ASP.NET CORE IDENTITY
// ============================================================

builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    // --------------------------------------------------------
    // PASSWORD REQUIREMENTS
    // --------------------------------------------------------

    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequiredUniqueChars = 1;

    // --------------------------------------------------------
    // LOCKOUT SETTINGS
    // --------------------------------------------------------

    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(5);

    options.Lockout.MaxFailedAccessAttempts = 5;

    options.Lockout.AllowedForNewUsers = true;

    // --------------------------------------------------------
    // USER SETTINGS
    // Email is used as the username
    // --------------------------------------------------------

    options.User.AllowedUserNameCharacters =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";

    options.User.RequireUniqueEmail = true;

    // --------------------------------------------------------
    // SIGN-IN SETTINGS
    // --------------------------------------------------------

    options.SignIn.RequireConfirmedEmail = false;
    options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// ============================================================
// 5. PASSWORD RESET TOKEN EXPIRATION
// ============================================================
//
// Password reset tokens are valid for 15 minutes.
//
// This MUST match the 15-minute expiry communicated in the
// password reset email and the "Password Reset Email Sent"
// page.
//

builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    options.TokenLifespan = TimeSpan.FromMinutes(EmailSecuritySettings.ExpirationMinutes);
});

// ============================================================
// 6. CONFIGURE AUTHENTICATION COOKIE
// ============================================================
//
// NOTE:
// This is the login session lifetime.
// It is separate from the password-reset token lifetime.
//

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;

    options.ExpireTimeSpan =
        TimeSpan.FromMinutes(EmailSecuritySettings.ExpirationMinutes);

    options.LoginPath =
        "/Account/Login";

    options.LogoutPath =
        "/Account/Logout";

    options.AccessDeniedPath =
        "/Account/AccessDenied";

    options.SlidingExpiration = true;
});

// ============================================================
// 7. REGISTER EMAIL SERVICE
// ============================================================

builder.Services.AddScoped<IEmailService, EmailService>();
// The same queue instance accepts requests and delivers persisted notifications in the background.
builder.Services.AddSingleton<ConsentEmailQueue>();
builder.Services.AddHostedService<ConsentEmailQueue>(services => services.GetRequiredService<ConsentEmailQueue>());

// ============================================================
// DOCTOR RESULT PDF SERVICE
// ============================================================

builder.Services.AddScoped<DoctorResultsPdfService>();
// ============================================================
// REQUIREMENT 6
// DOCTOR REPORT PDF SERVICE
// ============================================================

builder.Services.AddScoped<DoctorRequestsReportPdfService>();

// ============================================================
// REGISTER PASSWORD CHANGE FILTER
// ============================================================

builder.Services.AddScoped<RequirePasswordChangeFilter>();
// ============================================================
// 8. ADD SESSION SUPPORT
// ============================================================

builder.Services.AddSession();

// ============================================================
// 9. ADD AUTHORIZATION POLICIES
// ============================================================

builder.Services.AddAuthorization(options =>
{
    // Single-role policies
    options.AddPolicy(
        "AdminOnly",
        policy => policy.RequireRole("Admin"));

    options.AddPolicy(
        "ManagerOnly",
        policy => policy.RequireRole("Manager"));

    options.AddPolicy(
        "DoctorOnly",
        policy => policy.RequireRole("Doctor"));

    options.AddPolicy(
        "TechnicianOnly",
        policy => policy.RequireRole("Technician"));
});


//Register the service for email(technician)

builder.Services.AddScoped<TechnicianResultsPdfService>();

// ============================================================
// BUILD APPLICATION
// ============================================================

var app = builder.Build();

// ============================================================
// CONFIGURE HTTP REQUEST PIPELINE
// ============================================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

// Session should be available before authentication/authorization
// in case any application logic needs session information.
app.UseSession();

app.UseAuthentication();

app.UseAuthorization();

// ============================================================
// DEFAULT ROUTE
// ============================================================

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// ============================================================
// DATABASE SEEDING
// ============================================================
if (app.Environment.IsDevelopment())
{
    using (var scope = app.Services.CreateScope())
    {
        var services = scope.ServiceProvider;

        try
        {
            var roleManager =
                services.GetRequiredService<RoleManager<IdentityRole>>();

            var userManager =
                services.GetRequiredService<UserManager<IdentityUser>>();

            var context =
                services.GetRequiredService<ApplicationDbContext>();

            // ========================================================
            // CREATE ROLES
            // ========================================================

            string[] roleNames =
            {
            "Admin",
            "Manager",
            "Doctor",
            "Technician",
            "Patient"
        };

            foreach (var roleName in roleNames)
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    await roleManager.CreateAsync(
                        new IdentityRole(roleName));

                    Console.WriteLine(
                        $"Role '{roleName}' created.");
                }
            }


            // Starter accounts are never created in a published environment.
            // Opt in locally with Development:SeedDemoAccounts=true.
            if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Development:SeedDemoAccounts"))
            {
                // ========================================================
                // CREATE ADMIN USER
                // ========================================================

                var adminEmail = "admin@hemalab.com";

                var adminUser =
                    await userManager.FindByEmailAsync(adminEmail);

                if (adminUser == null)
                {
                    adminUser = new IdentityUser
                    {
                        UserName = adminEmail,
                        Email = adminEmail,
                        EmailConfirmed = true
                    };

                    var result =
                        await userManager.CreateAsync(
                            adminUser,
                            "Admin@123");

                    if (result.Succeeded)
                    {
                        await userManager.AddToRoleAsync(
                            adminUser,
                            "Admin");

                        Console.WriteLine(
                            $"Admin user '{adminEmail}' created.");
                    }
                    else
                    {
                        foreach (var error in result.Errors)
                        {
                            Console.WriteLine(
                                $"Admin creation error: {error.Description}");
                        }
                    }
                }

                // ========================================================
                // CREATE MANAGER USER
                // ========================================================

                var managerEmail = "manager@hemalab.com";

                var managerUser =
                    await userManager.FindByEmailAsync(managerEmail);

                if (managerUser == null)
                {
                    managerUser = new IdentityUser
                    {
                        UserName = managerEmail,
                        Email = managerEmail,
                        EmailConfirmed = true
                    };

                    var result =
                        await userManager.CreateAsync(
                            managerUser,
                            "Manager@123");

                    if (result.Succeeded)
                    {
                        await userManager.AddToRoleAsync(
                            managerUser,
                            "Manager");

                        Console.WriteLine(
                            $"Manager user '{managerEmail}' created.");
                    }
                    else
                    {
                        foreach (var error in result.Errors)
                        {
                            Console.WriteLine(
                                $"Manager creation error: {error.Description}");
                        }
                    }
                }

                // ========================================================
                // CREATE TEST DOCTOR USER
                // ========================================================
                //
                // This doctor is seeded for testing the Doctor subsystem.
                // The Identity account and Doctor profile must both exist
                // because DoctorController resolves the logged-in doctor
                // through Doctor.IdentityUserId.
                //
                // Login:
                // Email:    doctor@hemalab.com
                // Password: Doctor@123
                //

                var doctorEmail = "doctor@hemalab.com";

                var doctorUser =
                    await userManager.FindByEmailAsync(
                        doctorEmail);

                // --------------------------------------------------------
                // CREATE IDENTITY ACCOUNT IF IT DOES NOT EXIST
                // --------------------------------------------------------

                if (doctorUser == null)
                {
                    doctorUser =
                        new IdentityUser
                        {
                            UserName =
                                doctorEmail,

                            Email =
                                doctorEmail,

                            PhoneNumber =
                                "0821234567",

                            EmailConfirmed =
                                true
                        };

                    var doctorIdentityResult =
                        await userManager.CreateAsync(
                            doctorUser,
                            "Doctor@123");

                    if (!doctorIdentityResult.Succeeded)
                    {
                        foreach (var error
                            in doctorIdentityResult.Errors)
                        {
                            Console.WriteLine(
                                $"Doctor Identity creation error: {error.Description}");
                        }
                    }
                    else
                    {
                        Console.WriteLine(
                            $"Doctor Identity user '{doctorEmail}' created.");
                    }
                }


                // --------------------------------------------------------
                // MAKE SURE THE USER HAS THE DOCTOR ROLE
                // --------------------------------------------------------

                if (doctorUser != null)
                {
                    var isDoctor =
                        await userManager.IsInRoleAsync(
                            doctorUser,
                            "Doctor");

                    if (!isDoctor)
                    {
                        var doctorRoleResult =
                            await userManager.AddToRoleAsync(
                                doctorUser,
                                "Doctor");

                        if (doctorRoleResult.Succeeded)
                        {
                            Console.WriteLine(
                                $"Doctor role assigned to '{doctorEmail}'.");
                        }
                        else
                        {
                            foreach (var error
                                in doctorRoleResult.Errors)
                            {
                                Console.WriteLine(
                                    $"Doctor role assignment error: {error.Description}");
                            }
                        }
                    }


                    // ----------------------------------------------------
                    // CREATE DOCTOR PROFILE IF IT DOES NOT EXIST
                    // ----------------------------------------------------

                    var doctorProfile =
                        await context.Doctors
                            .FirstOrDefaultAsync(d =>
                                d.IdentityUserId ==
                                    doctorUser.Id);

                    if (doctorProfile == null)
                    {
                        // Also avoid accidentally creating a duplicate
                        // doctor with the same HPCSA number or email.
                        var existingDoctor =
                            await context.Doctors
                                .FirstOrDefaultAsync(d =>
                                    d.Email ==
                                        doctorEmail ||
                                    d.HPCSANumber ==
                                        "HPCSA-123456");

                        if (existingDoctor == null)
                        {
                            doctorProfile =
                                new Doctor
                                {
                                    FirstName =
                                        "Thabo",

                                    LastName =
                                        "Mokoena",

                                    HPCSANumber =
                                        "MP123456",

                                    Email =
                                        doctorEmail,

                                    PhoneNumber =
                                        "0821234567",

                                    IdentityUserId =
                                        doctorUser.Id,

                                    CreatedDate =
                                        DateTime.Now,

                                    CreatedBy =
                                        "System Seed",

                                    IsActive =
                                        true,

                                    // IMPORTANT FOR TESTING REQUIREMENT 1:
                                    //
                                    // Set to false so the seeded doctor can
                                    // immediately enter the Doctor subsystem.
                                    //
                                    // We are testing the patient's forced
                                    // password change separately.
                                    MustChangePassword =
                                        false
                                };

                            context.Doctors.Add(
                                doctorProfile);

                            await context.SaveChangesAsync();

                            Console.WriteLine(
                                $"Doctor profile '{doctorEmail}' created.");
                        }
                        else
                        {
                            Console.WriteLine(
                                "Test doctor profile already exists using the configured email or HPCSA number.");
                        }
                    }
                }

            }

            //// Seed fictional technician data only when explicitly enabled
            //// in the Development environment.
            //await TechnicianDemoSeeder.SeedAsync(
            //    context,
            //    userManager,
            //    app.Environment,
            //    app.Configuration);

            // ========================================================
            // SEEDING COMPLETE
            // ========================================================

            Console.WriteLine(
                "Database seeding completed!");
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"Error: {ex.Message}");
        }
    }
}


// ============================================================
// RUN APPLICATION
// ============================================================

app.Run();