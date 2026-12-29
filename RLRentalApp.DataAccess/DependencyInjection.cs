using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Identity;
using RLRentalApp.DataAccess.Repositories;

namespace RLRentalApp.DataAccess;

public static class DependencyInjection
{
    public static IServiceCollection AddRentalDataAccess(this IServiceCollection services, string connection)
    {
        services.AddDbContext<RentalDbContext>(o => o.UseNpgsql(connection));
        services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(connection));
        services.AddIdentity<IdentityUser, IdentityRole>()
            .AddEntityFrameworkStores<AuthDbContext>().AddDefaultTokenProviders();
        services.AddScoped<AdminWriteService>();
        services.AddScoped<LedgerCaptureWriter>();
        services.AddScoped<TaxDataAccess>();
        services.AddScoped<ITaxDataAccess>(sp=>sp.GetRequiredService<TaxDataAccess>());
        services.AddScoped<DocumentStorageDataAccess>();
        services.AddScoped<IDocumentStorageDataAccess>(sp=>sp.GetRequiredService<DocumentStorageDataAccess>());
        services.AddScoped<SupplierTemplateDataAccess>();
        services.AddScoped<ISupplierTemplateDataAccess>(sp=>sp.GetRequiredService<SupplierTemplateDataAccess>());
        services.AddScoped<IDocumentImportDataAccess,DocumentImportDataAccess>();
        services.AddScoped<IMonthlyChecklistDataAccess,MonthlyChecklistDataAccess>();
        services.AddScoped<IPropertyAdminDataAccess, PropertyAdminDataAccess>();
        services.AddScoped<ITenantAdminDataAccess, TenantAdminDataAccess>();
        services.AddScoped<ILeaseAdminDataAccess, LeaseAdminDataAccess>();
        services.AddScoped<IAdminAuditDataAccess, AdminAuditDataAccess>();
        services.AddScoped<ILedgerDataAccess, LedgerDataAccess>();
        services.AddScoped<ILedgerEditorDataAccess, LedgerEditorDataAccess>();
        services.AddScoped<IBillingSettingsDataAccess, BillingSettingsDataAccess>();
        services.AddScoped<IAccountService, IdentityAccountService>();
        return services;
    }
}
