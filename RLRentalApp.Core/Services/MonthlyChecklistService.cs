using System.Security.Cryptography;
using System.Text.Json;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Services;

/// <summary>Combines observed financial evidence and audited monthly review decisions. Never posts transactions.</summary>
public sealed class MonthlyChecklistService
{
    public static bool Relevant(LeaseDto lease,DateOnly month)=>
        lease.StartDate<month.AddMonths(2)&&(lease.EndDate is null||lease.EndDate>=month.AddMonths(-1));

    public MonthlyPropertyChecklistDto Build(PropertyDto property,IReadOnlyList<LeaseDto> leases,DateOnly month,
        MonthlyChecklistEvidenceDto evidence,BillingSettingsDto settings,RentHistoryDto? history=null)
    {
        var next=month.AddMonths(1);
        evidence=evidence with {Decisions=evidence.Decisions.Where(d=>d.Month==month).ToList()};
        var templates=evidence.Suppliers.Where(t=>t.PropertyId==property.Id&&t.Active).OrderBy(t=>t.Id).ToList();
        var owner=evidence.OwnerEntries.Where(t=>t.PropertyId==property.Id&&t.Date>=month&&t.Date<next).OrderBy(t=>t.Id).ToList();
        var ownerSaved=Saved(evidence,property.Id,0,MonthlyStep.OwnerExpenses);
        var ownerStep=Resolve(MonthlyStep.OwnerExpenses,"Owner expenses (tax)",
            owner.Count==0?$"No owner entries this month. {templates.Count} active supplier template(s). Confirm no expenses or mark not applicable.":
            $"{owner.Count} recorded owner entr{(owner.Count==1?"y":"ies")}; net expenses R {Money(-owner.Sum(t=>t.Amount))}.",
            Fingerprint(new {owner,templates}),ownerSaved,owner.Count>0,canSkip:owner.Count==0);
        var contracts=leases.Select(l=>BuildLease(l,month,next,evidence,settings,templates,history)).ToList();
        return new(property,ownerStep,contracts,history);
    }

    private static MonthlyLeaseChecklistDto BuildLease(LeaseDto lease,DateOnly month,DateOnly next,
        MonthlyChecklistEvidenceDto evidence,BillingSettingsDto settings,IReadOnlyList<MonthlySupplierRevisionDto> templates,RentHistoryDto? history)
    {
        var ledger=evidence.Ledger.Where(e=>e.LeaseId==lease.Id).Select(e=>e.Entry).OrderBy(e=>e.Date).ThenBy(e=>e.Id).ToList();
        var priorAndCurrent=ledger.Where(e=>e.Date<next).ToList();
        var monthly=ledger.Where(e=>e.Date>=month&&e.Date<next).ToList();
        var payments=monthly.Where(e=>e.EntryType.Equals("Payment",StringComparison.OrdinalIgnoreCase)).ToList();
        var services=monthly.Where(e=>e.EntryType is "Service" or "Credit").ToList();
        var upcoming=ledger.Where(e=>e.Date>=next&&e.Date<next.AddMonths(1)&&LedgerCalculationService.IsRent(e)).ToList();
        var rates=RentHistoryService.Rates(lease,next,evidence);
        var terms=new {lease.StartDate,lease.EndDate,lease.OpeningOutstanding};
        MonthlyChecklistDecisionDto? Get(MonthlyStep step)=>Saved(evidence,lease.PropertyId,lease.Id,step);
        var paymentStep=Resolve(MonthlyStep.Payments,"Payments reconciled",
            payments.Count==0?"No payments recorded this month. Verify the bank statement, even if nothing was received.":
            $"{payments.Count} payment(s) recorded · R {Money(-payments.Sum(e=>e.Amount))} received. Confirm all payments are captured.",
            Fingerprint(payments),Get(MonthlyStep.Payments),payments.Count>0,canSkip:payments.Count==0);
        var incoming=lease.StartDate>=next;
        var finalServices=lease.EndDate is { } end&&end<next;
        var serviceStep=Resolve(MonthlyStep.Services,finalServices?"Final tenant services":"Tenant services",
            incoming?(services.Count==0?"Contract has not started this month; no tenant services are expected.":"Services were recorded before the contract starts. Check the outgoing contract and correct the ledger."):
            services.Count==0?(finalServices?"Check any final supplier bills for the outgoing tenant, or mark not applicable.":"No services recorded. Review supplier bills or mark not applicable."):
            $"{services.Count} service / credit entr{(services.Count==1?"y":"ies")} · net R {Money(services.Sum(e=>e.Amount))}.",
            Fingerprint(new {services,templates,incoming,finalServices}),Get(MonthlyStep.Services),services.Count>0,
            canReview:!incoming||services.Count==0,canSkip:services.Count==0);
        var rent=RentHistoryService.EvaluateLease(lease,next,evidence);
        var rentApplies=RentHistoryService.Active(lease,next);
        var canReviewRent=rent.Count==1&&(rent.Complete||rent.CanApprove);
        var rentStep=Resolve(MonthlyStep.Rent,$"{next:MMMM yyyy} rent",
            upcoming.Count>0?$"Already posted: {upcoming.Count} rent entr{(upcoming.Count==1?"y":"ies")} · R {Money(rent.Actual)}. {rent.Detail}":
            !rentApplies?"Contract is not active next month; no rent is expected.":
            rent.Expected is null?rent.Detail:$"Configured rent R {Money(rent.Expected.Value)}. {rent.Detail}",
            rent.Fingerprint,Get(MonthlyStep.Rent),upcoming.Count>0,canReview:canReviewRent,canSkip:upcoming.Count==0,
            automatic:!rentApplies&&upcoming.Count==0?MonthlyStatus.NotApplicable:null,
            requiresReason:canReviewRent&&!rent.Complete);
        var feeStep=Resolve(MonthlyStep.Fees,"Interest and late fees reviewed",
            $"Annual interest {settings.AnnualInterestRate:P2}; configured late fee R {Money(settings.LatePaymentFee)}. Review the preview and decide whether fees apply. This step does not post fees.",
            Fingerprint(new {terms,priorAndCurrent,settings}),Get(MonthlyStep.Fees),monthly.Any(e=>e.EntryType is "Interest" or "LateFee" or "Late fee"));
        var prerequisites=new[]{paymentStep,serviceStep,rentStep,feeStep};
        var ready=prerequisites.All(s=>s.Complete)&&history?.Complete!=false;
        var excludeProjected=rentStep.Status==MonthlyStatus.NotApplicable;
        var statementFingerprint=Fingerprint(new {lease.TenantName,lease.PropertyName,lease.PropertyAddress,terms,priorAndCurrent,upcoming,rates,settings,
            excludeProjected,history=history?.Months.Select(r=>new {r.Month,r.LeaseScopeId,r.Fingerprint,r.Status,Version=r.Saved?.Version}),steps=prerequisites.Select(s=>new {s.Step,s.Status,s.Fingerprint,Version=s.Saved?.Version})});
        var statementStep=Resolve(MonthlyStep.Statement,"Statement reviewed",
            ready?"Review the current statement and download the draft if needed. This records review, not a frozen final statement.":
            history?.Complete==false?$"Resolve {history.Unresolved} historical rent issue(s) for this property before confirming the statement.":
            "Complete payments, services, next month's rent and fee review first.",
            statementFingerprint,Get(MonthlyStep.Statement),false,canReview:ready,canSkip:ready);
        var emailFingerprint=Fingerprint(new {statementFingerprint,statementStep.Status,Version=statementStep.Saved?.Version});
        var emailStep=Resolve(MonthlyStep.Email,"Email sent (manual confirmation)",
            statementStep.Status==MonthlyStatus.Reviewed?"Confirm only if you actually sent the reviewed statement externally. App email delivery is not enabled yet.":
            "Review the statement first. App email delivery is not enabled yet.",
            emailFingerprint,Get(MonthlyStep.Email),false,canReview:statementStep.Status==MonthlyStatus.Reviewed,canSkip:statementStep.Complete);
        return new(lease,[paymentStep,serviceStep,rentStep,feeStep,statementStep,emailStep]);
    }

    private static MonthlyChecklistDecisionDto? Saved(MonthlyChecklistEvidenceDto evidence,int property,int scope,MonthlyStep step)=>
        evidence.Decisions.FirstOrDefault(d=>d.PropertyId==property&&d.LeaseScopeId==scope&&d.Step==step);

    private static MonthlyChecklistStepDto Resolve(MonthlyStep step,string label,string detail,string fingerprint,
        MonthlyChecklistDecisionDto? saved,bool hasEvidence,bool canReview=true,bool canSkip=true,MonthlyStatus? automatic=null,bool requiresReason=false)
    {
        var status=automatic??(hasEvidence?MonthlyStatus.NeedsReview:MonthlyStatus.Pending);
        if(automatic is null&&saved is {Decision:not MonthlyDecision.Pending})
        {
            if(saved.Fingerprint!=fingerprint||saved.Decision==MonthlyDecision.Reviewed&&!canReview||saved.Decision==MonthlyDecision.NotApplicable&&!canSkip)
                status=MonthlyStatus.Changed;
            else status=saved.Decision==MonthlyDecision.Reviewed?MonthlyStatus.Reviewed:MonthlyStatus.NotApplicable;
        }
        if(status==MonthlyStatus.Changed)detail="Changed since the last confirmation. "+detail;
        return new(step,status,label,detail,fingerprint,saved,automatic is null&&canReview&&status!=MonthlyStatus.Reviewed,
            automatic is null&&canSkip&&status!=MonthlyStatus.NotApplicable,
            automatic is null&&saved is {Decision:not MonthlyDecision.Pending},requiresReason);
    }

    private static string Money(decimal amount)=>amount.ToString("N2",System.Globalization.CultureInfo.InvariantCulture);
    private static string Fingerprint<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
