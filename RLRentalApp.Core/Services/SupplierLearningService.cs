using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Core.Services;

/// <summary>Builds a reusable, supplier-scoped template from explicitly reviewed source rows.</summary>
public sealed class SupplierLearningService(SupplierRuleService validator)
{
    public (SupplierTemplateDto? Template,string? Error) Learn(ImportDocumentDto document,SupplierFileReviewRequest form)
    {
        var existing=document.Template!;
        var request=SupplierRuleService.ToRequest(existing);
        request.Name=form.TemplateName??"";request.SupplierType=form.SupplierType;
        var touched=new Dictionary<int,(string Description,string Type,int Position)>();
        foreach(var row in form.Rows)
        {
            var candidate=document.Candidates.Single(c=>c.Key==row.Key);
            if(candidate.AlreadyImported||row.EntryType=="Unclassified")continue;
            if(!SupplierRuleService.IsTenant(row.EntryType)&&!SupplierRuleService.IsOwner(row.EntryType)&&row.EntryType!="Ignore")
                return (null,"Invalid classification.");
            var label=candidate.SourceLabel;
            if(string.IsNullOrWhiteSpace(label)&&candidate.RuleIndex is null)return (null,"This row has no reusable source description. Use advanced rules.");
            var index=candidate.RuleIndex??request.Rules.FindIndex(r=>r.ExactDescription&&r.MatchText.Equals(label,StringComparison.OrdinalIgnoreCase));
            var position=candidate.InvoiceDate.HasValue?1:row.AmountPosition;
            if(index<0)
            {
                index=request.Rules.Count;
                request.Rules.Add(new SupplierRuleRequest{MatchText=label!,ExactDescription=true});
            }
            var choice=(row.Description.Trim(),row.EntryType,position);
            if(touched.TryGetValue(index,out var old)&&old!=choice)
                return (null,$"Conflicting classifications for {row.Description}. Use one destination and amount column per source charge, or adjust the advanced rules.");
            touched[index]=choice;
            var rule=request.Rules[index];
            rule.Description=choice.Item1;rule.EntryType=choice.Item2;rule.AmountPosition=position;
            if(row.EntryType=="Ignore"){rule.Required=false;rule.Minimum=null;rule.Maximum=null;rule.HistoryMonths=0;}
        }
        return validator.Validate(request);
    }
}
