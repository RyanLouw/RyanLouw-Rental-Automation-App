using Microsoft.EntityFrameworkCore;
using RLRentalApp.DataAccess.Entities;
namespace RLRentalApp.DataAccess.Contexts;
internal static class DocumentImportMappings
{
    internal static void Configure(ModelBuilder m)
    {
        m.Entity<SourceFileEntity>(e=>{
            e.ToTable("source_file");e.HasKey(x=>x.Id);
            e.Property(x=>x.Id).HasColumnName("id");
            e.Property(x=>x.FileName).HasColumnName("file_name");
            e.Property(x=>x.ContentType).HasColumnName("content_type");
            e.Property(x=>x.Hash).HasColumnName("file_hash");
            e.Property(x=>x.Kind).HasColumnName("file_kind");
            e.Property(x=>x.Status).HasColumnName("parse_status");
            e.Property(x=>x.RawText).HasColumnName("parsed_text");
            e.Property(x=>x.Content).HasColumnName("v2_content");
            e.Property(x=>x.PropertyId).HasColumnName("v2_property_id");
            e.Property(x=>x.LeaseId).HasColumnName("v2_lease_id");
            e.Property(x=>x.Month).HasColumnName("v2_month");
            e.Property(x=>x.ActorId).HasColumnName("v2_actor_id");
            e.Property(x=>x.Candidates).HasColumnName("v2_candidates").HasColumnType("jsonb");
            e.Property(x=>x.SupplierSnapshot).HasColumnName("v2_supplier_snapshot").HasColumnType("jsonb");
            e.Property(x=>x.SupplierNotices).HasColumnName("v2_supplier_notices").HasColumnType("jsonb");
        });
        m.Entity<PropertyTaxEntryEntity>(e=>{
            e.ToTable("property_tax_entry");e.HasKey(x=>x.Id);
            e.Property(x=>x.Id).HasColumnName("id");
            e.Property(x=>x.PropertyId).HasColumnName("property_id");
            e.Property(x=>x.Date).HasColumnName("entry_date");
            e.Property(x=>x.Description).HasColumnName("description");
            e.Property(x=>x.EntryType).HasColumnName("entry_type");
            e.Property(x=>x.Amount).HasColumnName("amount").HasPrecision(12,2);
            e.Property(x=>x.SourceFileId).HasColumnName("source_file_id");
        });
        m.Entity<ImportPostingEntity>(e=>{
            e.ToTable("v2_import_posting");e.HasKey(x=>x.Id);
            e.Property(x=>x.Id).HasColumnName("id");
            e.Property(x=>x.SourceFileId).HasColumnName("source_file_id");
            e.Property(x=>x.Hash).HasColumnName("file_hash");
            e.Property(x=>x.Kind).HasColumnName("kind");
            e.Property(x=>x.ScopeId).HasColumnName("scope_id");
            e.Property(x=>x.RowKey).HasColumnName("row_key");
            e.Property(x=>x.LedgerEntryId).HasColumnName("ledger_entry_id");
            e.Property(x=>x.TaxEntryId).HasColumnName("tax_entry_id");
            e.HasIndex(x=>new {x.Hash,x.Kind,x.ScopeId,x.RowKey}).IsUnique();
        });
    }
}
