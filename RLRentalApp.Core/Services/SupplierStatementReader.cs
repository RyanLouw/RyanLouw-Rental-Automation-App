using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Services;

/// <summary>Reads dated invoice transactions from a Debit / Credit / Cumulative supplier statement.</summary>
public sealed class SupplierStatementReader
{
    // Nonzero monetary columns in this layout carry two decimals; zero is also printed without decimals.
    private const string Monetary=@"(?:[-−]?(?:\d{1,3}(?:[ ,\u00a0\u202f]\d{3})+|\d+)\.\d{2}|0)";
    private static readonly Regex Header=new(@"\bDate\s+Source\s+Description\s+Debit\s+Credit\s+Cumulative\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    private static readonly Regex InvoicePrefix=new(@"^\s*(?<date>\d{4}-\d{2}-\d{2})\s+Invoice\s+(?<invoice>[A-Z0-9_-]{1,60})\s+\(\s*Line\s+(?<number>\d{1,8})\s*\)\s*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    private static readonly Regex Columns=new($@"^(?<description>.+?)\s+(?<debit>{Monetary})\s+(?<credit>{Monetary})\s+(?<balance>{Monetary})\s*$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    private static readonly Regex BillingSuffix=new(@"\s+(?:January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\s+\d{4}\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    private static readonly Regex MeterPeriod=new(@"\s*\(\d{4}-\d{2}-\d{2}\s+to\s+\d{4}-\d{2}-\d{2}\)\s*(?:-\s*Previous\s*:.*)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    public static bool Recognizes(string text)=>Header.IsMatch(text)||text.Split('\n').Any(line=>InvoicePrefix.IsMatch(line));
    public SupplierExtractionDto Extract(string text,SupplierTemplateDto template,DateOnly postingMonth,DateOnly? requestedInvoiceMonth,bool discover=false)
    {
        var parsed=new List<StatementInvoiceRow>();var malformed=new List<(DateOnly Date,int Index)>();var dates=new List<DateOnly>();
        var notices=new List<string>();var candidates=new List<ImportCandidateDto>();var suggestions=new List<SupplierUnmatchedChargeDto>();
        var lines=text.Split('\n');
        for(var i=0;i<lines.Length;i++)
        {
            var line=lines[i].Trim();
            if(line.Length==0||line.Length>3000)continue;
            var prefix=InvoicePrefix.Match(line);
            if(!prefix.Success||!DateOnly.TryParseExact(prefix.Groups["date"].Value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))continue;
            dates.Add(new(date.Year,date.Month,1));
            var values=Columns.Match(line[prefix.Length..]);
            if(!values.Success||!TryMoney(values.Groups["debit"].Value,out var debit)||!TryMoney(values.Groups["credit"].Value,out var credit))
            {malformed.Add((date,i));continue;}
            var label=NormalizeDescription(values.Groups["description"].Value);
            if(label.Length==0||label.Length>200){malformed.Add((date,i));continue;}
            parsed.Add(new(i,date,prefix.Groups["invoice"].Value.ToUpperInvariant(),prefix.Groups["number"].Value,label,debit,credit,line));
        }
        var chosen=requestedInvoiceMonth??(dates.Count>0?dates.Max():(DateOnly?)null);
        if(chosen is null)
            return new([],["Invoice-table layout detected, but no dated invoice lines could be read. Check the PDF or capture manually."],[], "No readable invoice month.");
        var selected=parsed.Where(r=>r.Date.Year==chosen.Value.Year&&r.Date.Month==chosen.Value.Month).ToList();
        var summary=$"Invoice month: {chosen.Value:yyyy-MM}. Posting month: {postingMonth:yyyy-MM}. Other invoice months, payments, balances and cumulative totals ignored.";
        if(!dates.Contains(chosen.Value))
            notices.Add($"No invoice lines were found for {chosen.Value:yyyy-MM}. Choose the correct invoice month on the PDF.");
        if(malformed.Any(r=>r.Date.Year==chosen.Value.Year&&r.Date.Month==chosen.Value.Month))
            notices.Add("Some invoice lines in the selected month could not be read. Check the original PDF before saving.");
        var matchers=template.Rules.Select(r=>r.RegexMatch?SupplierRuleService.BuildMatcher(r):null).ToArray();
        var seen=new HashSet<string>();
        foreach(var row in selected)
        {
            var key=InvoiceKey(row.Date,row.Invoice,row.Number);
            if(!seen.Add(key)){notices.Add($"Repeated invoice {row.Invoice}, line {row.Number}: verify the source PDF; only one copy is shown.");continue;}
            // A body-corporate row must have a single nonzero transaction column. Balance is never a charge.
            if(row.Debit<0||row.Credit<0||row.Debit!=0&&row.Credit!=0){notices.Add($"Invoice {row.Invoice}, line {row.Number}: ambiguous Debit/Credit columns; review manually.");continue;}
            var amount=row.Debit!=0?row.Debit:row.Credit;
            if(amount<=0)continue;
            var matches=Enumerable.Range(0,template.Rules.Count).Where(j=>matchers[j]?.IsMatch(row.Description)??MatchesDescription(template.Rules[j].MatchText,row.Description)).ToList();
            if(matches.Count==0)
            {
                if(suggestions.Count<250)suggestions.Add(new(row.Description,amount,row.Credit>0,row.Date,row.Raw));
                if(discover&&candidates.Count>=250){notices.Add("More than 250 invoice charges. Review remaining charges manually.");break;}
                if(discover)candidates.Add(new(key,postingMonth.AddMonths(1).AddDays(-1),row.Description,amount,"Unclassified",row.Raw,$"Invoice {row.Invoice}, line {row.Number} — {(row.Credit>0?"Credit":"Debit")} column. Choose destination.",null,false,$"line-{row.Index}",row.Date,row.Description,1,null,row.Credit>0));
                continue;
            }
            if(candidates.Count>=250){notices.Add("More than 250 matching rows. Review remaining charges manually.");break;}
            var index=matches[0];var rule=template.Rules[index];var credit=row.Credit>0;
            if(rule.EntryType=="Ignore"&&!discover)continue;
            var type=rule.EntryType!="Ignore"&&rule.AutoCredit&&credit?SupplierRuleService.CreditType(rule.EntryType):rule.EntryType;
            var hint=$"Invoice {row.Invoice}, line {row.Number} ({row.Date:yyyy-MM-dd}) — {(credit?"Credit":"Debit")} column. Cumulative ignored.";
            if(credit&&(type is "Service" or "Expense")||!credit&&(type is "Credit" or "Income"))
            {
                type="Unclassified";hint+=" The configured destination conflicts with the debit/credit column. Choose explicitly.";
                notices.Add($"{row.Description}: debit/credit conflicts with the configured rule; not selected automatically.");
            }
            if(matches.Count>1&&!template.Name.StartsWith("Generic supplier",StringComparison.Ordinal)){hint+=" Multiple rules matched; first used.";notices.Add($"{row.Description}: multiple rules matched the invoice line. Verify priority.");}
            candidates.Add(new(key,postingMonth.AddMonths(1).AddDays(-1),rule.Description,amount,type,row.Raw,hint,index,false,$"line-{row.Index}",row.Date,row.Description,1,null,credit));
        }
        if(!discover&&candidates.Count==0&&selected.Count>0)notices.Add("No configured rules matched the invoice charges for the selected month. Add a rule for a charge description and test again.");
        return new(candidates,notices.Distinct().ToList(),suggestions,summary);
    }

    private static bool MatchesDescription(string alternatives,string description)=>
        alternatives.Split('|',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Any(x=>x.Equals(description,StringComparison.OrdinalIgnoreCase));

    private static string NormalizeDescription(string value)
    {
        value=Regex.Replace(value.Trim(),@"\s+"," ");
        return BillingSuffix.Replace(MeterPeriod.Replace(value,""),"").Trim();
    }
    public const string InvoiceKeyPrefix="invoice-v1-";
    private static string InvoiceKey(DateOnly date,string invoice,string number)=>
        InvoiceKeyPrefix+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{date:yyyy-MM-dd}|{invoice}|{number.TrimStart('0')}")));
    private static bool TryMoney(string value,out decimal result)=>decimal.TryParse(value.Replace(" ","").Replace(",","").Replace("\u00a0","").Replace("\u202f","").Replace('−','-'),
        NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out result);
    private sealed record StatementInvoiceRow(int Index,DateOnly Date,string Invoice,string Number,string Description,decimal Debit,decimal Credit,string Raw);
}
