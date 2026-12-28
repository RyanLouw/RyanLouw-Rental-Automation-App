using System.Text.Json;
using System.Data;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class LedgerEditorDataAccess(RentalDbContext db, ILedgerDataAccess ledgerReader, LedgerCaptureWriter writer) : ILedgerEditorDataAccess
{
    public async Task<IReadOnlyList<LedgerAuditDto>> GetHistoryAsync(int leaseId, CancellationToken ct) =>
        await db.AuditEntries.AsNoTracking().Where(a => a.LeaseId == leaseId)
            .OrderByDescending(a => a.ChangedAt).ThenByDescending(a => a.Id)
            .Select(a => new LedgerAuditDto(a.Id, a.LedgerEntryId, a.Action, a.ActorName, a.ChangedAt, a.Reason, a.BeforeJson, a.AfterJson, a.LeaseId))
            .ToListAsync(ct);

    public async Task<LedgerSaveResultDto> SaveAsync(LedgerEditBatchDto batch, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(batch.RequireUniqueRentMonth?IsolationLevel.Serializable:IsolationLevel.ReadCommitted,ct);
        try
        {
            var lease = await db.Leases.AsNoTracking().SingleOrDefaultAsync(l => l.Id == batch.LeaseId, ct);
            if (lease is null) return new(false, "Lease not found.");
            if(batch.RequireUniqueRentMonth)
            {
                var rent=batch.Changes.Single();
                var month=new DateOnly(rent.Date.Year,rent.Date.Month,1);
                var next=month.AddMonths(1);
                if(rent.Date<lease.StartDate||(lease.EndDate.HasValue&&rent.Date>lease.EndDate.Value)) return new(false,"Rent date is outside the lease.");
                if(await db.LedgerEntries.AnyAsync(e=>e.LeaseId==lease.Id&&e.DeletedAt==null&&e.EntryType.ToLower()=="rent"&&e.EntryDate>=month&&e.EntryDate<next,ct))
                    return new(false,"Rent is already posted for this month. Correct the existing entry in the admin ledger.");
            }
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
                    var row = await writer.AddAsync(lease, change, batch.Timestamp, ct);
                    audit.Add((row, change.Action, null));
                }
                else
                {
                    var row = existing[change.Id!.Value];
                    var before = Snapshot(row);
                    if (change.Action == LedgerChangeAction.Delete)
                        row.DeletedAt = batch.Timestamp;
                    else
                        LedgerCaptureWriter.Apply(row, change, batch.Timestamp);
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
        catch (PostgresException e) when (e.SqlState=="40001")
        {
            return new(false,"Concurrent rental changes. Reload before retrying.",true);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException pg && pg.SqlState=="40001")
        {
            return new(false,"Concurrent rental changes. Reload before retrying.",true);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return new(false, "A transaction changed while saving. Reload before retrying.", true);
        }
    }

    private static string Snapshot(LedgerEntryEntity row) => JsonSerializer.Serialize(new
    {
        row.Id, row.LeaseId, row.EntryDate, row.EntryType, row.Description, row.Amount,
        row.Reference, row.SourceTable, row.SourceId, row.SourceFileId, row.Version, row.DeletedAt
    });
}

file static class LedgerDateExtensions
{
    public static DateTime ToUnspecified(this DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
}
