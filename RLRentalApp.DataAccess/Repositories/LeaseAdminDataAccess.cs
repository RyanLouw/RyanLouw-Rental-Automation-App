using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class LeaseAdminDataAccess(RentalDbContext db, AdminWriteService writer) : ILeaseAdminDataAccess
{
    public async Task<IReadOnlyList<LeaseAdminDto>> GetAsync(DateOnly today, CancellationToken ct) =>
        await (from lease in db.Leases.AsNoTracking()
               join property in db.Properties.AsNoTracking() on lease.PropertyId equals property.Id
               join tenant in db.Tenants.AsNoTracking() on lease.TenantId equals tenant.Id
               orderby property.Name, lease.StartDate descending
               select new LeaseAdminDto(lease.Id,property.Id,tenant.Id,property.Name,tenant.FullName,lease.StartDate,
                   lease.EndDate,lease.Notes,lease.Version,db.RentRates.Where(r=>r.LeaseId==lease.Id && r.EffectiveFrom<=today)
                       .OrderByDescending(r=>r.EffectiveFrom).ThenByDescending(r=>r.Id).Select(r=>(decimal?)r.Amount).FirstOrDefault())).ToListAsync(ct);

    public async Task<IReadOnlyList<LeaseRateHistoryDto>> GetRatesAsync(int leaseId, CancellationToken ct) =>
        await db.RentRates.AsNoTracking().Where(r=>r.LeaseId==leaseId).OrderByDescending(r=>r.EffectiveFrom)
            .Select(r=>new LeaseRateHistoryDto(r.Id,r.EffectiveFrom,r.Amount,r.Notes)).ToListAsync(ct);

    public Task<AdminResultDto> StartAsync(StartLeaseRequest request, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            if (!await db.Properties.AnyAsync(p=>p.Id==request.PropertyId && p.IsActive,ct) ||
                !await db.Tenants.AnyAsync(t=>t.Id==request.TenantId && t.IsActive,ct))
                return new(false,"Choose an active property and active tenant.");
            if (await OverlapsAsync(request.PropertyId,0,request.StartDate,request.EndDate,ct))
                return new(false,"This property already has a lease covering those dates.");
            var lease=new LeaseEntity { PropertyId=request.PropertyId,TenantId=request.TenantId,
                StartDate=request.StartDate,EndDate=request.EndDate,Notes=request.Notes,OpeningOutstanding=0 };
            db.Leases.Add(lease);
            await db.SaveChangesAsync(ct);
            var rate=new RentRateEntity { LeaseId=lease.Id,EffectiveFrom=lease.StartDate,Amount=request.MonthlyRent,Notes="Initial agreed rent" };
            db.RentRates.Add(rate);
            await db.SaveChangesAsync(ct);
            writer.Audit("Lease",lease.Id,"Start",context,null,new { Lease=lease, InitialRate=rate });
            return new(true,"Lease started. Rent rate recorded; no rent was posted automatically.",lease.Id);
        },ct);

    public Task<AdminResultDto> ChangeEndAsync(LeaseDateRequest request, bool renewal, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var lease=await db.Leases.SingleOrDefaultAsync(l=>l.Id==request.Id,ct);
            if (lease is null || lease.Version!=request.Version) return new(false,"Lease not found or changed. Reload.");
            if (request.EndDate<lease.StartDate) return new(false,"The end date cannot precede the start date.");
            if (renewal)
            {
                if (lease.EndDate is null || request.EndDate<=lease.EndDate) return new(false,"Renewal requires a later end date on a fixed-term lease.");
                if (!await db.Properties.AnyAsync(p=>p.Id==lease.PropertyId && p.IsActive,ct) ||
                    !await db.Tenants.AnyAsync(t=>t.Id==lease.TenantId && t.IsActive,ct))
                    return new(false,"Restore archived property/tenant before renewing.");
            }
            else if (lease.EndDate is { } old && request.EndDate>old)
                return new(false,"Use Renew lease to extend an existing end date.");
            if (await OverlapsAsync(lease.PropertyId,lease.Id,lease.StartDate,request.EndDate,ct))
                return new(false,"The proposed dates overlap another lease for this property.");
            if (lease.EndDate==request.EndDate) return new(true,"Lease already has that end date.",lease.Id);
            var before=AdminWriteService.Snapshot(lease);
            lease.EndDate=request.EndDate; lease.Version++;
            writer.Audit("Lease",lease.Id,renewal?"Renew":"End",context,before,lease);
            return new(true,renewal?"Lease renewed; historical ledger preserved.":"Lease end date saved; final payments and services remain available.",lease.Id);
        },ct);

    public Task<AdminResultDto> AddRateAsync(RentRateRequest request, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var lease=await db.Leases.SingleOrDefaultAsync(l=>l.Id==request.LeaseId,ct);
            if (lease is null || request.EffectiveFrom<lease.StartDate ||
                (lease.EndDate is { } end && request.EffectiveFrom>end)) return new(false,"Rate effective date must be within the lease.");
            if (await db.RentRates.AnyAsync(r=>r.LeaseId==lease.Id && r.EffectiveFrom==request.EffectiveFrom,ct))
                return new(false,"A rent rate already exists on that date. Do not duplicate it.");
            // A rent-rate entry is an agreement change, not a monthly statement transaction.
            var rate=new RentRateEntity { LeaseId=lease.Id,EffectiveFrom=request.EffectiveFrom,Amount=request.MonthlyRent,Notes=context.Reason };
            db.RentRates.Add(rate);
            await db.SaveChangesAsync(ct);
            writer.Audit("Lease",lease.Id,"RentRate",context,null,rate);
            return new(true,"New rental rate saved. Previously posted rent is unchanged.",lease.Id);
        },ct);

    private Task<bool> OverlapsAsync(int propertyId,int exceptId,DateOnly start,DateOnly? end,CancellationToken ct) =>
        db.Leases.AnyAsync(l=>l.PropertyId==propertyId && l.Id!=exceptId &&
            (l.EndDate==null || l.EndDate>=start) && (end==null || l.StartDate<=end),ct);
}
