using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Services;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class SupplierLearningTests
{
    private static readonly DateOnly Month=new(2026,12,1);
    private static readonly SupplierTemplateDto Blank=new(0,1,"Unconfigured","Municipality",true,0,[]);
    private const string Sample="Municipality\nWater 100.00 120.00\nCommunal water 25.00\nNew environmental fee 10.00\nTotal Due 155.00\nBalance brought forward 2000.00";
    [Fact]
    public void DiscoverThenLearnAllDestinationsAndReuseAmountColumn()
    {
        var extractor=new DocumentExtractionService();
        var rows=extractor.ExtractSupplier(Sample,Blank,Month,discover:true).Candidates;
        Assert.Equal(3,rows.Count);
        Assert.All(rows,r=>Assert.Equal("Unclassified",r.EntryType));
        var doc=new ImportDocumentDto(1,"sample.pdf","Supplier",1,1,Month,Sample,rows,"demo","hash",Blank);
        var form=new SupplierFileReviewRequest{TemplateName="Municipality",SupplierType="Municipality",Rows=rows.Select((r,i)=>new SupplierClassificationRequest{
            Key=r.Key,Description=r.Description,Amount=r.Amount,EntryType=i==0?"Service":i==1?"Expense":"Ignore",AmountPosition=i==0?1:-1
        }).ToList()};
        var (template,error)=new SupplierLearningService(new SupplierRuleService()).Learn(doc,form);
        Assert.Null(error);Assert.NotNull(template);
        Assert.All(template!.Rules,r=>Assert.True(r.ExactDescription));
        var next=extractor.ExtractSupplier("Water 110.00 130.00\nCommunal water 27.00\nNew environmental fee 15.00\nUnseen levy 12.00",template,Month,discover:true).Candidates;
        Assert.Equal(110m,next[0].Amount);
        Assert.Equal("Service",next[0].EntryType);
        Assert.Equal("Expense",next[1].EntryType);
        Assert.Equal("Ignore",next[2].EntryType);
        Assert.Equal("Unclassified",next[3].EntryType);
    }
    [Fact]
    public void DatedDiscoveryShowsOnlyActualNewestInvoiceCharges()
    {
        var text="Date Source Description Debit Credit Cumulative\n2026-12-01 Invoice X001 (Line 1) Levies December 2026 100.00 0 100.00\n2027-01-01 Invoice X002 (Line 1) Levies January 2027 120.00 0 220.00\n2027-01-01 Invoice X002 (Line 2) CSOS Levies 15.00 0 235.00\n2027-01-02 Payment 0 20.00 215.00";
        var result=new DocumentExtractionService().ExtractSupplier(text,Blank,Month,discover:true);
        Assert.Equal(2,result.Candidates.Count);
        Assert.Equal(120m,result.Candidates[0].Amount);
        Assert.Equal("CSOS Levies",result.Candidates[1].SourceLabel);
        Assert.All(result.Candidates,c=>Assert.Equal("Unclassified",c.EntryType));
    }
}
