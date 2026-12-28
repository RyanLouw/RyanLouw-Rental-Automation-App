using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class TenantAdminDataAccess(RentalDbContext db, AdminWriteService writer) : ITenantAdminDataAccess
{
    public async Task<IReadOnlyList<TenantDto>> GetAsync(CancellationToken ct) =>
        await db.Tenants.AsNoTracking().OrderByDescending(t=>t.IsActive).ThenBy(t=>t.FullName)
            .Select(t=>new TenantDto(t.Id,t.FullName,t.Email,t.Phone,t.PaymentReference,t.Notes,t.IsActive,t.DepositHeld,t.Version)).ToListAsync(ct);

    public Task<AdminResultDto> SaveAsync(TenantRequest request, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var isNew=request.Id==0;
            var item=isNew ? new TenantEntity { IsActive=true } : await db.Tenants.SingleOrDefaultAsync(t=>t.Id==request.Id,ct);
            if (item is null || (!isNew && item.Version!=request.Version)) return new(false,"Tenant not found or changed. Reload.");
            var before=isNew?null:AdminWriteService.Snapshot(item);
            item.FullName=request.FullName; item.Email=request.Email; item.Phone=request.Phone;
            item.PaymentReference=request.PaymentReference; item.DepositHeld=request.DepositHeld; item.Notes=request.Notes;
            if (isNew) db.Tenants.Add(item); else item.Version++;
            await db.SaveChangesAsync(ct);
            writer.Audit("Tenant",item.Id,isNew?"Create":"Update",context,before,item);
            return new(true,"Tenant saved.",item.Id);
        },ct);

    public Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, DateOnly today, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var item=await db.Tenants.SingleOrDefaultAsync(t=>t.Id==request.Id,ct);
            if (item is null || item.Version!=request.Version) return new(false,"Tenant not found or changed. Reload.");
            if (request.Archive && await db.Leases.AnyAsync(l=>l.TenantId==item.Id && (l.EndDate==null || l.EndDate>=today),ct))
                return new(false,"End current and future leases before archiving this tenant.");
            if (item.IsActive==!request.Archive) return new(true,"Tenant already has that status.",item.Id);
            var before=AdminWriteService.Snapshot(item);
            item.IsActive=!request.Archive; item.Version++;
            writer.Audit("Tenant",item.Id,request.Archive?"Archive":"Restore",context,before,item);
            return new(true,request.Archive?"Tenant archived; all financial history retained.":"Tenant restored.",item.Id);
        },ct);
}
