using System.Globalization;
using System.Text.RegularExpressions;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using static RLRentalApp.Core.Services.RentalAdminValidation;
namespace RLRentalApp.Core.Services;

public sealed class SupplierRuleService
{
    public static bool IsOwner(string type)=>type is "Expense" or "Income";
    public static bool IsTenant(string type)=>type is "Service" or "Credit";
    public static string CreditType(string type)=>IsOwner(type)?"Income":"Credit";
    public static string ChargeType(string type)=>IsOwner(type)?"Expense":"Service";

    public static Regex BuildMatcher(SupplierRuleDto rule)
    {
        var pattern=rule.RegexMatch?rule.MatchText:string.Join("|",rule.MatchText.Split('|',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
        if(string.IsNullOrWhiteSpace(pattern))throw new ArgumentException("Empty pattern.");
        return new Regex(pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(50));
    }

    public (SupplierTemplateDto? Template,string? Error) Validate(SupplierTemplateRequest request)
    {
        var name=Clean(request.Name);
        if(request.PropertyId<=0||name is null||name.Length>100||request.SupplierType is not ("Municipality" or "Body corporate" or "Other")||request.Rules.Count is <1 or >60)
            return (null,"Choose a property, supplier type, template name and 1–60 rules.");
        var rules=new List<SupplierRuleDto>();
        for(var i=0;i<request.Rules.Count;i++)
        {
            var r=request.Rules[i];var label=Clean(r.Description);var match=Clean(r.MatchText);
            if(label is null||label.Length>200||match is null||match.Length>300||!IsOwner(r.EntryType)&&!IsTenant(r.EntryType)&&r.EntryType!="Ignore"||
                r.AmountPosition==0||r.AmountPosition is < -20 or >20||
                r.Minimum is { } min&&!MoneyValid(min)||r.Maximum is { } max&&!MoneyValid(max)||
                r.Minimum.HasValue&&r.Maximum.HasValue&&r.Minimum.Value>r.Maximum.Value||
                r.DeviationPercent is <0 or >1000||r.HistoryMonths is <0 or >12)
                return (null,$"Rule {i+1}: enter a description, match text, valid destination, amount position, limits and history period.");
            var rule=new SupplierRuleDto(label,match,r.RegexMatch,r.EntryType,r.AmountPosition,false,r.Required,r.Minimum,r.Maximum,r.DeviationPercent,r.HistoryMonths,r.ExactDescription&&!r.RegexMatch);
            try{_ = BuildMatcher(rule);}catch(ArgumentException){return (null,$"Rule {i+1}: invalid pattern. Use plain text or a supported regular expression.");}
            catch(NotSupportedException){return (null,$"Rule {i+1}: use a simpler regular expression without lookarounds or backreferences.");}
            if(rules.Any(existing=>existing.Description.Equals(rule.Description,StringComparison.OrdinalIgnoreCase)&&IsOwner(existing.EntryType)==IsOwner(rule.EntryType)))
                return (null,$"Rule {i+1}: use one rule per description and destination. Combine alternative matches with |.");
            rules.Add(rule);
        }
        return (new(request.Id,request.PropertyId,name,request.SupplierType,request.Active,request.Version,rules),null);
    }

    public static SupplierTemplateRequest ToRequest(SupplierTemplateDto template)=>new(){
        Id=template.Id,PropertyId=template.PropertyId,Name=template.Name,SupplierType=template.SupplierType,Active=template.Active,Version=template.Version,
        Rules=template.Rules.Select(r=>new SupplierRuleRequest{Description=r.Description,MatchText=r.MatchText,RegexMatch=r.RegexMatch,ExactDescription=r.ExactDescription,EntryType=r.EntryType,
            AmountPosition=r.AmountPosition,Required=r.Required,Minimum=r.Minimum,Maximum=r.Maximum,DeviationPercent=r.DeviationPercent,HistoryMonths=r.HistoryMonths}).ToList()
    };
}
