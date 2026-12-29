using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;
public sealed class SupplierTemplateDataAccess(RentalDbContext db,AdminWriteService writer):ISupplierTemplateDataAccess
{
    private static SupplierTemplateDto Map(SupplierTemplateEntity e)=>new(e.Id,e.PropertyId,e.Name,e.SupplierType,e.Active,e.Version,
        JsonSerializer.Deserialize<List<SupplierRuleDto>>(e.RulesJson)??[]);

    public async Task<IReadOnlyList<SupplierTemplateDto>> ListAsync(int propertyId,CancellationToken ct)=>
        (await db.Set<SupplierTemplateEntity>().AsNoTracking().Where(t=>t.PropertyId==propertyId).OrderBy(t=>t.SupplierType).ThenBy(t=>t.Name).ToListAsync(ct)).Select(Map).ToList();

    public Task<AdminResultDto> SaveAsync(SupplierTemplateDto template,AdminChangeContextDto context,CancellationToken ct)=>writer.RunAsync(()=>SaveWithinTransactionAsync(template,context,ct),ct);

    internal async Task<AdminResultDto> SaveWithinTransactionAsync(SupplierTemplateDto template,AdminChangeContextDto context,CancellationToken ct)
    {
        if(!await db.Properties.AnyAsync(p=>p.Id==template.PropertyId,ct))return new(false,"Property not found.");
        var row=template.Id==0?null:await db.Set<SupplierTemplateEntity>().SingleOrDefaultAsync(t=>t.Id==template.Id&&t.PropertyId==template.PropertyId,ct);
        if(template.Id!=0&&(row is null||row.Version!=template.Version))return new(false,"Template changed or was not found. Reload and try again.");
        if(await db.Set<SupplierTemplateEntity>().AnyAsync(t=>t.PropertyId==template.PropertyId&&t.Id!=template.Id&&t.Name.ToLower()==template.Name.ToLower(),ct))
            return new(false,"A template with this name already exists for the property.");
        var before=row is null?null:AdminWriteService.Snapshot(Map(row));
        if(row is null){row=new(){PropertyId=template.PropertyId};db.Add(row);}
        row.Name=template.Name;row.SupplierType=template.SupplierType;row.Active=template.Active;row.Version++;
        row.RulesJson=JsonSerializer.Serialize(template.Rules);
        await db.SaveChangesAsync(ct);
        writer.Audit("SupplierTemplate",row.Id,template.Id==0?"Create":"Update",context,before,Map(row));
        return new(true,"Supplier template saved.",row.Id);
    }

    public async Task<IReadOnlyList<SupplierHistoryDto>> HistoryAsync(int propertyId,DateOnly fromDate,DateOnly toExclusive,CancellationToken ct)
    {
        var tenant=await (from e in db.LedgerEntries.AsNoTracking()
            join l in db.Leases.AsNoTracking() on e.LeaseId equals l.Id
            where l.PropertyId==propertyId&&e.DeletedAt==null&&e.EntryDate>=fromDate&&e.EntryDate<toExclusive&&
                (e.EntryType=="Service"||e.EntryType=="Credit")
            select new SupplierHistoryDto(e.EntryDate,e.Description,e.EntryType,e.Amount)).ToListAsync(ct);
        var owner=await db.TaxEntries.AsNoTracking().Where(e=>e.PropertyId==propertyId&&e.Date>=fromDate&&e.Date<toExclusive)
            .Select(e=>new SupplierHistoryDto(e.Date,e.Description,e.EntryType,e.Amount)).ToListAsync(ct);
        return tenant.Concat(owner).ToList();
    }
}
