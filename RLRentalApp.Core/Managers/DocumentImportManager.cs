using System.Security.Cryptography;
using System.Text;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Services;
using static RLRentalApp.Core.Services.RentalAdminValidation;
namespace RLRentalApp.Core.Managers;

public sealed class DocumentImportManager(IDocumentImportDataAccess data, IPropertyAdminDataAccess properties,
    ILedgerDataAccess ledger, ITaxDataAccess tax, IPdfTextReader reader, DocumentExtractionService extractor, TimeProvider clock)
{
    public const int MaxPdfBytes=10*1024*1024;
    public async Task<(long? Id,string Message)> PreviewAsync(string kind,int propertyId,int? leaseId,DateOnly month,
        string name,byte[] bytes,string? password,AuditActorDto actor,CancellationToken ct)
    {
        if(kind is not ("Payment" or "Service" or "Tax")||propertyId<=0||bytes.Length<5||bytes.Length>MaxPdfBytes||
            !bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8)) return (null,"Choose a valid PDF, up to 10 MB.");
        var property=(await properties.GetAsync(ct)).FirstOrDefault(p=>p.Id==propertyId);
        if(property is null) return (null,"Property not found.");
        var lease=(await ledger.GetLeasesAsync(ct)).FirstOrDefault(l=>l.Id==leaseId && l.PropertyId==propertyId);
        if(kind!="Tax" && lease is null) return (null,"Select the property's rental contract.");
        string raw;
        try{raw=reader.Read(bytes,password);}
        catch(InvalidOperationException ex){return (null,ex.Message);}
        if(string.IsNullOrWhiteSpace(raw)) return (null,"No readable PDF text. Scanned PDFs need OCR; enter values manually for now.");
        if(raw.Length>150000) return (null,"Document contains too much text. Upload a smaller statement.");
        var rows=extractor.Extract(raw,kind,month,lease?.PaymentReference);
        var safe=Path.GetFileName(name); if(safe.Length>300) safe=safe[..300];
        var document=new ImportDocumentDto(0,safe,kind,propertyId,kind=="Tax"?null:leaseId,month,raw,rows,actor.Id,
            Convert.ToHexString(SHA256.HashData(bytes)));
        return (await data.StageAsync(document,bytes,ct),"Review extracted rows.");
    }
    public async Task<ImportReviewVm?> GetAsync(long id,AuditActorDto actor,CancellationToken ct,ImportConfirmRequest? form=null)
    {
        var doc=await data.GetAsync(id,actor.Id,ct);
        if(doc is null) return null;
        var property=(await properties.GetAsync(ct)).FirstOrDefault(p=>p.Id==doc.PropertyId);
        if(property is null) return null;
        var lease=(await ledger.GetLeasesAsync(ct)).FirstOrDefault(l=>l.Id==doc.LeaseId);
        if(doc.Kind=="Payment"||doc.Kind=="Service")
        {
            var existing=doc.LeaseId.HasValue?await ledger.GetLeaseLedgerAsync(doc.LeaseId.Value,ct):null;
            if(existing is not null) doc=doc with { Candidates=doc.Candidates.Select(c=>existing.Entries.Any(e=>e.Date==c.Date&&Math.Abs(e.Amount)==c.Amount)?c with {Hint=c.Hint+" Possible duplicate: existing ledger row with same date and amount."}:c).ToList() };
        }
        else if(doc.Kind=="Tax")
        {
            var existing=await tax.GetAsync(doc.PropertyId,doc.Month,doc.Month.AddMonths(1),ct);
            doc=doc with { Candidates=doc.Candidates.Select(c=>existing.Any(e=>e.Date==c.Date&&Math.Abs(e.Amount)==c.Amount)?c with {Hint=c.Hint+" Possible duplicate: existing tax record with same date and amount."}:c).ToList() };
        }
        form??=new(){DocumentId=id,Reason="Confirmed PDF import",Rows=doc.Candidates.Select(r=>new ImportRowRequest
            {Key=r.Key,Date=r.Date,Description=r.Description,Amount=r.Amount,EntryType=r.EntryType}).ToList()};
        return new(doc,property.Name,lease?.TenantName,form);
    }
    public async Task<ImportSaveResultDto> ConfirmAsync(ImportConfirmRequest request,AuditActorDto actor,CancellationToken ct)
    {
        var doc=await data.GetAsync(request.DocumentId,actor.Id,ct);
        if(doc is null) return new(false,"Import not found.");
        if(!request.ConfirmReviewed||!ReasonValid(request.Reason)) return new(false,"Confirm that the selected rows match the original PDF and enter a reason.");
        var chosen=request.Rows.Where(r=>r.Selected).ToList();
        if(chosen.Count is <1 or >250) return new(false,"Select between one and 250 rows.");
        var result=new List<ImportCaptureDto>();
        foreach(var row in chosen)
        {
            var description=Clean(row.Description)??"";
            var validType=doc.Kind switch{"Payment"=>row.EntryType=="Payment","Service"=>row.EntryType is "Service" or "Credit","Tax"=>row.EntryType is "Expense" or "Income",_=>false};
            if(!validType||!DateValid(row.Date)||!MoneyValid(row.Amount)||row.Amount==0||description.Length is <1 or >200)
                return new(false,"Each selected row needs a valid date, type, description and positive amount.");
            if(doc.Kind!="Payment" && (row.Date.Year!=doc.Month.Year||row.Date.Month!=doc.Month.Month))
                return new(false,"Service and tax dates must be in the selected billing month.");
            var key=row.Key;
            if(!doc.Candidates.Any(c=>c.Key==key))
            {
                if(key!="manual") return new(false,"A selected row is not part of this import.");
                key="manual-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{row.Date:yyyy-MM-dd}|{description}|{row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{row.EntryType}")));
            }
            result.Add(new(key,row.Date,description,row.Amount,row.EntryType));
        }
        if(result.Select(r=>r.Key).Distinct().Count()!=result.Count) return new(false,"The same source row was selected more than once.");
        return await data.SaveAsync(new(doc,result,actor,clock.GetUtcNow(),request.Reason.Trim()),ct);
    }
    public Task<ImportFileDto?> GetFileAsync(long id,CancellationToken ct)=>data.GetFileAsync(id,ct);
}
