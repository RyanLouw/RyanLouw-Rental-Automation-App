using Microsoft.EntityFrameworkCore;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Contexts;

/// <summary>Maps existing ledger tables and additive V2 audit columns. Never runs automatic migrations.</summary>
public sealed class RentalDbContext(DbContextOptions<RentalDbContext> options) : DbContext(options)
{
    internal DbSet<PropertyEntity> Properties => Set<PropertyEntity>();
    internal DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    internal DbSet<LeaseEntity> Leases => Set<LeaseEntity>();
    internal DbSet<LedgerEntryEntity> LedgerEntries => Set<LedgerEntryEntity>();
    internal DbSet<RentRateEntity> RentRates => Set<RentRateEntity>();
    internal DbSet<BillingSettingsEntity> BillingSettings => Set<BillingSettingsEntity>();
    internal DbSet<ManualEntryEntity> ManualEntries => Set<ManualEntryEntity>();
    internal DbSet<LedgerAuditEntity> AuditEntries => Set<LedgerAuditEntity>();
    internal DbSet<AdminAuditEntity> AdminAuditEntries => Set<AdminAuditEntity>();
    internal DbSet<SourceFileEntity> SourceFiles => Set<SourceFileEntity>();
    internal DbSet<PropertyTaxEntryEntity> TaxEntries => Set<PropertyTaxEntryEntity>();
    internal DbSet<ImportPostingEntity> ImportPostings => Set<ImportPostingEntity>();

    protected override void OnModelCreating(ModelBuilder m)
    {
        DocumentImportMappings.Configure(m);
        m.Entity<RentHistoryReviewEntity>(e=>{
            e.ToTable("v2_rent_history_review");
            e.HasKey(x=>new {x.PropertyId,x.LeaseScopeId,x.Month});
            e.Property(x=>x.Version).IsConcurrencyToken();
        });
        m.Entity<MonthlyChecklistEntity>(e=>{
            e.ToTable("v2_monthly_checklist");
            e.HasKey(x=>new {x.PropertyId,x.LeaseScopeId,x.Month,x.Step});
            e.Property(x=>x.Step).HasConversion<string>();
            e.Property(x=>x.Decision).HasConversion<string>();
            e.Property(x=>x.Version).IsConcurrencyToken();
        });
        m.Entity<SupplierTemplateEntity>(e=>{
            e.ToTable("v2_supplier_template");e.HasKey(x=>x.Id);
            e.Property(x=>x.RulesJson).HasColumnType("jsonb");
            e.Property(x=>x.Version).IsConcurrencyToken();
        });
        m.Entity<DriveConnectionEntity>().ToTable("v2_drive_connection").HasKey(x=>x.Id);
        m.Entity<StorageJobEntity>().ToTable("v2_document_storage").HasKey(x=>x.Id);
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
            e.Property(x => x.AddressLine1).HasColumnName("address_line1");
            e.Property(x => x.AddressLine2).HasColumnName("address_line2");
            e.Property(x => x.Notes).HasColumnName("notes");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp without time zone").HasDefaultValueSql("now()");
            e.Property(x => x.RentTrackingStart).HasColumnName("v2_rent_tracking_start");
            e.Property(x => x.Version).HasColumnName("v2_version").IsConcurrencyToken();
        });
        m.Entity<TenantEntity>(e =>
        {
            e.ToTable("tenant"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.FullName).HasColumnName("full_name");
            e.Property(x => x.PaymentReference).HasColumnName("payment_reference");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.Phone).HasColumnName("phone");
            e.Property(x => x.Notes).HasColumnName("notes");
            e.Property(x => x.IsActive).HasColumnName("is_active");
            e.Property(x => x.DepositHeld).HasColumnName("deposit_held").HasPrecision(12,2);
            e.Property(x => x.Version).HasColumnName("v2_version").IsConcurrencyToken();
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
            e.Property(x => x.Notes).HasColumnName("notes");
            e.Property(x => x.Version).HasColumnName("v2_version").IsConcurrencyToken();
            e.Property(x => x.OpeningOutstanding).HasColumnName("v2_opening_outstanding").HasPrecision(12,2);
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
            e.Property(x => x.SourceId).HasColumnName("source_id");
            e.Property(x => x.PropertyId).HasColumnName("property_id");
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Reference).HasColumnName("v2_reference");
            e.Property(x => x.SourceFileId).HasColumnName("v2_source_file_id");
            e.Property(x => x.Version).HasColumnName("v2_version").IsConcurrencyToken();
            e.Property(x => x.DeletedAt).HasColumnName("v2_deleted_at").HasColumnType("timestamp with time zone");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp without time zone");
        });
        m.Entity<ManualEntryEntity>(e =>
        {
            e.ToTable("manual_statement_entry"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LeaseId).HasColumnName("lease_id");
            e.Property(x => x.EntryDate).HasColumnName("entry_date");
            e.Property(x => x.EntryType).HasColumnName("entry_type");
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(12, 2);
            e.Property(x => x.Notes).HasColumnName("notes");
        });
        m.Entity<LedgerAuditEntity>(e =>
        {
            e.ToTable("v2_ledger_audit"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LeaseId).HasColumnName("lease_id");
            e.Property(x => x.LedgerEntryId).HasColumnName("ledger_entry_id");
            e.Property(x => x.Action).HasColumnName("action");
            e.Property(x => x.ActorId).HasColumnName("actor_id");
            e.Property(x => x.ActorName).HasColumnName("actor_name");
            e.Property(x => x.ChangedAt).HasColumnName("changed_at");
            e.Property(x => x.Reason).HasColumnName("reason");
            e.Property(x => x.BeforeJson).HasColumnName("before_json").HasColumnType("jsonb");
            e.Property(x => x.AfterJson).HasColumnName("after_json").HasColumnType("jsonb");
        });
        m.Entity<AdminAuditEntity>(e =>
        {
            e.ToTable("v2_admin_audit"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.EntityType).HasColumnName("entity_type");
            e.Property(x => x.EntityId).HasColumnName("entity_id");
            e.Property(x => x.Action).HasColumnName("action");
            e.Property(x => x.ActorId).HasColumnName("actor_id");
            e.Property(x => x.ActorName).HasColumnName("actor_name");
            e.Property(x => x.ChangedAt).HasColumnName("changed_at");
            e.Property(x => x.Reason).HasColumnName("reason");
            e.Property(x => x.BeforeJson).HasColumnName("before_json").HasColumnType("jsonb");
            e.Property(x => x.AfterJson).HasColumnName("after_json").HasColumnType("jsonb");
        });
        m.Entity<RentRateEntity>(e =>
        {
            e.ToTable("rent_rate"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LeaseId).HasColumnName("lease_id");
            e.Property(x => x.EffectiveFrom).HasColumnName("effective_from");
            e.Property(x => x.Notes).HasColumnName("notes");
            e.Property(x => x.Amount).HasColumnName("amount").HasPrecision(12, 2);
        });
    }
}
