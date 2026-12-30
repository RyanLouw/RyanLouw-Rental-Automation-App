using System.Security.Cryptography;
using System.Text.Json;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Services;

/// <summary>Read-only rent coverage checks, by property month and individual contract.</summary>
public sealed class RentHistoryService
{
    public RentHistoryDto Build(PropertyDto property,IReadOnlyList<LeaseDto> leases,DateOnly through,
        MonthlyChecklistEvidenceDto evidence)
    {
        var tracking=property.EffectiveRentTrackingStart??through;
        var start=new DateOnly(tracking.Year,tracking.Month,1);
        var rows=new List<RentHistoryMonthDto>();
        var propertyLeases=leases.Where(l=>l.PropertyId==property.Id).OrderBy(l=>l.StartDate).ThenBy(l=>l.Id).ToList();
        for(var month=start;month<=through;month=month.AddMonths(1))
        {
            var relevant=propertyLeases.Where(l=>Active(l,month)||RentEntries(l,month,evidence).Count>0).ToList();
            if(relevant.Count==0)
            {
                var fingerprint=Fingerprint(new {property.Id,month,start,Vacant=true});
                var row=new RentHistoryMonthDto(0,"No active contract",month,0,0,0,"Vacancy unconfirmed",
                    "No contract covers this month. Confirm vacancy, or add the missing contract.",fingerprint,false,true,null);
                rows.Add(ApplyReview(property.Id,row,evidence));
            }
            else foreach(var lease in relevant)
                rows.Add(ApplyReview(property.Id,EvaluateLease(lease,month,evidence),evidence));
        }
        return new(start,rows);
    }

    public static bool Active(LeaseDto lease,DateOnly month)=>
        lease.StartDate<month.AddMonths(1)&&(lease.EndDate is null||lease.EndDate>=month);

    public static List<LedgerEntryDto> RentEntries(LeaseDto lease,DateOnly month,MonthlyChecklistEvidenceDto evidence)=>
        evidence.Ledger.Where(e=>e.LeaseId==lease.Id&&e.Entry.Date>=month&&e.Entry.Date<month.AddMonths(1)
            &&LedgerCalculationService.IsRent(e.Entry)).Select(e=>e.Entry).OrderBy(e=>e.Date).ThenBy(e=>e.Id).ToList();

    public static List<RentRateDto> Rates(LeaseDto lease,DateOnly month,MonthlyChecklistEvidenceDto evidence)
    {
        var due=lease.StartDate>month?lease.StartDate:month;
        return evidence.Rates.Where(r=>r.LeaseId==lease.Id&&r.Rate.EffectiveFrom<=due)
            .Select(r=>r.Rate).OrderBy(r=>r.EffectiveFrom).ThenBy(r=>r.Amount).ToList();
    }

    public static string RentFingerprint(LeaseDto lease,DateOnly month,MonthlyChecklistEvidenceDto evidence)
    {
        var terms=new {lease.StartDate,lease.EndDate,lease.OpeningOutstanding};
        var upcoming=RentEntries(lease,month,evidence);
        var rates=Rates(lease,month,evidence);
        return Fingerprint(new {terms,upcoming,rates});
    }

    public static RentHistoryMonthDto EvaluateLease(LeaseDto lease,DateOnly month,MonthlyChecklistEvidenceDto evidence)
    {
        var posted=RentEntries(lease,month,evidence);
        var rates=Rates(lease,month,evidence);
        var amount=rates.LastOrDefault()?.Amount;
        var total=posted.Sum(e=>e.Amount);
        var fingerprint=RentFingerprint(lease,month,evidence);
        RentHistoryMonthDto Row(string status,string detail,bool complete=false,bool approve=false)=>
            new(lease.Id,lease.TenantName,month,amount,total,posted.Count,status,detail,fingerprint,complete,approve,null);

        if(!Active(lease,month))
            return posted.Count==0?Row("Not applicable","Contract is not active this month.",true):
                Row("Outside contract","Rent was posted outside the contract. Correct the ledger.");
        var due=lease.StartDate>month?lease.StartDate:month;
        if(posted.Count>1)return Row("Duplicate rent","Multiple rent entries for this contract and month. Check and correct the ledger.");
        if(posted.Count==1&&(posted[0].Date<lease.StartDate||lease.EndDate is { } end&&posted[0].Date>end))
            return Row("Outside contract","The charge date is outside the contract. Correct the ledger.");
        if(posted.Count==1&&posted[0].Date!=due)
            return Row("Rent date needs correction",$"Recorded on {posted[0].Date:dd MMM yyyy}; expected {due:dd MMM yyyy}. Check the actual billing period.");
        if(amount is null)
            return Row("Missing rental rate","Set the correct contract rate, or explicitly confirm no rent was due.",approve:posted.Count==0);
        if(rates.Count>1&&rates.Where(r=>r.EffectiveFrom==rates[^1].EffectiveFrom).Select(r=>r.Amount).Distinct().Count()>1)
            return Row("Conflicting rental rates","Different rates are effective on the same date. Correct the contract rates.");
        if(posted.Count==0)
            return amount==0?Row("No rent due","The configured rental rate is zero.",true):
                Row("Missing rent","No charge recorded for this month. Verify, post the rent or approve an explicit waiver.",approve:true);
        if(posted[0].Amount<=0)
            return Row("Invalid rent amount","Rent must have a positive charge. Correct the ledger.");
        var partial=lease.StartDate>month||lease.EndDate is { } leaseEnd&&leaseEnd<month.AddMonths(1).AddDays(-1);
        if(total!=amount||partial)
            return Row(partial?"Partial month review":"Rent amount differs",
                "Check the agreed amount for this month's contract. Approve the difference with a reason or correct the ledger.",approve:true);
        return Row("Rent posted","One matching rent charge on the correct date.",true);
    }

    private static RentHistoryMonthDto ApplyReview(int propertyId,RentHistoryMonthDto row,MonthlyChecklistEvidenceDto evidence)
    {
        var saved=evidence.RentHistoryReviews?.FirstOrDefault(r=>r.PropertyId==propertyId&&r.LeaseScopeId==row.LeaseScopeId&&r.Month==row.Month);
        if(row.CanApprove&&saved is {Approved:true}&&saved.Fingerprint==row.Fingerprint)
            return row with {Complete=true,Status=row.LeaseScopeId==0?"Vacancy confirmed":"Exception approved",Saved=saved,CanApprove=false};
        // An explicit, reasoned prior-month rent waiver or rent adjustment is also evidence.
        var prior=evidence.Decisions.FirstOrDefault(d=>d.PropertyId==propertyId&&d.LeaseScopeId==row.LeaseScopeId
            &&d.Month==row.Month.AddMonths(-1)&&d.Step==MonthlyStep.Rent&&d.Fingerprint==row.Fingerprint);
        if(row.LeaseScopeId>0&&row.CanApprove&&prior is not null&&
            (row.Count==0&&prior.Decision==MonthlyDecision.NotApplicable||
             row.Count==1&&prior.Decision==MonthlyDecision.Reviewed&&!prior.Reason.StartsWith("Confirmed monthly review:",StringComparison.Ordinal)))
            return row with {Complete=true,Status="Previously approved",Detail=prior.Reason,CanApprove=false,Saved=saved};
        return row with {Saved=saved,Detail=saved is {Approved:true}&&!row.Complete?"Changed since the exception was approved. "+row.Detail:row.Detail};
    }

    public static string Fingerprint<T>(T evidence)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(evidence)));
}
