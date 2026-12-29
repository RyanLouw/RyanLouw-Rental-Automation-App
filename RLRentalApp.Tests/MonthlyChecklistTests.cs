using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Services;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class MonthlyChecklistTests
{
    private static readonly DateOnly Month=new(2026,12,1);
    private static readonly PropertyDto Property=new(1,"Demo property",null,null,null,true,0);
    private static readonly LeaseDto Lease=new(3,4,"Demo tenant","Demo property",new(2026,1,1),null,0,PropertyId:1);
    private static readonly BillingSettingsDto Settings=new(4,.23m,200);
    private static readonly MonthlyChecklistEvidenceDto Empty=new([],[],[],[],[]);
    private static readonly MonthlyChecklistService Service=new();

    private static MonthlyLedgerEvidenceDto Entry(long id,DateOnly date,string type,decimal amount,int version=0)=>
        new(Lease.Id,new(id,date,type,type,amount,"manual",Version:version));

    private static MonthlyPropertyChecklistDto Build(MonthlyChecklistEvidenceDto evidence,LeaseDto? lease=null,DateOnly? month=null)=>
        Service.Build(Property,[lease??Lease],month??Month,evidence,Settings);

    private static MonthlyChecklistStepDto Step(MonthlyPropertyChecklistDto page,MonthlyStep step)=>
        step==MonthlyStep.OwnerExpenses?page.OwnerExpenses:page.Contracts.Single().Steps.Single(s=>s.Step==step);

    private static MonthlyChecklistDecisionDto Decision(MonthlyChecklistStepDto step,MonthlyDecision decision,DateOnly? month=null)=>
        new(Property.Id,step.Step==MonthlyStep.OwnerExpenses?0:Lease.Id,month??Month,step.Step,decision,step.Fingerprint,1,"Test review","Demo admin",DateTimeOffset.UnixEpoch);

    [Fact]
    public void ImportedRowsAndAlreadyPostedRentRequireReview()
    {
        var evidence=Empty with {Ledger=[Entry(1,Month.AddDays(4),"Payment",-300),Entry(2,Month.AddDays(5),"Service",100),Entry(3,Month.AddMonths(1),"Rent",5000)],Rates=[new(Lease.Id,new(Month,5000))]};
        var page=Build(evidence);
        Assert.Equal(MonthlyStatus.NeedsReview,Step(page,MonthlyStep.Payments).Status);
        Assert.Equal(MonthlyStatus.NeedsReview,Step(page,MonthlyStep.Services).Status);
        Assert.Equal(MonthlyStatus.NeedsReview,Step(page,MonthlyStep.Rent).Status);
        Assert.True(Step(page,MonthlyStep.Rent).CanReview);
        Assert.False(Step(page,MonthlyStep.Payments).CanSkip);
        Assert.False(Step(page,MonthlyStep.Statement).CanReview);
        Assert.False(Step(page,MonthlyStep.Email).CanReview);
        Assert.Equal(7,page.Total);
        Assert.Equal(0,page.Completed);
    }

    [Fact]
    public void NoContractHasOwnerOnlyAndOwnerReviewCanBeSkipped()
    {
        var page=Service.Build(Property,[],Month,Empty,Settings);
        Assert.Equal(1,page.Total);
        Assert.Empty(page.Contracts);
        Assert.True(page.OwnerExpenses.CanSkip);
        var saved=Decision(page.OwnerExpenses,MonthlyDecision.NotApplicable);
        var decided=Service.Build(Property,[],Month,Empty with {Decisions=[saved]},Settings);
        Assert.Equal(1,decided.Completed);
        var added=Service.Build(Property,[],Month,Empty with {Decisions=[saved],OwnerEntries=[new(1,1,Month,"Rates","Expense",-250,null)]},Settings);
        Assert.Equal(MonthlyStatus.Changed,added.OwnerExpenses.Status);
    }

    [Fact]
    public void SkipRentAndManualStatementEmailReviewReopenAfterChanges()
    {
        var evidence=Empty with {Ledger=[Entry(1,Month,"Payment",-300)]};
        var initial=Build(evidence);
        var decisions=new List<MonthlyChecklistDecisionDto> {
            Decision(Step(initial,MonthlyStep.Payments),MonthlyDecision.Reviewed),
            Decision(Step(initial,MonthlyStep.Services),MonthlyDecision.NotApplicable),
            Decision(Step(initial,MonthlyStep.Rent),MonthlyDecision.NotApplicable),
            Decision(Step(initial,MonthlyStep.Fees),MonthlyDecision.Reviewed)
        };
        evidence=evidence with {Decisions=decisions};
        var reviewed=Build(evidence);
        Assert.True(reviewed.Contracts.Single().ExcludeProjectedRent);
        Assert.True(Step(reviewed,MonthlyStep.Statement).CanReview);
        decisions.Add(Decision(Step(reviewed,MonthlyStep.Statement),MonthlyDecision.Reviewed));
        var statement=Build(evidence);
        Assert.True(Step(statement,MonthlyStep.Email).CanReview);
        decisions.Add(Decision(Step(statement,MonthlyStep.Email),MonthlyDecision.Reviewed));
        Assert.Equal(MonthlyStatus.Reviewed,Step(Build(evidence),MonthlyStep.Email).Status);
        var changed=Build(evidence with {Ledger=[Entry(1,Month,"Payment",-350,1)]});
        Assert.Equal(MonthlyStatus.Changed,Step(changed,MonthlyStep.Payments).Status);
        Assert.Equal(MonthlyStatus.Changed,Step(changed,MonthlyStep.Fees).Status);
        Assert.Equal(MonthlyStatus.Changed,Step(changed,MonthlyStep.Statement).Status);
        Assert.Equal(MonthlyStatus.Changed,Step(changed,MonthlyStep.Email).Status);
        Assert.False(Step(changed,MonthlyStep.Email).CanReview);
    }

    [Fact]
    public void EndedLeaseHasNoNextMonthRentAndApprovalsDoNotCarryToNextMonth()
    {
        var ended=Lease with {EndDate=Month.AddMonths(1).AddDays(-1)};
        var previous=Build(Empty,ended);
        Assert.Equal(MonthlyStatus.NotApplicable,Step(previous,MonthlyStep.Rent).Status);
        var decision=Decision(Step(previous,MonthlyStep.Services),MonthlyDecision.NotApplicable);
        var later=Build(Empty with {Decisions=[decision]},ended,Month.AddMonths(1));
        Assert.Equal(MonthlyStatus.Pending,Step(later,MonthlyStep.Services).Status);
    }

    [Fact]
    public void SharedOwnerReviewCountedOnceAcrossContracts()
    {
        var first=Service.Build(Property,[Lease,Lease with {Id=9}],Month,Empty,Settings);
        Assert.Equal(13,first.Total);
        var saved=Decision(first.OwnerExpenses,MonthlyDecision.Reviewed);
        var reviewed=Service.Build(Property,[Lease,Lease with {Id=9}],Month,Empty with {Decisions=[saved]},Settings);
        Assert.Equal(1,reviewed.Completed);
    }
}
