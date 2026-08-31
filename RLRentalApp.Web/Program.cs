using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Google.Apis.Drive.v3;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using RLRentalApp.Web.Data;
using RLRentalApp.Web.DataAccess;
using RLRentalApp.Web.Managers;
using RLRentalApp.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
// Add the standard external providers again so deployment settings keep the normal
// ASP.NET Core precedence over the optional local JSON file added above.
builder.Configuration.AddEnvironmentVariables();
if (args.Length > 0)
{
    builder.Configuration.AddCommandLine(args);
}

QuestPDF.Settings.License = LicenseType.Community;

builder.Services.AddControllersWithViews(options =>
{
    var policy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.Filters.Add(new AuthorizeFilter(policy));
});

// Identity DB (Postgres)
builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("rentaldb")));

builder.Services.AddAuthentication()
    .AddGoogle(GoogleDefaults.AuthenticationScheme, options =>
    {
        var googleDrive = builder.Configuration.GetSection(GoogleDriveOptions.SectionName).Get<GoogleDriveOptions>() ?? new GoogleDriveOptions();
        options.ClientId = googleDrive.ClientId;
        options.ClientSecret = googleDrive.ClientSecret;
        options.SaveTokens = true;
        options.CallbackPath = "/signin-google";
        options.Scope.Add(DriveService.Scope.Drive);
        options.AccessType = "offline";
        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            // Drive operations need a refresh token after the short-lived access
            // token expires. Google may omit it for an account that previously
            // granted consent unless the authorization screen is shown again.
            var authorizationUri = QueryHelpers.AddQueryString(
                context.RedirectUri,
                new Dictionary<string, string?>
                {
                    ["prompt"] = "consent",
                    ["include_granted_scopes"] = "true"
                });
            context.Response.Redirect(authorizationUri);
            return Task.CompletedTask;
        };
    });

builder.Services.AddScoped<IPropertyDashboardDataAccess, PropertyDashboardDataAccess>();
builder.Services.Configure<GmailSmtpOptions>(builder.Configuration.GetSection(GmailSmtpOptions.SectionName));
builder.Services.Configure<GoogleDriveOptions>(builder.Configuration.GetSection(GoogleDriveOptions.SectionName));
builder.Services.AddScoped<IEmailService, GmailEmailService>();
builder.Services.AddScoped<IGoogleDriveStorageService, GoogleDriveStorageService>();
builder.Services.AddScoped<IPropertyDashboardManager, PropertyDashboardManager>();

// Identity services
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireDigit = false;
    options.Password.RequiredLength = 6;
})
.AddEntityFrameworkStores<AuthDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var authDb = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    await authDb.Database.MigrateAsync();
}

await IdentitySeeder.SeedAsync(app.Services, app.Configuration);

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}");

app.Run();
