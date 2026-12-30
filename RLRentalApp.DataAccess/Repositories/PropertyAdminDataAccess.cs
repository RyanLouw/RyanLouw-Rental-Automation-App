using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class PropertyAdminDataAccess(RentalDbContext db, AdminWriteService writer) : IPropertyAdminDataAccess
{
    public async Task<IReadOnlyList<PropertyDto>> GetAsync(CancellationToken ct) =>
        await db.Properties.AsNoTracking().OrderByDescending(p=>p.IsActive).ThenBy(p=>p.Name)
            .Select(p=>new PropertyDto(p.Id,p.Name,p.AddressLine1,p.AddressLine2,p.Notes,p.IsActive,p.Version,DateOnly.FromDateTime(p.CreatedAt),p.RentTrackingStart)).ToListAsync(ct);

    public Task<AdminResultDto> SaveAsync(PropertyRequest request, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var isNew = request.Id == 0;
            var item = isNew ? new PropertyEntity { IsActive=true } : await db.Properties.SingleOrDefaultAsync(p=>p.Id==request.Id,ct);
            if (item is null || (!isNew && item.Version!=request.Version)) return new(false,"Property not found or changed. Reload.");
            var before = isNew ? null : AdminWriteService.Snapshot(item);
            item.Name=request.Name; item.AddressLine1=request.AddressLine1; item.AddressLine2=request.AddressLine2; item.Notes=request.Notes; item.RentTrackingStart=request.RentTrackingStart;
            if (isNew) db.Properties.Add(item); else item.Version++;
            await db.SaveChangesAsync(ct);
            writer.Audit("Property",item.Id,isNew?"Create":"Update",context,before,item);
            return new(true,"Property saved.",item.Id);
        },ct);

    public Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, DateOnly today, AdminChangeContextDto context, CancellationToken ct) =>
        writer.RunAsync(async () =>
        {
            var item = await db.Properties.SingleOrDefaultAsync(p=>p.Id==request.Id,ct);
            if (item is null || item.Version!=request.Version) return new(false,"Property not found or changed. Reload.");
            if (request.Archive && await db.Leases.AnyAsync(l=>l.PropertyId==item.Id && (l.EndDate==null || l.EndDate>=today),ct))
                return new(false,"End current and future leases before archiving this property.");
            if (item.IsActive == !request.Archive) return new(true,"Property already has that status.",item.Id);
            var before=AdminWriteService.Snapshot(item);
            item.IsActive=!request.Archive; item.Version++;
            writer.Audit("Property",item.Id,request.Archive?"Archive":"Restore",context,before,item);
            return new(true,request.Archive?"Property archived; history retained.":"Property restored.",item.Id);
        },ct);
}
