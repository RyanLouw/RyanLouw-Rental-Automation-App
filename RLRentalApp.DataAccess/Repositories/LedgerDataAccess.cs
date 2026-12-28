using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class LedgerDataAccess(RentalDbContext db) : ILedgerDataAccess
{
    private IQueryable<LeaseDto> LeaseQuery(int? leaseId = null) =>
        from lease in db.Leases.AsNoTracking()
        join tenant in db.Tenants.AsNoTracking() on lease.TenantId equals tenant.Id
        join property in db.Properties.AsNoTracking() on lease.PropertyId equals property.Id
        where leaseId == null || lease.Id == leaseId
        orderby property.Name, lease.StartDate, lease.Id
        select new LeaseDto(lease.Id, tenant.Id, tenant.FullName, property.Name,
            lease.StartDate, lease.EndDate, lease.OpeningOutstanding ?? tenant.CurrentAmountOutstanding,
            (property.AddressLine1 ?? "") + " " + (property.AddressLine2 ?? ""), tenant.PaymentReference, property.Id);

    public async Task<IReadOnlyList<LeaseDto>> GetLeasesAsync(CancellationToken ct) =>
        await LeaseQuery().ToListAsync(ct);

    public async Task<LeaseLedgerDto?> GetLeaseLedgerAsync(int leaseId, CancellationToken ct)
    {
        var lease = await LeaseQuery(leaseId).SingleOrDefaultAsync(ct);
        if (lease is null) return null;

        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.LeaseId == leaseId && e.DeletedAt == null)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.Id)
            .Select(e => new LedgerEntryDto(e.Id, e.EntryDate, e.EntryType, e.Description, e.Amount, e.SourceTable, e.Reference, e.Version, e.SourceFileId))
            .ToListAsync(ct);
        var rates = await db.RentRates.AsNoTracking().Where(r => r.LeaseId == leaseId)
            .OrderBy(r => r.EffectiveFrom).ThenBy(r => r.Id)
            .Select(r => new RentRateDto(r.EffectiveFrom, r.Amount)).ToListAsync(ct);
        return new(lease, entries, rates);
    }
}
