using System.Security.Cryptography;
using System.Text.Json;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Services;

/// <summary>Combines observed financial evidence and audited monthly review decisions. Never posts transactions.</summary>
public sealed class MonthlyChecklistService
{
    public static bool Relevant(LeaseDto lease,DateOnly month)=>
        lease.StartDate<month.AddMonths(2)&&(lease.EndDate is null||lease.EndDate>=month);

    public MonthlyPropertyChecklistDto Build(PropertyDto property,IReadOnlyList<LeaseDto> leases,DateOnly month,
        MonthlyChecklistEvidenceDto evidence,BillingSettingsDto settings)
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
        var contracts=leases.Select(l=>BuildLease(l,month,next,evidence,settings,templates)).ToList();
        return new(property,ownerStep,contracts);
    }

    private static MonthlyLeaseChecklistDto BuildLease(LeaseDto lease,DateOnly month,DateOnly next,
        MonthlyChecklistEvidenceDto evidence,BillingSettingsDto settings,IReadOnlyList<MonthlySupplierRevisionDto> templates)
    {
        var ledger=evidence.Ledger.Where(e=>e.LeaseId==lease.Id).Select(e=>e.Entry).OrderBy(e=>e.Date).ThenBy(e=>e.Id).ToList();
        var priorAndCurrent=ledger.Where(e=>e.Date<next).ToList();
        var monthly=ledger.Where(e=>e.Date>=month&&e.Date<next).ToList();
        var payments=monthly.Where(e=>e.EntryType.Equals("Payment",StringComparison.OrdinalIgnoreCase)).ToList();
        var services=monthly.Where(e=>e.EntryType is "Service" or "Credit").ToList();
        var upcoming=ledger.Where(e=>e.Date>=next&&e.Date<next.AddMonths(1)&&LedgerCalculationService.IsRent(e)).ToList();
        var rates=evidence.Rates.Where(r=>r.LeaseId==lease.Id&&r.Rate.EffectiveFrom<=next).Select(r=>r.Rate).OrderBy(r=>r.EffectiveFrom).ToList();
        var terms=new {lease.StartDate,lease.EndDate,lease.OpeningOutstanding};
        MonthlyChecklistDecisionDto? Get(MonthlyStep step)=>Saved(evidence,lease.PropertyId,lease.Id,step);
        var paymentStep=Resolve(MonthlyStep.Payments,"Payments reconciled",
            payments.Count==0?"No payments recorded this month. Verify the bank statement, even if nothing was received.":
            $"{payments.Count} payment(s) recorded · R {Money(-payments.Sum(e=>e.Amount))} received. Confirm all payments are captured.",
            Fingerprint(payments),Get(MonthlyStep.Payments),payments.Count>0,canSkip:payments.Count==0);
        var serviceStep=Resolve(MonthlyStep.Services,"Tenant services",
            services.Count==0?"No services recorded. Review supplier bills or mark not applicable.":
            $"{services.Count} service / credit entr{(services.Count==1?"y":"ies")} · net R {Money(services.Sum(e=>e.Amount))}.",
            Fingerprint(new {services,templates}),Get(MonthlyStep.Services),services.Count>0,canSkip:services.Count==0);
        var rentFingerprint=Fingerprint(new {terms,upcoming,rates});
        var rentApplies=lease.StartDate<next.AddMonths(1)&&(lease.EndDate is null||lease.EndDate>=next);
        var rentSaved=Get(MonthlyStep.Rent);
        var cleanPosted=upcoming.Count==1&&upcoming[0].Amount>0&&upcoming[0].Date>=lease.StartDate&&(lease.EndDate is null||upcoming[0].Date<=lease.EndDate);
        var rentStep=Resolve(MonthlyStep.Rent,$"{next:MMMM yyyy} rent",
            upcoming.Count>0?$"{upcoming.Count} posted rent entr{(upcoming.Count==1?"y":"ies")} · R {Money(upcoming.Sum(e=>e.Amount))}.":
            !rentApplies?"Contract is not active next month; no rent is expected.":
            rates.Count==0?"No rent rate is configured. Review the contract or mark rent not applicable.":
            $"Configured rent R {Money(rates[^1].Amount)}. Post rent or mark it not applicable.",
            rentFingerprint,rentSaved,upcoming.Count>0,canReview:upcoming.Count>0,canSkip:upcoming.Count==0,
            automatic:cleanPosted?MonthlyStatus.Posted:!rentApplies&&upcoming.Count==0?MonthlyStatus.NotApplicable:null);
        var feeStep=Resolve(MonthlyStep.Fees,"Interest and late fees reviewed",
            $"Annual interest {settings.AnnualInterestRate:P2}; configured late fee R {Money(settings.LatePaymentFee)}. Review the preview and decide whether fees apply. This step does not post fees.",
            Fingerprint(new {terms,priorAndCurrent,settings}),Get(MonthlyStep.Fees),monthly.Any(e=>e.EntryType is "Interest" or "LateFee" or "Late fee"));
        var prerequisites=new[]{paymentStep,serviceStep,rentStep,feeStep};
        var ready=prerequisites.All(s=>s.Complete);
        var excludeProjected=rentStep.Status==MonthlyStatus.NotApplicable;
        var statementFingerprint=Fingerprint(new {lease.TenantName,lease.PropertyName,lease.PropertyAddress,terms,priorAndCurrent,upcoming,rates,settings,
            excludeProjected,steps=prerequisites.Select(s=>new {s.Step,s.Status,s.Fingerprint,Version=s.Saved?.Version})});
        var statementStep=Resolve(MonthlyStep.Statement,"Statement reviewed",
            ready?"Review the current statement and download the draft if needed. This records review, not a frozen final statement.":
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
        MonthlyChecklistDecisionDto? saved,bool hasEvidence,bool canReview=true,bool canSkip=true,MonthlyStatus? automatic=null)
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
            automatic is null&&saved is {Decision:not MonthlyDecision.Pending});
    }

    private static string Money(decimal amount)=>amount.ToString("N2",System.Globalization.CultureInfo.InvariantCulture);
    private static string Fingerprint<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
