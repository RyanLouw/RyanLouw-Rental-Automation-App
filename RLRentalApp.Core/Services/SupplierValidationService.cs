using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Services;

/// <summary>Checks proposed monthly totals against property history, never changes a monetary value.</summary>
public sealed class SupplierValidationService
{
    public static int HistoryMonths(SupplierTemplateDto template)=>template.Rules.Where(r=>r.DeviationPercent>0).Select(r=>r.HistoryMonths).DefaultIfEmpty(0).Max();

    public IReadOnlyList<SupplierCheckDto> Check(SupplierTemplateDto template,DateOnly month,
        IReadOnlyList<ImportCandidateDto> candidates,IReadOnlyList<ImportCaptureDto> selected,IReadOnlyList<SupplierHistoryDto> history,
        IReadOnlyList<string>? notices=null)
    {
        var checks=new List<SupplierCheckDto>();
        foreach(var notice in notices??[])checks.Add(new("Extraction",notice,true));
        for(var i=0;i<template.Rules.Count;i++)
        {
            var rule=template.Rules[i];
            if(rule.EntryType=="Ignore")continue;
            var rows=selected.Where(r=>candidates.Any(c=>c.Key==r.Key&&c.RuleIndex==i)||
                !candidates.Any(c=>c.Key==r.Key&&c.RuleIndex.HasValue)&&LabelMatches(r.Description,rule.Description)&&SameDestination(r.EntryType,rule.EntryType)).ToList();
            if(rows.Count==0)
            {
                if(rule.Required&&!candidates.Any(c=>c.RuleIndex==i&&c.AlreadyImported))
                    checks.Add(new(rule.Description,"Expected charge was not selected or could not be extracted.",true));
                continue;
            }
            if(rows.Any(r=>!LabelMatches(r.Description,rule.Description)||!SameDestination(r.EntryType,rule.EntryType)))
                checks.Add(new(rule.Description,"The extracted description or ledger destination has been changed.",true));
            foreach(var group in rows.GroupBy(r=>r.EntryType))
            {
                var matching=history.Where(h=>LabelMatches(h.Description,rule.Description)&&h.EntryType.Equals(group.Key,StringComparison.OrdinalIgnoreCase)).ToList();
                var current=matching.Where(h=>h.Date>=month&&h.Date<month.AddMonths(1)).Sum(h=>Math.Abs(h.Amount));
                var total=current+group.Sum(r=>r.Amount);
                if(rule.Minimum is { } min&&total<min)checks.Add(new(rule.Description,$"Proposed month total {Money(total)} is below the minimum {Money(min)}.",true));
                if(rule.Maximum is { } max&&total>max)checks.Add(new(rule.Description,$"Proposed month total {Money(total)} exceeds the maximum {Money(max)}.",true));
                var samples=matching.Where(h=>h.Date<month&&h.Date>=month.AddMonths(-rule.HistoryMonths))
                    .GroupBy(h=>new{h.Date.Year,h.Date.Month}).Select(g=>g.Sum(h=>Math.Abs(h.Amount))).ToList();
                if(rule.HistoryMonths>0&&rule.DeviationPercent is decimal pct&&pct>0)
                {
                    if(samples.Count<Math.Min(2,rule.HistoryMonths)||samples.Average()==0)
                    {
                        checks.Add(new(rule.Description,$"Proposed month total {Money(total)}; insufficient comparable history ({samples.Count} recorded months).",false));
                    }
                    else
                    {
                        var avg=samples.Average();var low=Math.Max(0,avg*(1-pct/100));var high=avg*(1+pct/100);
                        checks.Add(new(rule.Description,$"Proposed month total {Money(total)}; average {Money(avg)} over {samples.Count} recorded months; expected {Money(low)}–{Money(high)}.",total<low||total>high));
                    }
                }
            }
        }
        foreach(var row in selected.Where(r=>candidates.Any(c=>c.Key==r.Key&&c.EntryType=="Unclassified")))
            checks.Add(new(row.Description,"Unclassified source line: verify the selected amount and destination.",true));
        return checks;
    }
    private static bool LabelMatches(string a,string b)=>a.Trim().Equals(b.Trim(),StringComparison.OrdinalIgnoreCase);
    private static bool SameDestination(string a,string b)=>SupplierRuleService.IsOwner(a)==SupplierRuleService.IsOwner(b);
    private static string Money(decimal amount)=>"R "+amount.ToString("N2",CultureInfo.InvariantCulture);
    public static string Fingerprint(IReadOnlyList<ImportCaptureDto> rows,IReadOnlyList<SupplierCheckDto> checks)=>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {rows,checks}))));
}
