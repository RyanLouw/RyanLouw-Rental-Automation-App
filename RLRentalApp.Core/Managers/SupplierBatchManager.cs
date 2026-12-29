using System.Globalization;
using System.Text.RegularExpressions;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Services;
using static RLRentalApp.Core.Services.RentalAdminValidation;

namespace RLRentalApp.Core.Managers;

/// <summary>Coordinates supplier uploads, classification, reusable rules and atomic posting.</summary>
public sealed class SupplierBatchManager(DocumentImportManager imports,IDocumentImportDataAccess data,ISupplierTemplateDataAccess templates,
    IPropertyAdminDataAccess properties,ILedgerDataAccess ledger,DocumentExtractionService extractor,SupplierLearningService learning,TimeProvider clock)
{
    public const int MaxFiles=5;

    public async Task<(SupplierBatchVm? Page,IReadOnlyList<string> Errors)> UploadAsync(int propertyId,int? leaseId,DateOnly month,
        IReadOnlyList<ImportFileDto> files,string? password,AuditActorDto actor,CancellationToken ct)
    {
        var errors=new List<string>();var request=new SupplierBatchRequest();var hashes=new HashSet<string>();
        if(files.Count is <1 or >MaxFiles)return (null,["Choose 1–5 PDFs. If there are no supplier statements, skip this step."]);
        foreach(var file in files)
        {
            if(!hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file.Content))))
            {errors.Add($"{file.FileName}: duplicate file skipped.");continue;}
            var (id,message)=await imports.PreviewAsync("Supplier",propertyId,leaseId,month,file.FileName,file.Content,password,actor,ct,discover:true);
            if(id is null)errors.Add($"{file.FileName}: {message}");
            else request.Files.Add(new(){DocumentId=id.Value,TemplateId=-1});
        }
        return (request.Files.Count==0?null:await GetAsync(request,actor,ct,uploadErrors:errors),errors);
    }

    public async Task<SupplierBatchVm?> GetAsync(SupplierBatchRequest request,AuditActorDto actor,CancellationToken ct,
        int? applyIndex=null,IReadOnlyList<string>? uploadErrors=null)
    {
        if(request.Files.Count is <1 or >MaxFiles||request.Files.Select(f=>f.DocumentId).Distinct().Count()!=request.Files.Count)return null;
        var docs=new List<ImportDocumentDto>();
        foreach(var f in request.Files)
        {
            var doc=await data.GetAsync(f.DocumentId,actor.Id,ct);
            if(doc is null||doc.Kind!="Supplier")return null;
            docs.Add(doc);
        }
        var first=docs[0];
        if(docs.Any(d=>d.PropertyId!=first.PropertyId||d.LeaseId!=first.LeaseId||d.Month!=first.Month))return null;
        var property=(await properties.GetAsync(ct)).FirstOrDefault(p=>p.Id==first.PropertyId);
        if(property is null)return null;
        var lease=(await ledger.GetLeasesAsync(ct)).FirstOrDefault(l=>l.Id==first.LeaseId);
        var available=(await templates.ListAsync(first.PropertyId,ct)).Where(t=>t.Active).ToList();
        var pages=new List<SupplierBatchFileVm>();
        for(var i=0;i<docs.Count;i++)
            pages.Add(await ReviewFileAsync(docs[i],request.Files[i],available,applyIndex==i,ct));
        var fingerprint=SupplierValidationService.Fingerprint([],pages.SelectMany(p=>p.Checks.Select(c=>c with {Description=$"{p.Document.Id}: {c.Description}"})).ToList())+
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(request.Files))));
        return new(first.PropertyId,first.LeaseId,first.Month,property.Name,lease?.TenantName,available,pages,request,fingerprint,uploadErrors??[]);
    }

    private async Task<SupplierBatchFileVm> ReviewFileAsync(ImportDocumentDto doc,SupplierFileReviewRequest form,
        IReadOnlyList<SupplierTemplateDto> available,bool apply,CancellationToken ct)
    {
        var initial=form.TemplateId==-1;
        if(initial)
        {
            var type=DetectSupplier(doc.RawText);
            var matches=available.Where(t=>t.SupplierType==type).ToList();
            form.TemplateId=matches.Count==1&&type!="Other"?matches[0].Id:0;
            form.ChooseTemplateId=form.TemplateId;
        }
        if(apply){form.TemplateId=form.ChooseTemplateId;form.InvoiceMonth=form.ChooseInvoiceMonth;}
        var template=available.FirstOrDefault(t=>t.Id==form.TemplateId);
        if(form.TemplateId>0&&(template is null||!initial&&!apply&&template.Version!=form.TemplateVersion))
            return new(doc,form,[],"Supplier template changed or is unavailable. Select a template and apply it again.");
        template??=new(0,doc.PropertyId,"Unconfigured supplier",DetectSupplier(doc.RawText),true,0,[]);
        if(!string.IsNullOrWhiteSpace(form.InvoiceMonth)&&!DateOnly.TryParseExact(form.InvoiceMonth+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
            return new(doc,form,[],"Choose a valid source invoice month.");
        var sourceMonth=string.IsNullOrWhiteSpace(form.InvoiceMonth)?(DateOnly?)null:DateOnly.ParseExact(form.InvoiceMonth+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture);
        SupplierExtractionDto result;
        try{result=extractor.ExtractSupplier(doc.RawText,template,doc.Month,sourceMonth,discover:true);}
        catch(RegexMatchTimeoutException){return new(doc,form,[],"Supplier rule timed out. Use a simpler template.");}
        doc=await imports.AnnotateAsync(doc with {Template=template,Candidates=result.Candidates,Notices=result.Notices},ct);
        if(initial||apply)
        {
            form.TemplateVersion=template.Version;
            form.TemplateName=template.Id>0?template.Name:template.SupplierType=="Other"?"":template.SupplierType;
            form.SupplierType=template.SupplierType;
            form.Remember=template.Id==0;
            form.Rows=doc.Candidates.Select(c=>new SupplierClassificationRequest{Key=c.Key,Description=c.Description,
                EntryType=c.EntryType,Amount=c.Amount,AmountPosition=c.SourceAmountPosition}).ToList();
        }
        if(form.Skip)return new(doc,form,[],null);
        var error=ValidateRows(doc,form);
        if(error is not null)return new(doc,form,[],error);
        var rows=PostingRows(doc,form);
        var checks=(await imports.CheckAsync(doc,rows,ct)).ToList();
        foreach(var row in rows)
        {
            var c=doc.Candidates.Single(x=>x.Key==row.Key);
            var submitted=form.Rows.Single(x=>x.Key==row.Key);
            var expected=c.AvailableAmounts is {Count:>0} amounts?amounts[submitted.AmountPosition>0?submitted.AmountPosition-1:amounts.Count+submitted.AmountPosition]:c.Amount;
            if(row.Amount!=expected)checks.Add(new(row.Description,"Entered amount differs from the selected PDF amount column. Verify against the original.",true));
            if(c.InvoiceDate.HasValue&&((c.SourceCredit&&(row.EntryType is "Service" or "Expense"))||(!c.SourceCredit&&(row.EntryType is "Credit" or "Income"))))
                checks.Add(new(row.Description,"Chosen charge/credit direction differs from the invoice Debit/Credit column.",true));
        }
        if(doc.Candidates.Count==0)checks.Add(new("Extraction","No charge rows were found. Use advanced rules or manual capture; do not save an empty template.",true));
        if(form.Rows.Any(r=>r.EntryType=="Unclassified"&&!doc.Candidates.Any(c=>c.Key==r.Key&&c.AlreadyImported)))
            checks.Add(new("Classification","Some detected amounts have not been classified. Choose tenant, owner or ignore.",true));
        return new(doc,form,checks,null);
    }

    private static string DetectSupplier(string text)
    {
        if(Regex.IsMatch(text,@"(?i)\b(?:body corporate|weconnectu|sectional title)\b"))return "Body corporate";
        if(Regex.IsMatch(text,@"(?i)\b(?:municipality|municipal account|city of)\b"))return "Municipality";
        return "Other";
    }

    private static string? ValidateRows(ImportDocumentDto doc,SupplierFileReviewRequest form)
    {
        if(form.Rows.Count!=doc.Candidates.Count||form.Rows.Select(r=>r.Key).Distinct().Count()!=form.Rows.Count||
            form.Rows.Any(r=>!doc.Candidates.Any(c=>c.Key==r.Key)))return "The extracted rows changed. Apply the template again.";
        if(form.ChooseTemplateId!=form.TemplateId||form.ChooseInvoiceMonth!=form.InvoiceMonth)return "Apply the selected supplier template and invoice month before saving.";
        foreach(var row in form.Rows)
        {
            var c=doc.Candidates.Single(x=>x.Key==row.Key);
            if(c.AlreadyImported)continue;
            if(row.EntryType is not ("Service" or "Expense" or "Credit" or "Income" or "Ignore" or "Unclassified")||
                Clean(row.Description) is not {Length:<=200}||!MoneyValid(row.Amount)||row.Amount==0||
                (c.AvailableAmounts is {Count:>0} a&&(row.AmountPosition==0||row.AmountPosition>a.Count||row.AmountPosition < -a.Count)))
                return "Each row needs a valid description, amount, amount column and destination.";
        }
        return null;
    }

    private static IReadOnlyList<ImportCaptureDto> PostingRows(ImportDocumentDto document,SupplierFileReviewRequest form)=>
        form.Rows.Where(r=>!document.Candidates.Any(c=>c.Key==r.Key&&c.AlreadyImported)&&(SupplierRuleService.IsTenant(r.EntryType)||SupplierRuleService.IsOwner(r.EntryType)))
            .Select(r=>new ImportCaptureDto(r.Key,document.Month.AddMonths(1).AddDays(-1),r.Description.Trim(),r.Amount,r.EntryType)).ToList();

    public async Task<ImportSaveResultDto> SaveAsync(SupplierBatchVm page,bool templatesOnly,AuditActorDto actor,CancellationToken ct)
    {
        var request=page.Form;
        if(!request.ConfirmReviewed||!ReasonValid(request.Reason))return new(false,"Confirm the review and enter a reason.");
        if(page.Files.Any(f=>!f.Form.Skip&&f.Error is not null))return new(false,"Correct the file review errors before saving.");
        var items=new List<SupplierBatchItemDto>();var context=Context(clock,actor,request.Reason);
        var learnedKeys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in page.Files.Where(f=>!f.Form.Skip))
        {
            if(f.Form.Rows.Any(r=>r.EntryType=="Unclassified"&&!f.Document.Candidates.Any(c=>c.Key==r.Key&&c.AlreadyImported)))
                return new(false,$"{f.Document.FileName}: classify each remaining row or choose Ignore.");
            SupplierTemplateDto? learned=null;
            if(f.Form.Remember)
            {
                (learned,var error)=learning.Learn(f.Document,f.Form);
                if(error is not null)return new(false,$"{f.Document.FileName}: {error}");
                if(!learnedKeys.Add(learned!.Id>0?$"id:{learned.Id}":$"name:{learned.Name}"))return new(false,"Use a different supplier template for each PDF whose rules you are saving.");
            }
            IReadOnlyList<ImportCaptureDto> rows=templatesOnly?[]:PostingRows(f.Document,f.Form);
            if(rows.Any(r=>SupplierRuleService.IsTenant(r.EntryType))&&f.Document.LeaseId is null)
                return new(false,"Tenant charges need a rental contract. You can still save templates only.");
            if(rows.Count>0&&!templatesOnly&&f.Checks.Any(c=>c.Warning)&&(!request.ConfirmWarnings||request.WarningFingerprint!=page.WarningFingerprint))
                return new(false,"Check the amounts again and acknowledge any warnings before posting.");
            var posting=rows.Count==0?null:new ImportBatchDto(f.Document,rows,actor,context.Timestamp,context.Reason,f.Checks.Where(c=>c.Warning).ToList());
            if(posting is not null||learned is not null)items.Add(new(posting,learned));
        }
        if(items.Count==0)return new(false,"Nothing selected to save. Classify charges or select Remember classifications.");
        return await data.SaveSupplierBatchAsync(items,context,ct);
    }
}
