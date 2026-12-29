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
    ILedgerDataAccess ledger, ITaxDataAccess tax, IPdfTextReader reader, DocumentExtractionService extractor, TimeProvider clock,
    ISupplierTemplateDataAccess templates,SupplierValidationService validation)
{
    public const int MaxPdfBytes=10*1024*1024;
    public async Task<(long? Id,string Message)> PreviewAsync(string kind,int propertyId,int? leaseId,DateOnly month,
        string name,byte[] bytes,string? password,AuditActorDto actor,CancellationToken ct,int templateId=0,DateOnly? invoiceMonth=null,bool discover=false)
    {
        if(kind is not ("Payment" or "Service" or "Tax" or "Supplier")||propertyId<=0||bytes.Length<5||bytes.Length>MaxPdfBytes||
            !bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8)) return (null,"Choose a valid PDF, up to 10 MB.");
        var property=(await properties.GetAsync(ct)).FirstOrDefault(p=>p.Id==propertyId);
        if(property is null) return (null,"Property not found.");
        var leases=(await ledger.GetLeasesAsync(ct)).Where(l=>l.PropertyId==propertyId).ToList();
        var lease=leases.FirstOrDefault(l=>l.Id==leaseId);
        if((kind is "Payment" or "Service")&&lease is null)return (null,"Select the property's rental contract.");
        if(kind=="Supplier")
        {
            if(leaseId.HasValue&&lease is null)return (null,"Select the property's rental contract.");
            if(leaseId is null)
            {
                var active=leases.Where(l=>l.StartDate<month.AddMonths(1)&&(l.EndDate is null||l.EndDate>=month)).ToList();
                if(active.Count==1)lease=active[0];
            }
        }
        string raw;
        try{raw=reader.Read(bytes,password);}
        catch(InvalidOperationException ex){return (null,ex.Message);}
        if(string.IsNullOrWhiteSpace(raw)) return (null,"No readable PDF text. Scanned PDFs need OCR; enter values manually for now.");
        if(raw.Length>150000) return (null,"Document contains too much text. Upload a smaller statement.");
        SupplierTemplateDto? template=null;IReadOnlyList<string>? notices=null;
        IReadOnlyList<ImportCandidateDto> rows;
        if(kind=="Supplier")
        {
            template=discover?new SupplierTemplateDto(0,propertyId,"Unconfigured supplier","Other",true,0,[]):templateId==0?DocumentExtractionService.DefaultTemplate(propertyId):
                (await templates.ListAsync(propertyId,ct)).FirstOrDefault(t=>t.Id==templateId&&t.Active);
            if(template is null)return (null,"Select an active supplier template belonging to this property.");
            try{var result=extractor.ExtractSupplier(raw,template,month,invoiceMonth,discover);rows=result.Candidates;notices=result.Notices;}
            catch(System.Text.RegularExpressions.RegexMatchTimeoutException){return (null,"A supplier rule timed out. Simplify the pattern in Administration.");}
        }
        else
        {
            if((kind is "Service" or "Tax")&&SupplierStatementReader.Recognizes(raw))
                return (null,"Use the combined services and tax PDF import for dated invoice statements.");
            rows=extractor.Extract(raw,kind,month,lease?.PaymentReference);
        }
        var safe=Path.GetFileName(name); if(safe.Length>300) safe=safe[..300];
        var document=new ImportDocumentDto(0,safe,kind,propertyId,kind=="Tax"?null:lease?.Id,month,raw,rows,actor.Id,
            Convert.ToHexString(SHA256.HashData(bytes)),template,notices);
        return (await data.StageAsync(document,bytes,ct),"Review extracted rows.");
    }

    public async Task<ImportReviewVm?> GetAsync(long id,AuditActorDto actor,CancellationToken ct,ImportConfirmRequest? form=null)
    {
        var doc=await data.GetAsync(id,actor.Id,ct);
        if(doc is null)return null;
        var property=(await properties.GetAsync(ct)).FirstOrDefault(p=>p.Id==doc.PropertyId);
        if(property is null)return null;
        var lease=(await ledger.GetLeasesAsync(ct)).FirstOrDefault(l=>l.Id==doc.LeaseId);
        doc=await AnnotateAsync(doc,ct);
        var ordered=doc.Kind=="Supplier"?doc.Candidates.OrderBy(c=>c.EntryType=="Unclassified"?2:SupplierRuleService.IsOwner(c.EntryType)?1:0):doc.Candidates.AsEnumerable();
        form??=new(){DocumentId=id,Reason="Confirmed PDF import",Rows=ordered.Select(r=>new ImportRowRequest{
            Key=r.Key,Date=r.Date,Description=r.Description,Amount=r.Amount,EntryType=r.EntryType,
            Selected=doc.Kind=="Supplier"&&!r.AlreadyImported&&(SupplierRuleService.IsTenant(r.EntryType)||SupplierRuleService.IsOwner(r.EntryType))&&(SupplierRuleService.IsOwner(r.EntryType)||lease is not null)
        }).ToList()};
        if(doc.Template is null)return new(doc,property.Name,lease?.TenantName,form);
        var (rows,_)=BuildRows(doc,form);
        var checks=await CheckAsync(doc,rows,ct);
        return new(doc,property.Name,lease?.TenantName,form,checks,SupplierValidationService.Fingerprint(rows,checks));
    }

    internal async Task<ImportDocumentDto> AnnotateAsync(ImportDocumentDto doc,CancellationToken ct)
    {
        var imported=await data.ImportedKeysAsync(doc,ct);
        var ledgerRows=doc.LeaseId.HasValue&&doc.Kind!="Tax"?await ledger.GetLeaseLedgerAsync(doc.LeaseId.Value,ct):null;
        IReadOnlyList<TaxEntryDto> taxRows=doc.Kind is "Tax" or "Supplier"?await tax.GetAsync(doc.PropertyId,doc.Month,doc.Month.AddMonths(1),ct):[];
        return doc with {Candidates=doc.Candidates.Select(c=>{
            var posted=imported.Contains(c.Key);
            var similar=(SupplierRuleService.IsOwner(c.EntryType)||c.EntryType=="Unclassified")&&taxRows.Any(e=>e.Date==c.Date&&Math.Abs(e.Amount)==c.Amount)||
                (SupplierRuleService.IsTenant(c.EntryType)||c.EntryType is "Payment" or "Unclassified")&&ledgerRows?.Entries.Any(e=>e.Date==c.Date&&Math.Abs(e.Amount)==c.Amount)==true;
            return c with {AlreadyImported=posted,Hint=c.Hint+(posted?" Already imported.":similar?" Possible duplicate: same date and amount in existing records.":"")};
        }).ToList()};
    }

    internal static (IReadOnlyList<ImportCaptureDto> Rows,string? Error) BuildRows(ImportDocumentDto doc,ImportConfirmRequest request)
    {
        var chosen=request.Rows.Where(r=>r.Selected).ToList();
        if(chosen.Count>250)return ([], "Select at most 250 rows.");
        var result=new List<ImportCaptureDto>();string? error=null;
        foreach(var row in chosen)
        {
            var description=Clean(row.Description)??"";
            var validType=doc.Kind switch{"Payment"=>row.EntryType=="Payment","Service"=>SupplierRuleService.IsTenant(row.EntryType),
                "Tax"=>SupplierRuleService.IsOwner(row.EntryType),"Supplier"=>SupplierRuleService.IsTenant(row.EntryType)||SupplierRuleService.IsOwner(row.EntryType),_=>false};
            if(!validType||!DateValid(row.Date)||!MoneyValid(row.Amount)||row.Amount==0||description.Length is <1 or >200)
            {error="Each selected row needs a valid date, destination, description and positive amount.";continue;}
            if(doc.Kind!="Payment" && (row.Date.Year!=doc.Month.Year||row.Date.Month!=doc.Month.Month))
            {error="Service and tax dates must be in the selected billing month.";continue;}
            if(doc.Kind=="Supplier"&&SupplierRuleService.IsTenant(row.EntryType)&&doc.LeaseId is null)
            {error="Tenant charges need a rental contract. Select the contract on the dashboard and upload again.";continue;}
            var key=row.Key;
            if(!doc.Candidates.Any(c=>c.Key==key))
            {
                if(key!="manual"){error="A selected row is not part of this import.";continue;}
                key="manual-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{row.Date:yyyy-MM-dd}|{description}|{row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{row.EntryType}")));
            }
            result.Add(new(key,row.Date,description,row.Amount,row.EntryType));
        }
        if(result.Select(r=>r.Key).Distinct().Count()!=result.Count)error="The same source row was selected more than once.";
        return (result,error);
    }

    internal async Task<IReadOnlyList<SupplierCheckDto>> CheckAsync(ImportDocumentDto doc,IReadOnlyList<ImportCaptureDto> rows,CancellationToken ct)
    {
        if(doc.Template is null)return [];
        var history=await templates.HistoryAsync(doc.PropertyId,doc.Month.AddMonths(-SupplierValidationService.HistoryMonths(doc.Template)),doc.Month.AddMonths(1),ct);
        var checks=validation.Check(doc.Template,doc.Month,doc.Candidates,rows,history,doc.Notices).ToList();
        if(rows.Any(r=>doc.Candidates.Any(c=>c.Key==r.Key&&!c.AlreadyImported&&c.Hint.Contains("Possible duplicate:"))))
            checks.Add(new("Potential duplicate","A selected line has the same date and amount as an existing transaction. Verify it is not already recorded.",true));
        return checks;
    }

    public async Task<ImportSaveResultDto> ConfirmAsync(ImportConfirmRequest request,AuditActorDto actor,CancellationToken ct)
    {
        var doc=await data.GetAsync(request.DocumentId,actor.Id,ct);
        if(doc is null)return new(false,"Import not found.");
        if(!request.ConfirmReviewed||!ReasonValid(request.Reason))return new(false,"Confirm that the selected rows match the original PDF and enter a reason.");
        var (rows,error)=BuildRows(doc,request);
        if(error is not null)return new(false,error);
        if(rows.Count==0)return new(false,"Select at least one row.");
        IReadOnlyList<SupplierCheckDto>? warnings=null;
        if(doc.Template is not null)
        {
            doc=await AnnotateAsync(doc,ct);
            if(rows.Any(r=>doc.Candidates.Any(c=>c.Key==r.Key&&c.AlreadyImported)))return new(false,"At least one selected source row has already been imported.");
            var checks=await CheckAsync(doc,rows,ct);
            warnings=checks.Where(c=>c.Warning).ToList();
            if(warnings.Count>0&&(!request.ConfirmWarnings||request.WarningFingerprint!=SupplierValidationService.Fingerprint(rows,checks)))
                return new(false,"Review and acknowledge the current validation warnings before saving. If you changed any rows, check amounts again.");
        }
        return await data.SaveAsync(new(doc,rows,actor,clock.GetUtcNow(),request.Reason.Trim(),warnings),ct);
    }
    public Task<ImportFileDto?> GetFileAsync(long id,CancellationToken ct)=>data.GetFileAsync(id,ct);
}
