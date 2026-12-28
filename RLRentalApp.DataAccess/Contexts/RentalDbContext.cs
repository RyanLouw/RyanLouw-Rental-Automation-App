using Microsoft.EntityFrameworkCore;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Contexts;

/// <summary>Maps existing tables for read-only V2 queries. Never runs automatic migrations.</summary>
public sealed class RentalDbContext(DbContextOptions<RentalDbContext> options) : DbContext(options)
{
    internal DbSet<PropertyEntity> Properties => Set<PropertyEntity>();
    internal DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    internal DbSet<LeaseEntity> Leases => Set<LeaseEntity>();
    internal DbSet<LedgerEntryEntity> LedgerEntries => Set<LedgerEntryEntity>();
    internal DbSet<RentRateEntity> RentRates => Set<RentRateEntity>();
    internal DbSet<BillingSettingsEntity> BillingSettings => Set<BillingSettingsEntity>();

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<BillingSettingsEntity>(e =>
        {
            e.ToTable("v2_billing_settings"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.DueDay).HasColumnName("due_day");
            e.Property(x => x.AnnualInterestRate).HasColumnName("annual_interest_rate").HasPrecision(10, 6);
            e.Property(x => x.LatePaymentFee).HasColumnName("late_payment_fee").HasPrecision(12, 2);
        });
        m.Entity<PropertyEntity>(e =>
        {
            e.ToTable("property"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name");
        });
        m.Entity<TenantEntity>(e =>
        {
            e.ToTable("tenant"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.FullName).HasColumnName("full_name");
            e.Property(x => x.CurrentAmountOutstanding).HasColumnName("current_amount_outstanding").HasPrecision(12, 2);
        });
        m.Entity<LeaseEntity>(e =>
        {
            e.ToTable("lease"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.PropertyId).HasColumnName("property_id");
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.StartDate).HasColumnName("start_date");
            e.Property(x => x.EndDate).HasColumnName("end_date");
        });
        m.Entity<LedgerEntryEntity>(e =>
        {
            e.ToTable("statement_sdt"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LeaseId).HasColumnName("lease_id");
            e.Property(x => x.EntryDate).HasColumnName("entry_date");
            e.Property(x => x.EntryType).HasColumnName("entry_type");
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(12, 2);
            e.Property(x => x.SourceTable).HasColumnName("source_table");
        });
        m.Entity<RentRateEntity>(e =>
        {
            e.ToTable("rent_rate"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LeaseId).HasColumnName("lease_id");
            e.Property(x => x.EffectiveFrom).HasColumnName("effective_from");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(12, 2);
        });
    }
}
