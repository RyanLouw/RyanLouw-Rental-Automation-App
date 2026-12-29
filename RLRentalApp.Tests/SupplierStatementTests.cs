using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Services;
using Xunit;
namespace RLRentalApp.Tests;

public sealed class SupplierStatementTests
{
    // An anonymized, synthetic statement with the same date/column layout.
    private const string Statement="""
Date Source Description Debit Credit Cumulative
2026-11-01 Balance b/f 24035.24 0 24 035.24
2026-11-01 Invoice DEMO001 (Line 1) Levies November 2026 1966.54 0 26 001.78
2026-11-01 Invoice DEMO001 (Line 2) CSOS Levies 29.33 0 26 031.11
2026-12-01 Invoice DEMO002 (Line 1) Levies December 2026 1966.54 0 28 410.27
2026-12-01 Invoice DEMO002 (Line 2) CSOS Levies 29.33 0 28 439.60
2026-12-02 BANK Payment thank you 0 1350.47 29 056.96
2027-01-01 Invoice DEMO003 (Line 1) Levies January 2027 2163.19 0 31 220.15
2027-01-01 Invoice DEMO003 (Line 2) CSOS Levies 33.26 0 31 253.41
2027-01-01 Invoice DEMO003 (Line 3) Water (2026-11-01 to 2026-12-01) - Previous: 1081.11 0 32 334.52
2899, Current: 2923 - Usage: 24
2027-01-01 Invoice DEMO003 (Line 4) Electricity (2026-11-01 to 2026-12-01) - Previous: 1141.91 0 33 476.43
112114, Current: 112455 - Usage: 341
2027-01-01 Invoice DEMO003 (Line 5) Electricity surcharge 52.23 0 33 734.65
2027-01-01 Invoice DEMO003 (Line 6) Communal water 225.53 0 34 280.25
15 883.94 4 819.75 4 389.57 3 963.70 5 223.29
Total Due R 34 280.25
""";
    private static readonly DateOnly PostingMonth=new(2026,12,1);
    private static SupplierRuleDto Rule(string name,string type="Expense")=>new(name,name,false,type,-1,false,false,null,null,50,0);
    private static SupplierTemplateDto Template(params SupplierRuleDto[] rules)=>new(1,1,"Body corp","Body corporate",true,1,rules);

    [Fact]
    public void OnlyLatestInvoiceMonthAndExactChargeNameAreMatched()
    {
        var result=new DocumentExtractionService().ExtractSupplier(Statement,Template(Rule("Levies")),PostingMonth);
        var levy=Assert.Single(result.Candidates);
        Assert.Equal(2163.19m,levy.Amount);
        Assert.Equal(new DateOnly(2027,1,1),levy.InvoiceDate);
        Assert.Equal(new DateOnly(2026,12,31),levy.Date);
        Assert.Equal("Expense",levy.EntryType);
        Assert.Contains("Debit column",levy.Hint);
        Assert.Equal(5,result.Unmatched!.Count);
        Assert.Contains(result.Unmatched!,c=>c.Description=="CSOS Levies"&&c.Amount==33.26m);
        Assert.Contains(result.Unmatched!,c=>c.Description=="Water"&&c.Amount==1081.11m);
        Assert.DoesNotContain(result.Unmatched!,c=>c.Description.Contains("Balance")||c.Description.Contains("Payment"));
    }

    [Fact]
    public void WaterAndElectricityDoNotMatchCommunalOrSurchargeRows()
    {
        var result=new DocumentExtractionService().ExtractSupplier(Statement,Template(Rule("Water","Service"),Rule("Electricity","Service")),PostingMonth);
        Assert.Equal(2,result.Candidates.Count);
        Assert.Equal(1081.11m,result.Candidates[0].Amount);
        Assert.Equal(1141.91m,result.Candidates[1].Amount);
        Assert.All(result.Candidates,r=>Assert.Equal("Service",r.EntryType));
    }

    [Fact]
    public void ExplicitInvoiceMonthAndStableInvoiceIdentity()
    {
        var extractor=new DocumentExtractionService();var template=Template(Rule("Levies"));
        var december=Assert.Single(extractor.ExtractSupplier(Statement,template,PostingMonth,new(2026,12,1)).Candidates);
        Assert.Equal(1966.54m,december.Amount);
        var jan=Assert.Single(extractor.ExtractSupplier(Statement,template,PostingMonth).Candidates);
        var reissued=Assert.Single(extractor.ExtractSupplier("Extra heading\n"+Statement+"\nNew footer",template,PostingMonth).Candidates);
        Assert.Equal(jan.Key,reissued.Key);
        Assert.NotEqual(jan.LegacyKey,reissued.LegacyKey);
        Assert.NotEqual(december.Key,jan.Key);
        var missing=extractor.ExtractSupplier(Statement,template,PostingMonth,new(2026,10,1));
        Assert.Empty(missing.Candidates);
        Assert.Contains(missing.Notices,n=>n.Contains("No invoice lines"));
    }

    [Fact]
    public void CreditColumnNeverBecomesAPositiveChargeSilently()
    {
        const string source="Date Source Description Debit Credit Cumulative\n2027-01-01 Invoice DEMO003 (Line 1) Levies January 2027 0 100.00 31 120.15";
        var extractor=new DocumentExtractionService();
        var row=Assert.Single(extractor.ExtractSupplier(source,Template(Rule("Levies")),PostingMonth).Candidates);
        Assert.Equal("Unclassified",row.EntryType);
        Assert.Equal(100m,row.Amount);
        var rebate=Assert.Single(extractor.ExtractSupplier(source,Template(Rule("Levies","Income")),PostingMonth).Candidates);
        Assert.Equal("Income",rebate.EntryType);
        Assert.Equal(100m,rebate.Amount);
    }
}
