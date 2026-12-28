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
