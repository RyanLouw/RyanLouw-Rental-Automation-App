using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Services;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class RentHistoryTests
{
    private static readonly DateOnly Nov=new(2026,11,1), Dec=new(2026,12,1), Jan=new(2027,1,1);
    private static readonly PropertyDto Property=new(1,"Test property",null,null,null,true,0,Nov.AddDays(12));
    private static readonly LeaseDto Lease=new(10,1,"Old tenant","Test property",new(2020,1,1),null,0,PropertyId:1);
    private static readonly BillingSettingsDto Settings=new(4,.23m,200);
    private static readonly RentHistoryService Service=new();
    private static MonthlyLedgerEvidenceDto Rent(long id,int lease,DateOnly date,decimal amount=5000)=>
        new(lease,new(id,date,"Rent","Rent",amount,"test"));
    private static MonthlyChecklistEvidenceDto Evidence(params MonthlyLedgerEvidenceDto[] ledger)=>
        new(ledger,[new(Lease.Id,new(Nov.AddMonths(-1),5000))],[],[],[]);
    private static RentHistoryMonthDto Row(RentHistoryDto history,DateOnly month,int scope=10)=>
        history.Months.Single(r=>r.Month==month&&r.LeaseScopeId==scope);

    [Fact]
    public void TrackingStartsInPropertyRegistrationMonthAndFlagsMissingRent()
    {
        var result=Service.Build(Property,[Lease],Dec,Evidence(Rent(1,10,Dec)));
        Assert.Equal(Nov,result.Start);
        Assert.Equal(2,result.Months.Count);
        Assert.Equal("Missing rent",Row(result,Nov).Status);
        Assert.True(Row(result,Dec).Complete);
        Assert.Equal(1,result.Unresolved);
        var shortened=Service.Build(Property with {RentTrackingStart=Dec},[Lease],Dec,Evidence(Rent(1,10,Dec)));
        Assert.True(shortened.Complete);
    }

    [Fact]
    public void IncorrectDatesDuplicatesAndAmountDifferencesAreNotTreatedAsComplete()
    {
        var result=Service.Build(Property,[Lease],Dec,Evidence(Rent(1,10,Nov.AddDays(2)),Rent(2,10,Dec),Rent(3,10,Dec)));
        Assert.Equal("Rent date needs correction",Row(result,Nov).Status);
        Assert.False(Row(result,Nov).CanApprove);
        Assert.Equal("Duplicate rent",Row(result,Dec).Status);
        Assert.False(Row(result,Dec).CanApprove);
        var mismatch=Service.Build(Property,[Lease],Nov,Evidence(Rent(1,10,Nov,1000)));
        Assert.True(Row(mismatch,Nov).CanApprove);
        Assert.False(mismatch.Complete);
    }

    [Fact]
    public void ApprovedWaiverIsAuditedEvidenceAndInvalidatedByNewCharge()
    {
        var evidence=Evidence();
        var missing=Row(Service.Build(Property,[Lease],Nov,evidence),Nov);
        var approved=new RentHistoryReviewDto(1,10,Nov,true,missing.Fingerprint,1,"Rent waived","Admin",DateTimeOffset.UnixEpoch);
        evidence=evidence with {RentHistoryReviews=[approved]};
        Assert.True(Service.Build(Property,[Lease],Nov,evidence).Complete);
        var changed=Service.Build(Property,[Lease],Nov,evidence with {Ledger=[Rent(1,10,Nov,900)]});
        Assert.False(changed.Complete);
        Assert.Contains("Changed",Row(changed,Nov).Detail);
    }

    [Fact]
    public void VacancyRequiresExplicitConfirmationButNeverPostsRent()
    {
        var evidence=Evidence();
        var vacant=Service.Build(Property,[],Nov,evidence);
        var row=Row(vacant,Nov,0);
        Assert.Equal("Vacancy unconfirmed",row.Status);
        Assert.True(row.CanApprove);
        var saved=new RentHistoryReviewDto(1,0,Nov,true,row.Fingerprint,1,"No tenant","Admin",DateTimeOffset.UnixEpoch);
        Assert.True(Service.Build(Property,[],Nov,evidence with {RentHistoryReviews=[saved]}).Complete);
        Assert.False(Service.Build(Property,[Lease],Nov,evidence with {RentHistoryReviews=[saved]}).Complete);
    }

    [Fact]
    public void PriorMonthRentWaiverCarriesIntoHistoryAndTrackingGatesStatement()
    {
        var evidence=Evidence(Rent(1,10,Nov));
        var waiver=new MonthlyChecklistDecisionDto(1,10,Nov,MonthlyStep.Rent,MonthlyDecision.NotApplicable,
            RentHistoryService.RentFingerprint(Lease,Dec,evidence),1,"Rent waived","Admin",DateTimeOffset.UnixEpoch);
        Assert.True(Service.Build(Property,[Lease],Dec,evidence with {Decisions=[waiver]}).Complete);
        var rentHistory=Service.Build(Property,[Lease],Dec,evidence);
        var page=new MonthlyChecklistService().Build(Property,[Lease],Dec,evidence,Settings,rentHistory);
        Assert.Contains("historical rent issue",page.Contracts.Single().Steps.Single(s=>s.Step==MonthlyStep.Statement).Detail);
        Assert.False(page.IsComplete);
    }

    [Fact]
    public void TenantChangeRetainsFinalServicesAndOnlyNewContractReceivesNextRent()
    {
        var outgoing=Lease with {EndDate=Dec.AddMonths(1).AddDays(-1)};
        var incoming=Lease with {Id=20,TenantId=2,TenantName="New tenant",StartDate=Jan};
        var evidence=Evidence(Rent(1,10,Nov),Rent(2,10,Dec),Rent(3,20,Jan,7000)) with
        { Rates=[new(10,new(Nov,5000)),new(20,new(Jan,7000))] };
        var history=Service.Build(Property,[outgoing,incoming],Dec,evidence);
        Assert.True(history.Complete);
        var page=new MonthlyChecklistService().Build(Property,[outgoing,incoming],Dec,evidence,Settings,history);
        var old=page.Contracts.Single(c=>c.Lease.Id==10);var next=page.Contracts.Single(c=>c.Lease.Id==20);
        Assert.Equal(MonthlyStatus.NotApplicable,old.Steps.Single(s=>s.Step==MonthlyStep.Rent).Status);
        Assert.Equal("Final tenant services",old.Steps.Single(s=>s.Step==MonthlyStep.Services).Label);
        Assert.Equal(MonthlyStatus.NeedsReview,next.Steps.Single(s=>s.Step==MonthlyStep.Rent).Status);
        Assert.True(next.Steps.Single(s=>s.Step==MonthlyStep.Rent).CanReview);
        Assert.True(MonthlyChecklistService.Relevant(outgoing,Jan));
        Assert.False(MonthlyChecklistService.Relevant(outgoing,Jan.AddMonths(1)));
    }
}
