using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Services;
using Xunit;
namespace RLRentalApp.Tests;
public sealed class SupplierTemplateTests
{
    private static readonly DateOnly Month=new(2027,1,1);
    private static SupplierRuleDto Rule(string name,string pattern,string type,int position=-1,bool required=false,
        decimal? min=null,decimal? max=null,decimal? deviation=50)=>new(name,pattern,false,type,position,true,required,min,max,deviation,6);
    private static SupplierTemplateDto Template(params SupplierRuleDto[] rules)=>new(1,3,"Test municipality","Municipality",true,1,rules);
    [Fact]
    public void OneDocumentUsesPropertyRulesAndKeepsOwnerRowsSeparate()
    {
        var template=Template(Rule("Basic water","Basic water","Expense"),Rule("Water","Water usage|Water consumption","Service",1),
            Rule("Levy","Levy","Expense"),Rule("Rates rebate","Rates rebate","Income"));
        var result=new DocumentExtractionService().ExtractSupplier("Water usage 1000.00 150.00 1150.00\nBasic water 200.00\nLevy 450.00\nRates rebate 100.00 Cr\nNew surcharge 55.00\nTotal 1805.00",template,Month);
        Assert.Equal(4,result.Candidates.Count);
        Assert.Equal(1000m,result.Candidates[0].Amount);
        Assert.Equal("Service",result.Candidates[0].EntryType);
        Assert.Equal("Expense",result.Candidates[1].EntryType);
        Assert.Equal("Income",result.Candidates[3].EntryType);
        Assert.DoesNotContain(result.Candidates,c=>c.Raw.Contains("New surcharge"));
        Assert.Equal("line-0",result.Candidates[0].Key);
    }
    [Fact]
    public void RangeAndAverageAreCalculatedFromRecordedMonthlyTotalsNotIndividualLines()
    {
        var template=Template(Rule("Water","Water","Service",min:100,max:3000),Rule("Levy","Levy","Expense",required:true));
        var history=new[]{new SupplierHistoryDto(new(2026,11,1),"Water","Service",400),
            new SupplierHistoryDto(new(2026,11,15),"Water","Service",600),new SupplierHistoryDto(new(2026,12,1),"Water","Service",1000),
            new SupplierHistoryDto(new(2026,12,1),"Water","Expense",-9000)};
        var row=new ImportCaptureDto("manual-water",Month,"Water",50,"Service");
        var validation=new SupplierValidationService();
        var low=validation.Check(template,Month,[],[row],history);
        Assert.Contains(low,c=>c.Warning&&c.Message.Contains("below"));
        Assert.Contains(low,c=>c.Warning&&c.Message.Contains("average R 1,000.00"));
        Assert.Contains(low,c=>c.Warning&&c.Description=="Levy");
        var high=validation.Check(template,Month,[],[row with {Amount=4000}],history);
        Assert.Contains(high,c=>c.Warning&&c.Message.Contains("exceeds"));
        var normal=validation.Check(template,Month,[],[row with {Amount=1000}],history);
        Assert.Contains(normal,c=>!c.Warning&&c.Description=="Water");
        Assert.NotEqual(SupplierValidationService.Fingerprint([row],low),SupplierValidationService.Fingerprint([row with {Amount=4000}],high));
    }
    [Fact]
    public void MissingAmountAndOverlappingRulesAreVisible()
    {
        var template=Template(Rule("Basic water","Basic water","Expense",2),Rule("Water","Water","Service"));
        var parsed=new DocumentExtractionService().ExtractSupplier("Basic water 100.00",template,Month);
        Assert.Empty(parsed.Candidates);
        Assert.Contains(parsed.Notices,n=>n.Contains("missing or zero"));
        var overlap=new DocumentExtractionService().ExtractSupplier("Basic water 100.00 115.00",template,Month);
        Assert.Single(overlap.Candidates);
        Assert.Contains(overlap.Notices,n=>n.Contains("multiple rules matched"));
    }
    [Fact]
    public void InvalidRuleCannotBeSaved()
    {
        var r=new SupplierTemplateRequest{PropertyId=1,Name="Rates",Rules=[new(){Description="Water",MatchText="water",AmountPosition=0}]};
        Assert.Null(new SupplierRuleService().Validate(r).Template);
        r.Rules[0].AmountPosition=1;r.Rules[0].Minimum=100;r.Rules[0].Maximum=50;
        Assert.Null(new SupplierRuleService().Validate(r).Template);
        r.Rules[0].Maximum=1000;
        Assert.NotNull(new SupplierRuleService().Validate(r).Template);
    }
    [Fact]
    public void NewRulesStartWithNoHistoryAndNoAutomaticCreditConversion()
    {
        var request=new SupplierTemplateRequest{PropertyId=1,Name="Municipality",Rules=[new(){Description="Water",MatchText="Water",Maximum=2000}]};
        var template=Assert.IsType<SupplierTemplateDto>(new SupplierRuleService().Validate(request).Template);
        var rule=Assert.Single(template.Rules);
        Assert.Equal(0,rule.HistoryMonths);
        Assert.False(rule.AutoCredit);
        Assert.Equal(0,SupplierValidationService.HistoryMonths(template));
        var extractor=new DocumentExtractionService();
        var extracted=extractor.ExtractSupplier("Water 1000.00\nWater -250.00\nWater 100.00 Cr",template,Month);
        Assert.Equal("Service",extracted.Candidates[0].EntryType);
        Assert.All(extracted.Candidates.Skip(1),c=>Assert.Equal("Unclassified",c.EntryType));
        Assert.Equal(2,extracted.Notices.Count);
        var selected=new ImportCaptureDto("line-0",Month,"Water",3000,"Service");
        var history=new[]{new SupplierHistoryDto(new(2026,11,1),"Water","Service",1000),new SupplierHistoryDto(new(2026,12,1),"Water","Service",1000)};
        var checks=new SupplierValidationService().Check(template,Month,extracted.Candidates,[selected],history);
        Assert.Contains(checks,c=>c.Warning&&c.Message.Contains("exceeds the maximum"));
        Assert.DoesNotContain(checks,c=>c.Message.Contains("average")||c.Message.Contains("insufficient"));
        request.Rules[0].HistoryMonths=1;
        template=Assert.IsType<SupplierTemplateDto>(new SupplierRuleService().Validate(request).Template);
        Assert.Equal(1,SupplierValidationService.HistoryMonths(template));
        Assert.Contains(new SupplierValidationService().Check(template,Month,extracted.Candidates,[selected],history),c=>c.Warning&&c.Message.Contains("average"));
    }
    [Fact]
    public void ExplicitOwnerRebateCanBeRecordedWithoutAutoCredit()
    {
        var request=new SupplierTemplateRequest{PropertyId=1,Name="Municipality",Rules=[new(){Description="Rates rebate",MatchText="Rates rebate",EntryType="Income"}]};
        var template=Assert.IsType<SupplierTemplateDto>(new SupplierRuleService().Validate(request).Template);
        var row=Assert.Single(new DocumentExtractionService().ExtractSupplier("Rates rebate 100.00 Cr",template,Month).Candidates);
        Assert.Equal("Income",row.EntryType);
        Assert.Equal(100m,row.Amount);
    }
}
