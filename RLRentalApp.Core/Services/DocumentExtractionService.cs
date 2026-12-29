using System.Globalization;
using System.Text.RegularExpressions;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Services;

/// <summary>Conservative line-based suggestions. No extracted amount is posted without human review.</summary>
public sealed class DocumentExtractionService
{
    private static readonly Regex Money = new(@"(?<![\d.,])(?<value>[-−]?\d{1,3}(?:[ ,]\d{3})+\.\d{2}|[-−]?\d+\.\d{2})(?:\s*(?<sign>Cr|Kt|CT|Dr|Dt))?(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Date = new(@"^\s*(?<date>\d{4}-\d{2}-\d{2}|\d{1,2}[/-]\d{1,2}(?:[/-]\d{2,4})?|\d{1,2}\s*(?:Jan|Feb|Mar|Mrt|Apr|May|Mei|Jun|Jul|Aug|Sep|Oct|Okt|Nov|Dec|Des)(?:\s+20\d{2})?)\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly (string Label,string Pattern)[] Services =
    [
        ("Electricity",@"\b(?:electricity|elektrisiteit|electric)\b"),
        ("Water",@"\bwater\b"),
        ("Sanitation",@"\b(?:sanitation|sewerage|sewage|riolering)\b"),
        ("Refuse",@"\b(?:refuse|waste|vullis)\b")
    ];
    private static readonly (string Label,string Pattern)[] Taxes =
    [
        ("Property Rates Residential REBATE",@"property\s+rates\s+residential\s+rebate"),
        ("PROPERTY RATES REBATE",@"property\s+rates\s+rebate"),
        ("Property Rates Residential",@"property\s+rates(?:\s+residential)?"),
        ("Basic electricity",@"basic\s+(?:electricity|elec)\b"),
        ("Basic water",@"basic\s+water|water\s+basic"),
        ("Basic sewerage",@"bas\.?\s*sewerage|basic\s+sewerage|sewerage\s+basic"),
        ("CSOS",@"\bcsos\b"),
        ("HOA",@"\bhoa\b|home\s+owners"),
        ("Levy Security Levy",@"security\s+levy|levy\s+security"),
        ("Communal electricity",@"communal\s+electricity"),
        ("Communal water",@"communal\s+water"),
        ("Electricity demand charge",@"demand\s+charge"),
        ("Electricity surcharge",@"surcharge"),
        ("Electricity basic charge",@"electricity\s+basic\s+charge"),
        ("Levy",@"\b(?:levies|levy)\b")
    ];

    public IReadOnlyList<ImportCandidateDto> Extract(string text,string kind,DateOnly month,string? paymentReference)
    {
        var items=new List<ImportCandidateDto>();
        var lines=text.Split('\n');
        for(var i=0;i<lines.Length && items.Count<250;i++)
        {
            var line=lines[i].Trim();
            if(line.Length==0 || line.Length>3000) continue;
            var candidate=kind=="Payment"?ParsePayment(line,i,month,paymentReference):ParseInvoice(line,i,kind,month);
            if(candidate is not null) items.Add(candidate);
        }
        return items;
    }

    public static SupplierTemplateDto DefaultTemplate(int propertyId)=>new(0,propertyId,"Generic supplier (review carefully)","Other",true,0,
        Taxes.Select(t=>new SupplierRuleDto(t.Label,t.Pattern,true,t.Label.Contains("REBATE",StringComparison.OrdinalIgnoreCase)?"Income":"Expense",-1,false,false,null,null,50,0))
            .Concat(Services.Select(t=>new SupplierRuleDto(t.Label,t.Pattern,true,"Service",-1,false,false,null,null,50,0))).ToList());

    public SupplierExtractionDto ExtractSupplier(string text,SupplierTemplateDto template,DateOnly month,DateOnly? invoiceMonth=null,bool discover=false)
    {
        if(SupplierStatementReader.Recognizes(text))
            return new SupplierStatementReader().Extract(text,template,month,invoiceMonth,discover);
        var items=new List<ImportCandidateDto>();var notices=new List<string>();var lines=text.Split('\n');
        var matchers=template.Rules.Select(SupplierRuleService.BuildMatcher).ToArray();
        for(var i=0;i<lines.Length;i++)
        {
            var line=lines[i].Trim();
            if(line.Length==0||line.Length>3000||Regex.IsMatch(line,@"^\s*(?:total|balance|amount due|subtotal)\b",RegexOptions.IgnoreCase))continue;
            var amounts=Money.Matches(line);
            var label=DiscoveryLabel(line,amounts);
            var matches=Enumerable.Range(0,matchers.Length).Where(j=>template.Rules[j].ExactDescription&&!template.Rules[j].RegexMatch?template.Rules[j].MatchText.Equals(label,StringComparison.OrdinalIgnoreCase):matchers[j].IsMatch(line)).ToList();
            if(amounts.Count==0&&matches.Count==0)continue;
            if(items.Count>=250){notices.Add("More than 250 lines need review. Check the remaining original PDF manually.");break;}
            // Only configured charges belong in the suggestions. Do not manufacture a charge from an unmatched amount.
            if(matches.Count==0)
            {
                if(discover&&label is not null&&amounts.Count>0&&TryMoney(amounts[^1].Groups["value"].Value,out var guessed)&&guessed!=0)
                {
                    var isCredit=guessed<0||amounts[^1].Groups["sign"].Value.ToLowerInvariant() is "cr" or "kt" or "ct";
                    items.Add(new($"line-{i}",month.AddMonths(1).AddDays(-1),label,Math.Abs(guessed),"Unclassified",line,
                        $"Unclassified line — last of {amounts.Count} monetary values suggested; verify this is a charge, not a total.",null,false,null,null,label,-1,ReadAmounts(amounts),isCredit));
                }
                continue;
            }
            var index=matches[0];var rule=template.Rules[index];var position=rule.AmountPosition>0?rule.AmountPosition-1:amounts.Count+rule.AmountPosition;
            if(position<0||position>=amounts.Count||!TryMoney(amounts[position].Groups["value"].Value,out var amount)||amount==0)
            {
                notices.Add($"{rule.Description}: matched source text but the configured amount was missing or zero (line {i+1}).");
                continue;
            }
            var credit=amount<0||amounts[position].Groups["sign"].Value.ToLowerInvariant() is "cr" or "kt" or "ct";
            if(rule.EntryType=="Ignore"&&!discover)continue;
            var type=rule.EntryType!="Ignore"&&rule.AutoCredit&&credit?SupplierRuleService.CreditType(rule.EntryType):rule.EntryType;
            var hint=$"Rule {index+1}: amount {position+1} of {amounts.Count}.";
            // New/edited rules specify a destination explicitly. A credit-marked charge must never become a positive charge silently.
            if(!rule.AutoCredit&&credit&&(type is "Service" or "Expense"))
            {
                type="Unclassified";
                hint+=" PDF marks this as a credit or negative amount. Verify and choose a destination manually.";
                notices.Add($"{rule.Description}: the PDF shows a credit/negative amount (line {i+1}). It has not been selected automatically.");
            }
            if(matches.Count>1&&!template.Name.StartsWith("Generic supplier",StringComparison.Ordinal)){hint+=" Multiple rules matched; first rule used.";notices.Add($"{rule.Description}: multiple rules matched line {i+1}; verify rule priority.");}
            items.Add(new($"line-{i}",month.AddMonths(1).AddDays(-1),rule.Description,Math.Abs(amount),type,line,hint,index,false,null,null,label??rule.MatchText,rule.AmountPosition,ReadAmounts(amounts),credit));
        }
        return new(items,notices.Distinct().ToList());
    }

    private static IReadOnlyList<decimal> ReadAmounts(MatchCollection amounts)=>
        amounts.Select(m=>TryMoney(m.Groups["value"].Value,out var value)?Math.Abs(value):0m).ToList();

    private static string? DiscoveryLabel(string line,MatchCollection amounts)
    {
        if(amounts.Count==0)return null;
        var label=Regex.Replace(line[..amounts[0].Index].Trim(),@"\s+"," ");
        var date=Date.Match(label);if(date.Success)label=label[date.Length..].Trim();
        label=Regex.Replace(label,@"[\s:=-]+$","");
        if(label.Length is <2 or >200||!label.Any(char.IsLetter)||Regex.IsMatch(label,
            @"(?i)\b(?:total(?:s| due)?|sub[- ]?total|balance|brought forward|carried forward|amount due|amount payable|payment(?:s| received)?|bank(?:ing)? details|bank account|deposit received|arrears|age analysis|current charges|previous charges|vat total|tax total|account number|page|statement date)\b"))
            return null;
        return label;
    }

    private static ImportCandidateDto? ParsePayment(string line,int index,DateOnly month,string? reference)
    {
        var dateMatch=Date.Match(line);
        if(!dateMatch.Success || !TryDate(dateMatch.Groups["date"].Value,month,out var date)) return null;
        var tail=line[dateMatch.Length..].Trim();
        if(Regex.IsMatch(tail,@"^(?:opening|closing|balance|brought forward|saldo|oorgedra)\b",RegexOptions.IgnoreCase)) return null;
        var first=Money.Match(tail);
        if(!first.Success || !TryMoney(first.Groups["value"].Value,out var amount) || amount<=0) return null;
        var sign=first.Groups["sign"].Value.ToLowerInvariant();
        if(sign is "dr" or "dt") return null;
        var description=tail[..first.Index].Trim();
        if(description.Length==0) return null;
        var normalizedReference=Normalize(reference??"");
        var exact=normalizedReference.Length>=3 && Normalize(description).Contains(normalizedReference,StringComparison.Ordinal);
        var hint=(sign is "cr" or "kt" or "ct"?"Credit marker found. ":"Direction not confirmed — verify incoming payment. ")+(exact?"Matches saved reference.":"Different or unknown reference — verify tenant.");
        return new($"line-{index}",date,Trim(description,200),amount,"Payment",line,hint);
    }

    private static ImportCandidateDto? ParseInvoice(string line,int index,string kind,DateOnly month)
    {
        if(Regex.IsMatch(line,@"^\s*(?:total|balance|amount due|subtotal)\b",RegexOptions.IgnoreCase)) return null;
        var tax=Taxes.FirstOrDefault(rule=>Regex.IsMatch(line,rule.Pattern,RegexOptions.IgnoreCase));
        var rule=kind=="Tax"?tax:tax.Label is not null?default:Services.FirstOrDefault(rule=>Regex.IsMatch(line,rule.Pattern,RegexOptions.IgnoreCase));
        if(rule.Label is null) return null;
        var amounts=Money.Matches(line);
        if(amounts.Count==0 || !TryMoney(amounts[^1].Groups["value"].Value,out var amount) || amount==0) return null;
        var credit=amount<0 || amounts[^1].Groups["sign"].Value.ToLowerInvariant() is "cr" or "kt" or "ct" || rule.Label.Contains("REBATE",StringComparison.OrdinalIgnoreCase);
        var entryType=kind=="Tax"?(credit?"Income":"Expense"):(credit?"Credit":"Service");
        var hint=amounts.Count>1?"Multiple monetary values — verify the correct charge, not balance or VAT.":"Verify extracted amount against invoice.";
        return new($"line-{index}",month.AddMonths(1).AddDays(-1),rule.Label,Math.Abs(amount),entryType,line,hint);
    }

    private static string Normalize(string value)=>new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static string Trim(string value,int max)=>value.Length<=max?value:value[..max];
    private static bool TryMoney(string text,out decimal value)=>decimal.TryParse(text.Replace(",","").Replace(" ","").Replace('−','-'),NumberStyles.Number|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value);
    private static bool TryDate(string text,DateOnly month,out DateOnly date)
    {
        text=Regex.Replace(text,@"(?i)\bMrt\b","Mar"); text=Regex.Replace(text,@"(?i)\bMei\b","May");
        text=Regex.Replace(text,@"(?i)\bOkt\b","Oct"); text=Regex.Replace(text,@"(?i)\bDes\b","Dec");
        var formats=new[]{"yyyy-MM-dd","d/M/yyyy","d-M-yyyy","d/M/yy","d-M-yy","d MMM yyyy","dMMM yyyy"};
        if(DateOnly.TryParseExact(text,formats,CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out date)) return true;
        if(DateOnly.TryParseExact(text+" "+month.Year,new[]{"d/M yyyy","d-M yyyy","d MMM yyyy","dMMM yyyy"},CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out date))
        {
            if(month.Month==1 && date.Month==12) date=date.AddYears(-1);
            if(month.Month==12 && date.Month==1) date=date.AddYears(1);
            return true;
        }
        return false;
    }
}
