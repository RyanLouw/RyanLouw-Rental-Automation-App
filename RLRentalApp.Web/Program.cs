using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Services;
using RLRentalApp.DataAccess;
using RLRentalApp.ServiceDefaults;
using RLRentalApp.Web.Services;
using RLRentalApp.Web.ModelBinding;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var connection = builder.Configuration.GetConnectionString("rentaldb")
    ?? throw new InvalidOperationException("Start the Aspire AppHost.");
// V2 is not yet production-ready. Block production even if credentials are supplied.
if (!builder.Environment.IsDevelopment() || !builder.Configuration.GetValue<bool>("RentalDemo:Enabled")
    || new NpgsqlConnectionStringBuilder(connection).Database != "rentaldb_v2_demo")
    throw new InvalidOperationException("This first V2 build is only enabled for the Aspire demo database.");

builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.ValueCountLimit = 4096);
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.ModelBinderProviders.Insert(0, new InvariantDecimalModelBinderProvider());
});
builder.Services.AddRentalDataAccess(connection);
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Denied";
    o.Cookie.Name = "RLRentalV2.Demo";
    o.Cookie.HttpOnly = true;
    o.SlidingExpiration = true;
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser().Build());
builder.Services.AddScoped<LedgerManager>();
builder.Services.AddScoped<PropertyManager>();
builder.Services.AddScoped<TenantManager>();
builder.Services.AddScoped<LeaseManager>();
builder.Services.AddScoped<AdminAuditManager>();
builder.Services.AddScoped<DashboardManager>();
builder.Services.AddScoped<MonthlyChecklistManager>();
builder.Services.AddSingleton<MonthlyChecklistService>();
builder.Services.AddScoped<DocumentImportManager>();
builder.Services.AddScoped<SupplierBatchManager>();
builder.Services.AddSingleton<SupplierLearningService>();
builder.Services.AddScoped<SupplierTemplateManager>();
builder.Services.AddSingleton<SupplierRuleService>();
builder.Services.AddSingleton<SupplierValidationService>();
builder.Services.AddScoped<DocumentStorageManager>();
builder.Services.AddDataProtection();
// The OAuth callback URL carries a short-lived authorization code; do not log request URLs.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics",LogLevel.Warning);
builder.Services.AddHttpClient<GoogleDriveClient>(client=>client.Timeout=TimeSpan.FromSeconds(90))
    .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false})
    .RemoveAllLoggers();
builder.Services.AddScoped<DriveAuthorizationService>();
builder.Services.AddHostedService<DriveUploadWorker>();
builder.Services.AddScoped<TaxManager>();
builder.Services.AddSingleton<TaxReportPdfService>();
builder.Services.AddSingleton<DocumentExtractionService>();
builder.Services.AddSingleton<IPdfTextReader,PdfTextReader>();
builder.Services.AddScoped<BillingSettingsManager>();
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
app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
