using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;
namespace RLRentalApp.DataAccess.Repositories;
public sealed class LedgerCaptureWriter(RentalDbContext db)
{
    internal async Task<LedgerEntryEntity> AddAsync(LeaseEntity lease, LedgerChangeDto change, DateTimeOffset timestamp, CancellationToken ct,long? sourceFileId=null)
    {
        var source=new ManualEntryEntity { LeaseId=lease.Id,EntryDate=change.Date,EntryType=change.EntryType,Description=change.Description,Amount=change.Amount,Notes=change.Reference };
        db.ManualEntries.Add(source);
        await db.SaveChangesAsync(ct);
        var row=new LedgerEntryEntity { LeaseId=lease.Id,PropertyId=lease.PropertyId,TenantId=lease.TenantId,
            SourceTable="manual_statement_entry",SourceId=source.Id,SourceFileId=sourceFileId };
        Apply(row,change,timestamp);
        db.LedgerEntries.Add(row);
        return row;
    }
    internal static void Apply(LedgerEntryEntity row,LedgerChangeDto change,DateTimeOffset timestamp)
    {
        row.EntryDate=change.Date;row.EntryType=change.EntryType;row.Description=change.Description;
        row.Amount=change.Amount;row.Reference=change.Reference;row.UpdatedAt=DateTime.SpecifyKind(timestamp.UtcDateTime,DateTimeKind.Unspecified);
    }
}
