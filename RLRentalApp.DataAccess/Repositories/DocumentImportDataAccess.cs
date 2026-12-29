using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;
public sealed class DocumentImportDataAccess(RentalDbContext db,AdminWriteService writer,LedgerCaptureWriter ledger,TaxDataAccess tax,DocumentStorageDataAccess storage,SupplierTemplateDataAccess supplierTemplates) : IDocumentImportDataAccess
{
    public async Task<long> StageAsync(ImportDocumentDto doc,byte[] content,CancellationToken ct)
    {
        var row=new SourceFileEntity{FileName=doc.FileName,ContentType="application/pdf",Hash=doc.Hash,Kind=doc.Kind,Status="Review",
            RawText=doc.RawText,Content=content,PropertyId=doc.PropertyId,LeaseId=doc.LeaseId,Month=doc.Month,ActorId=doc.ActorId,Candidates=JsonSerializer.Serialize(doc.Candidates),SupplierSnapshot=doc.Template is null?null:JsonSerializer.Serialize(doc.Template),SupplierNotices=doc.Notices is null?null:JsonSerializer.Serialize(doc.Notices)};
        db.SourceFiles.Add(row);await db.SaveChangesAsync(ct);return row.Id;
    }
    public async Task<ImportDocumentDto?> GetAsync(long id,string actorId,CancellationToken ct)
    {
        var e=await db.SourceFiles.AsNoTracking().Where(x=>x.Id==id&&x.ActorId==actorId&&x.Content!=null)
            .Select(x=>new {x.Id,x.FileName,x.Kind,x.PropertyId,x.LeaseId,x.Month,x.RawText,x.Candidates,x.ActorId,x.Hash,x.SupplierSnapshot,x.SupplierNotices}).SingleOrDefaultAsync(ct);
        if(e is null||e.PropertyId is null||e.Month is null||e.Hash is null||e.Kind is null) return null;
        return new(e.Id,e.FileName,e.Kind,e.PropertyId.Value,e.LeaseId,e.Month.Value,e.RawText??"",
            JsonSerializer.Deserialize<List<ImportCandidateDto>>(e.Candidates??"[]")??[],e.ActorId??"",e.Hash,e.SupplierSnapshot is null?null:JsonSerializer.Deserialize<SupplierTemplateDto>(e.SupplierSnapshot),e.SupplierNotices is null?null:JsonSerializer.Deserialize<List<string>>(e.SupplierNotices));
    }
    public async Task<ImportFileDto?> GetFileAsync(long id,CancellationToken ct)=>
        await db.SourceFiles.AsNoTracking().Where(x=>x.Id==id&&x.Content!=null).Select(x=>new ImportFileDto(x.FileName,x.Content!)).SingleOrDefaultAsync(ct);
    public async Task<IReadOnlyList<string>> ImportedKeysAsync(ImportDocumentDto document,CancellationToken ct)
    {
        var hash=document.Hash;var propertyId=document.PropertyId;var kind=document.Kind;
        var stable=document.Candidates.Where(c=>c.Key.StartsWith(RLRentalApp.Core.Services.SupplierStatementReader.InvoiceKeyPrefix,StringComparison.Ordinal))
            .Select(c=>c.Key).Distinct().ToArray();
        var existing=await db.ImportPostings.AsNoTracking().Where(x=>kind=="Payment"?x.Kind=="Payment"&&x.ScopeId==0&&x.Hash==hash:
            (x.Kind=="Service"||x.Kind=="Tax"||x.Kind=="Supplier")&&x.ScopeId==propertyId&&(x.Hash==hash||stable.Contains(x.RowKey)))
            .Select(x=>new {x.Hash,x.RowKey}).Distinct().ToListAsync(ct);
        var keys=existing.Select(x=>x.RowKey).ToHashSet();
        // Previously imported PDFs used line numbers, not invoice IDs. Map exact-file legacy rows to new keys.
        var sameFile=existing.Where(x=>x.Hash==hash).Select(x=>x.RowKey).ToHashSet();
        foreach(var c in document.Candidates)
            if(c.LegacyKey is not null&&sameFile.Contains(c.LegacyKey))keys.Add(c.Key);
        return keys.ToList();
    }

    public async Task<ImportSaveResultDto> SaveAsync(ImportBatchDto batch,CancellationToken ct)
    {
        var result=await writer.RunAsync(()=>SaveWithinTransactionAsync(batch,ct),ct);
        return new(result.Success,result.Message,result.Success?batch.Rows.Count:0);
    }

    public async Task<ImportSaveResultDto> SaveSupplierBatchAsync(IReadOnlyList<SupplierBatchItemDto> items,AdminChangeContextDto context,CancellationToken ct)
    {
        var result=await writer.RunAsync(async()=>{
            var saved=0;var learned=0;
            foreach(var item in items)
            {
                var posting=item.Posting;
                if(item.LearnedTemplate is { } template)
                {
                    var update=await supplierTemplates.SaveWithinTransactionAsync(template,context,ct);
                    if(!update.Success)return update;
                    learned++;
                    if(posting is not null)posting=posting with {Document=posting.Document with {Template=template with {Id=update.Id!.Value,Version=template.Version+1}}};
                }
                if(posting is not null)
                {
                    var entry=await SaveWithinTransactionAsync(posting,ct);
                    if(!entry.Success)return entry;
                    await db.SaveChangesAsync(ct);
                    saved+=posting.Rows.Count;
                }
            }
            return new(true,$"Saved {saved} reviewed charge(s) across the PDFs and {learned} supplier template(s).");
        },ct);
        return new(result.Success,result.Message,result.Success?items.Sum(i=>i.Posting?.Rows.Count??0):0);
    }

    private async Task<AdminResultDto> SaveWithinTransactionAsync(ImportBatchDto batch,CancellationToken ct)
    {
            var doc=batch.Document;
            var scope=doc.Kind=="Payment"?0:doc.PropertyId;
            var source=await db.SourceFiles.SingleOrDefaultAsync(x=>x.Id==doc.Id&&x.ActorId==batch.Actor.Id,ct);
            if(source is null) return new(false,"Original PDF not found.");
            var keys=batch.Rows.Select(x=>x.Key).ToArray();
            if((await ImportedKeysAsync(doc,ct)).Any(keys.Contains))
                return new(false,"At least one selected source row has already been imported. Deselect the duplicate or correct the existing ledger entry.");
            var tenantRows=batch.Rows.Any(r=>r.EntryType is not ("Expense" or "Income"));
            var lease=!tenantRows?null:await db.Leases.SingleOrDefaultAsync(l=>l.Id==doc.LeaseId&&l.PropertyId==doc.PropertyId,ct);
            if(tenantRows&&lease is null) return new(false,"The property's contract is no longer available.");
            var context=new AdminChangeContextDto(batch.Actor,batch.ChangedAt,batch.Reason);
            foreach(var row in batch.Rows)
            {
                var owner=row.EntryType is "Expense" or "Income";
                var posting=new ImportPostingEntity{SourceFileId=doc.Id,Hash=doc.Hash,Kind=doc.Kind=="Payment"?"Payment":owner?"Tax":"Service",ScopeId=scope,RowKey=row.Key};
                if(owner)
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
            if(doc.Kind=="Supplier"){source.SupplierSnapshot=JsonSerializer.Serialize(doc.Template);source.Candidates=JsonSerializer.Serialize(doc.Candidates);source.SupplierNotices=JsonSerializer.Serialize(doc.Notices);}
            await storage.EnqueueAsync(source,doc.Kind=="Payment"?"Bank statements":"Supplier invoices",ct);
            if(doc.Kind=="Supplier")
            {
                var serviceCount=batch.Rows.Count(r=>r.EntryType is "Service" or "Credit");
                writer.Audit("SupplierImport",doc.PropertyId,"Confirm",context,null,new {SourceFileId=doc.Id,TemplateId=doc.Template?.Id,
                    TemplateVersion=doc.Template?.Version,TenantRows=serviceCount,OwnerRows=batch.Rows.Count-serviceCount,Warnings=batch.AcknowledgedWarnings});
                return new(true,$"Saved {serviceCount} tenant charge(s) and {batch.Rows.Count-serviceCount} tax expense/credit(s). Original PDF retained.");
            }
            return new(true,$"Saved {batch.Rows.Count} reviewed {doc.Kind.ToLowerInvariant()} row(s). Original PDF retained.");
    }
}
