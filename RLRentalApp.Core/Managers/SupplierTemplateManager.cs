using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Services;
using static RLRentalApp.Core.Services.RentalAdminValidation;
namespace RLRentalApp.Core.Managers;

public sealed class SupplierTemplateManager(ISupplierTemplateDataAccess data,IPropertyAdminDataAccess properties,
    SupplierRuleService rules,DocumentExtractionService extractor,SupplierValidationService validation,IPdfTextReader reader,TimeProvider clock)
{
    public Task<IReadOnlyList<SupplierTemplateDto>> ListAsync(int propertyId,CancellationToken ct)=>data.ListAsync(propertyId,ct);
    public async Task<SupplierTemplateVm> GetAsync(int? propertyId,int? id,CancellationToken ct,SupplierTemplateRequest? form=null,
        SupplierExtractionDto? test=null,IReadOnlyList<SupplierCheckDto>? checks=null,bool useDefaults=false)
    {
        var all=await properties.GetAsync(ct);
        var property=all.FirstOrDefault(p=>p.Id==propertyId)??all.FirstOrDefault();
        IReadOnlyList<SupplierTemplateDto> templates=property is null?[]:await data.ListAsync(property.Id,ct);
        var template=templates.FirstOrDefault(t=>t.Id==id);
        form??=template is not null?SupplierRuleService.ToRequest(template):
            useDefaults?SupplierRuleService.ToRequest(DocumentExtractionService.DefaultTemplate(property?.Id??0) with {Name="New supplier template",SupplierType="Municipality"}):
            new SupplierTemplateRequest{PropertyId=property?.Id??0,Rules=[new SupplierRuleRequest()]};
        return new(all,templates,form,test,checks);
    }
    public void AddDraftRule(SupplierTemplateRequest request,string? addRule)
    {
        if(request.Rules.Count>=60)return;
        var parts=(addRule??"Service").Split('|',2);
        var type=parts[0] is "Expense" or "Income" or "Credit"?parts[0]:"Service";
        var label=parts.Length==2?parts[1].Trim():"";
        if(label.Length>200)label=label[..200];
        request.Rules.Add(new SupplierRuleRequest{EntryType=type,MatchText=label,Description=label});
    }
    public async Task<AdminResultDto> SaveAsync(SupplierTemplateRequest request,AuditActorDto actor,CancellationToken ct)
    {
        var (template,error)=rules.Validate(request);
        if(template is null)return new(false,error!);
        if(!ReasonValid(request.Reason))return new(false,"Enter a reason for the template change.");
        return await data.SaveAsync(template,Context(clock,actor,request.Reason!),ct);
    }
    public async Task<(SupplierExtractionDto? Test,IReadOnlyList<SupplierCheckDto>? Checks,string? Error)> TestAsync(SupplierTemplateRequest request,
        byte[]? pdf,string? password,DateOnly month,CancellationToken ct,DateOnly? invoiceMonth=null)
    {
        var (template,error)=rules.Validate(request);
        if(template is null)return (null,null,error);
        var text=request.SampleText??"";
        if(pdf is not null)
        {
            if(pdf.Length<5||pdf.Length>DocumentImportManager.MaxPdfBytes||!pdf.AsSpan(0,5).SequenceEqual("%PDF-"u8))return (null,null,"Select a valid PDF up to 10 MB.");
            try{text=reader.Read(pdf,password);}catch(InvalidOperationException ex){return (null,null,ex.Message);}
        }
        if(string.IsNullOrWhiteSpace(text)||text.Length>150000)return (null,null,"Provide readable PDF text or a PDF up to 150,000 extracted characters.");
        try
        {
            request.SampleText=text;
            var result=extractor.ExtractSupplier(text,template,month,invoiceMonth);
            var history=await data.HistoryAsync(template.PropertyId,month.AddMonths(-SupplierValidationService.HistoryMonths(template)),month.AddMonths(1),ct);
            var selected=result.Candidates.Where(c=>c.EntryType!="Unclassified").Select(c=>new ImportCaptureDto(c.Key,c.Date,c.Description,c.Amount,c.EntryType)).ToList();
            return (result,validation.Check(template,month,result.Candidates,selected,history,result.Notices),null);
        }
        catch(System.Text.RegularExpressions.RegexMatchTimeoutException){return (null,null,"A rule is too complex. Simplify the match pattern.");}
    }
}
