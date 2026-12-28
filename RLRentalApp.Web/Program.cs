using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Services;
using RLRentalApp.DataAccess;
using RLRentalApp.ServiceDefaults;
using RLRentalApp.Web.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var connection = builder.Configuration.GetConnectionString("rentaldb")
    ?? throw new InvalidOperationException("Start the Aspire AppHost.");
// V2 is not yet production-ready. Block production even if credentials are supplied.
if (!builder.Environment.IsDevelopment() || !builder.Configuration.GetValue<bool>("RentalDemo:Enabled")
    || new NpgsqlConnectionStringBuilder(connection).Database != "rentaldb_v2_demo")
    throw new InvalidOperationException("This first V2 build is only enabled for the Aspire demo database.");

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddRentalDataAccess(connection);
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.Cookie.Name = "RLRentalV2.Demo";
    o.Cookie.HttpOnly = true;
    o.SlidingExpiration = true;
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser().Build());
builder.Services.AddScoped<LedgerManager>();
builder.Services.AddScoped<LedgerEditorManager>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<StatementManager>();
builder.Services.AddSingleton<LedgerCalculationService>();
builder.Services.AddSingleton<StatementCalculationService>();
builder.Services.AddSingleton<InterestCalculationService>();
builder.Services.AddSingleton<IStatementPdfService, StatementPdfService>();
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var app = builder.Build();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets().AllowAnonymous();
app.MapDefaultEndpoints();
app.MapControllerRoute("default", "{controller=Ledger}/{action=Index}/{id?}");
app.Run();
