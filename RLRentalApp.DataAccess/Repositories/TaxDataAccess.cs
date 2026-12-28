using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;
public sealed class TaxDataAccess(RentalDbContext db,AdminWriteService writer) : ITaxDataAccess
{
    public async Task<IReadOnlyList<TaxEntryDto>> GetAsync(int propertyId,DateOnly from,DateOnly toExclusive,CancellationToken ct)=>
        await db.TaxEntries.AsNoTracking().Where(t=>t.PropertyId==propertyId&&t.Date>=from&&t.Date<toExclusive)
            .OrderBy(t=>t.Date).ThenBy(t=>t.Id).Select(t=>new TaxEntryDto(t.Id,t.PropertyId,t.Date,t.Description,t.EntryType,t.Amount,t.SourceFileId)).ToListAsync(ct);

    public async Task<ImportSaveResultDto> AddAsync(TaxCaptureRequest request,AdminChangeContextDto context,CancellationToken ct)
    {
        var saved=await writer.RunAsync(async()=>{
            if(!await db.Properties.AnyAsync(p=>p.Id==request.PropertyId,ct)) return new(false,"Property not found.");
            await AddWithinTransactionAsync(request.PropertyId,request.Date,request.Description,request.EntryType,request.Amount,null,context,ct);
            return new(true,"Tax record saved.");
        },ct);
        return new(saved.Success,saved.Message,saved.Success?1:0);
    }

    internal async Task<PropertyTaxEntryEntity> AddWithinTransactionAsync(int propertyId,DateOnly date,string description,string type,decimal amount,long? sourceId,AdminChangeContextDto context,CancellationToken ct)
    {
        var entry=new PropertyTaxEntryEntity {PropertyId=propertyId,Date=date,Description=description,EntryType=type,
            Amount=type=="Expense"?-Math.Abs(amount):Math.Abs(amount),SourceFileId=sourceId};
        db.TaxEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        writer.Audit("PropertyTax",propertyId,"Create",context,null,entry);
        return entry;
    }
}
