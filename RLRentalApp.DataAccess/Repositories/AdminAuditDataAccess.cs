using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class AdminAuditDataAccess(RentalDbContext db) : IAdminAuditDataAccess
{
    public async Task<IReadOnlyList<AdminAuditDto>> GetAsync(CancellationToken ct) =>
        await db.AdminAuditEntries.AsNoTracking().OrderByDescending(a=>a.ChangedAt).ThenByDescending(a=>a.Id)
            .Select(a=>new AdminAuditDto(a.Id,a.EntityType,a.EntityId,a.Action,a.ActorName,a.ChangedAt,a.Reason,a.BeforeJson,a.AfterJson)).ToListAsync(ct);
    public async Task<IReadOnlyList<LedgerAuditDto>> GetLedgerAsync(CancellationToken ct) =>
        await db.AuditEntries.AsNoTracking().OrderByDescending(a=>a.ChangedAt).ThenByDescending(a=>a.Id)
            .Select(a=>new LedgerAuditDto(a.Id,a.LedgerEntryId,a.Action,a.ActorName,a.ChangedAt,a.Reason,a.BeforeJson,a.AfterJson,a.LeaseId)).ToListAsync(ct);
}
