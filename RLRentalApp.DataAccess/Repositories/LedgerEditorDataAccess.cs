using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class LedgerEditorDataAccess(RentalDbContext db, ILedgerDataAccess ledgerReader) : ILedgerEditorDataAccess
{
    public async Task<IReadOnlyList<LedgerAuditDto>> GetHistoryAsync(int leaseId, CancellationToken ct) =>
        await db.AuditEntries.AsNoTracking().Where(a => a.LeaseId == leaseId)
            .OrderByDescending(a => a.ChangedAt).ThenByDescending(a => a.Id)
            .Select(a => new LedgerAuditDto(a.Id, a.LedgerEntryId, a.Action, a.ActorName, a.ChangedAt, a.Reason, a.BeforeJson, a.AfterJson, a.LeaseId))
            .ToListAsync(ct);

    public async Task<LedgerSaveResultDto> SaveAsync(LedgerEditBatchDto batch, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var lease = await db.Leases.AsNoTracking().SingleOrDefaultAsync(l => l.Id == batch.LeaseId, ct);
            if (lease is null) return new(false, "Lease not found.");
            var ids = batch.Changes.Where(c => c.Id.HasValue).Select(c => c.Id!.Value).ToArray();
            var existing = await db.LedgerEntries.Where(e => e.LeaseId == batch.LeaseId && e.DeletedAt == null &&
                ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
            if (batch.Changes.Any(c => c.Id.HasValue &&
                (!existing.TryGetValue(c.Id.Value, out var entity) || entity.Version != c.Version)))
                return new(false, "A transaction was changed or deleted. Reload before saving.", true);

            var audit = new List<(LedgerEntryEntity Row, LedgerChangeAction Action, string? Before)>();
            foreach (var change in batch.Changes)
            {
                if (change.Action == LedgerChangeAction.Add)
                {
                    var row = await AddAsync(lease, change, batch.Timestamp, ct);
                    audit.Add((row, change.Action, null));
                }
                else
                {
                    var row = existing[change.Id!.Value];
                    var before = Snapshot(row);
                    if (change.Action == LedgerChangeAction.Delete)
                        row.DeletedAt = batch.Timestamp;
                    else
                        Apply(row, change, batch.Timestamp);
                    row.UpdatedAt = batch.Timestamp.UtcDateTime.ToUnspecified();
                    row.Version++;
                    audit.Add((row, change.Action, before));
                }
            }

            await db.SaveChangesAsync(ct);
            foreach (var item in audit)
                db.AuditEntries.Add(new LedgerAuditEntity
                {
                    LeaseId = batch.LeaseId, LedgerEntryId = item.Row.Id, Action = item.Action.ToString(),
                    ActorId = batch.Actor.Id, ActorName = batch.Actor.Name, ChangedAt = batch.Timestamp,
                    Reason = batch.Reason, BeforeJson = item.Before, AfterJson = Snapshot(item.Row)
                });
            await db.SaveChangesAsync(ct);
            // Read the results while the transaction is still open so the editor can refresh atomically.
            var updated = await ledgerReader.GetLeaseLedgerAsync(batch.LeaseId, ct);
            await transaction.CommitAsync(ct);
            return new(true, $"Saved {audit.Count} transaction change(s).", Saved: audit.Count, Entries: updated?.Entries);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return new(false, "A transaction changed while saving. Reload before retrying.", true);
        }
    }

    private async Task<LedgerEntryEntity> AddAsync(LeaseEntity lease, LedgerChangeDto change, DateTimeOffset timestamp, CancellationToken ct)
    {
        // Original capture is a separate immutable source record. Later corrections are posted
        // to statement_sdt and audited, rather than altering the original receipt/rent agreement.
        var source = new ManualEntryEntity
        {
            LeaseId = lease.Id, EntryDate = change.Date, EntryType = change.EntryType,
            Description = change.Description, Amount = change.Amount, Notes = change.Reference
        };
        db.ManualEntries.Add(source);
        await db.SaveChangesAsync(ct);
        var row = new LedgerEntryEntity
        {
            LeaseId = lease.Id, PropertyId = lease.PropertyId, TenantId = lease.TenantId,
            SourceTable = "manual_statement_entry", SourceId = source.Id
        };
        Apply(row, change, timestamp);
        db.LedgerEntries.Add(row);
        return row;
    }

    private static void Apply(LedgerEntryEntity row, LedgerChangeDto change, DateTimeOffset timestamp)
    {
        row.EntryDate = change.Date;
        row.EntryType = change.EntryType;
        row.Description = change.Description;
        row.Amount = change.Amount;
        row.Reference = change.Reference;
        row.UpdatedAt = timestamp.UtcDateTime.ToUnspecified();
    }

    private static string Snapshot(LedgerEntryEntity row) => JsonSerializer.Serialize(new
    {
        row.Id, row.LeaseId, row.EntryDate, row.EntryType, row.Description, row.Amount,
        row.Reference, row.SourceTable, row.SourceId, row.Version, row.DeletedAt
    });
}

file static class LedgerDateExtensions
{
    public static DateTime ToUnspecified(this DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
}
