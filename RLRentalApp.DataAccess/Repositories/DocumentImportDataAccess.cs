using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;
public sealed class DocumentImportDataAccess(RentalDbContext db,AdminWriteService writer,LedgerCaptureWriter ledger,TaxDataAccess tax,DocumentStorageDataAccess storage) : IDocumentImportDataAccess
{
    public async Task<long> StageAsync(ImportDocumentDto doc,byte[] content,CancellationToken ct)
    {
        var row=new SourceFileEntity{FileName=doc.FileName,ContentType="application/pdf",Hash=doc.Hash,Kind=doc.Kind,Status="Review",
            RawText=doc.RawText,Content=content,PropertyId=doc.PropertyId,LeaseId=doc.LeaseId,Month=doc.Month,ActorId=doc.ActorId,Candidates=JsonSerializer.Serialize(doc.Candidates)};
        db.SourceFiles.Add(row);await db.SaveChangesAsync(ct);return row.Id;
    }
    public async Task<ImportDocumentDto?> GetAsync(long id,string actorId,CancellationToken ct)
    {
        var e=await db.SourceFiles.AsNoTracking().Where(x=>x.Id==id&&x.ActorId==actorId&&x.Content!=null)
            .Select(x=>new {x.Id,x.FileName,x.Kind,x.PropertyId,x.LeaseId,x.Month,x.RawText,x.Candidates,x.ActorId,x.Hash}).SingleOrDefaultAsync(ct);
        if(e is null||e.PropertyId is null||e.Month is null||e.Hash is null||e.Kind is null) return null;
        return new(e.Id,e.FileName,e.Kind,e.PropertyId.Value,e.LeaseId,e.Month.Value,e.RawText??"",
            JsonSerializer.Deserialize<List<ImportCandidateDto>>(e.Candidates??"[]")??[],e.ActorId??"",e.Hash);
    }
    public async Task<ImportFileDto?> GetFileAsync(long id,CancellationToken ct)=>
        await db.SourceFiles.AsNoTracking().Where(x=>x.Id==id&&x.Content!=null).Select(x=>new ImportFileDto(x.FileName,x.Content!)).SingleOrDefaultAsync(ct);
    public async Task<ImportSaveResultDto> SaveAsync(ImportBatchDto batch,CancellationToken ct)
    {
        var doc=batch.Document;
        var scope=doc.Kind=="Payment"?0:doc.PropertyId;
        var result=await writer.RunAsync(async()=>{
            var source=await db.SourceFiles.SingleOrDefaultAsync(x=>x.Id==doc.Id&&x.ActorId==batch.Actor.Id,ct);
            if(source is null) return new(false,"Original PDF not found.");
            var keys=batch.Rows.Select(x=>x.Key).ToArray();
            if(await db.ImportPostings.AnyAsync(x=>x.Hash==doc.Hash&&x.Kind==doc.Kind&&x.ScopeId==scope&&keys.Contains(x.RowKey),ct))
                return new(false,"At least one selected source row has already been imported. Deselect the duplicate or correct the existing ledger entry.");
            var lease=doc.Kind=="Tax"?null:await db.Leases.SingleOrDefaultAsync(l=>l.Id==doc.LeaseId&&l.PropertyId==doc.PropertyId,ct);
            if(doc.Kind!="Tax"&&lease is null) return new(false,"The property's contract is no longer available.");
            var context=new AdminChangeContextDto(batch.Actor,batch.ChangedAt,batch.Reason);
            foreach(var row in batch.Rows)
            {
                var posting=new ImportPostingEntity{SourceFileId=doc.Id,Hash=doc.Hash,Kind=doc.Kind,ScopeId=scope,RowKey=row.Key};
                if(doc.Kind=="Tax")
                {
                    var entry=await tax.AddWithinTransactionAsync(doc.PropertyId,row.Date,row.Description,row.EntryType,row.Amount,doc.Id,context,ct);
                    posting.TaxEntryId=entry.Id;
                }
                else
                {
                    var negative=row.EntryType is "Payment" or "Credit";
                    var change=new LedgerChangeDto(LedgerChangeAction.Add,null,0,row.Date,row.EntryType,
                        row.EntryType=="Payment"?"Payment received":row.Description,negative?-row.Amount:row.Amount,
                        row.EntryType=="Payment"?row.Description:null);
                    var entry=await ledger.AddAsync(lease!,change,batch.ChangedAt,ct,doc.Id);
                    await db.SaveChangesAsync(ct);
                    db.AuditEntries.Add(new LedgerAuditEntity{LeaseId=lease!.Id,LedgerEntryId=entry.Id,Action="Add",ActorId=batch.Actor.Id,
                        ActorName=batch.Actor.Name,ChangedAt=batch.ChangedAt,Reason=batch.Reason,AfterJson=JsonSerializer.Serialize(entry)});
                    posting.LedgerEntryId=entry.Id;
                }
                db.ImportPostings.Add(posting);
            }
            source.Status="Imported";
            await storage.EnqueueAsync(source,doc.Kind=="Payment"?"Bank statements":"Supplier invoices",ct);
            return new(true,$"Saved {batch.Rows.Count} reviewed {doc.Kind.ToLowerInvariant()} row(s). Original PDF retained.");
        },ct);
        return new(result.Success,result.Message,result.Success?batch.Rows.Count:0);
    }
}
