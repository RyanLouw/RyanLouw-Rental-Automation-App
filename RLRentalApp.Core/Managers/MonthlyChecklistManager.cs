using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Services;
using static RLRentalApp.Core.Services.RentalAdminValidation;

namespace RLRentalApp.Core.Managers;

public sealed class MonthlyChecklistManager(IMonthlyChecklistDataAccess data,IPropertyAdminDataAccess properties,
    ILedgerDataAccess ledger,IBillingSettingsDataAccess settings,MonthlyChecklistService service,TimeProvider clock)
{
    public async Task<MonthlyChecklistDto> GetAsync(DateOnly month,int? selectedPropertyId,int? selectedLeaseId,CancellationToken ct,
        IReadOnlyList<PropertyDto>? allProperties=null,IReadOnlyList<LeaseDto>? allLeases=null)
    {
        allProperties??=await properties.GetAsync(ct);
        allLeases??=await ledger.GetLeasesAsync(ct);
        var visible=allProperties.Where(p=>p.IsActive||p.Id==selectedPropertyId||
            allLeases.Any(l=>l.PropertyId==p.Id&&MonthlyChecklistService.Relevant(l,month))).OrderBy(p=>p.Name).ToList();
        var ids=visible.Select(p=>p.Id).ToArray();
        var leases=allLeases.Where(l=>ids.Contains(l.PropertyId)&&(l.Id==selectedLeaseId||MonthlyChecklistService.Relevant(l,month))).ToList();
        var evidence=await data.GetAsync(month,ids,leases.Select(l=>l.Id).ToArray(),ct);
        var billing=await settings.GetAsync(ct);
        return new(month,visible.Select(p=>service.Build(p,leases.Where(l=>l.PropertyId==p.Id).ToList(),month,evidence,billing)).ToList(),
            selectedPropertyId,selectedLeaseId);
    }

    public async Task<AdminResultDto> UpdateAsync(MonthlyChecklistRequest request,DateOnly month,AuditActorDto actor,CancellationToken ct)
    {
        if(!Enum.IsDefined(request.Step)||!Enum.IsDefined(request.Decision)||request.PropertyId<=0||request.Version<0||
            request.Fingerprint is not {Length:64}||request.Step==MonthlyStep.OwnerExpenses&&request.LeaseScopeId!=0||
            request.Step!=MonthlyStep.OwnerExpenses&&request.LeaseScopeId<=0)
            return new(false,"Invalid checklist selection.");
        var page=await GetAsync(month,request.PropertyId,request.LeaseScopeId>0?request.LeaseScopeId:null,ct);
        var property=page.Selected;
        var step=request.Step==MonthlyStep.OwnerExpenses?property?.OwnerExpenses:
            page.SelectedContract?.Steps.FirstOrDefault(s=>s.Step==request.Step);
        if(step is null||property is null)return new(false,"Property, contract or step not found.");
        if(step.Fingerprint!=request.Fingerprint||(step.Saved?.Version??0)!=request.Version)
            return new(false,"The monthly information changed. Review the current figures before updating the checklist.");
        var allowed=request.Decision switch
        {
            MonthlyDecision.Reviewed=>step.CanReview,
            MonthlyDecision.NotApplicable=>step.CanSkip,
            MonthlyDecision.Pending=>step.CanReopen,
            _=>false
        };
        if(!allowed)return new(false,"This step cannot be marked that way yet. Review the outstanding steps or recorded transactions.");
        var reason=Clean(request.Reason);
        if(reason is null&&request.Decision==MonthlyDecision.Reviewed)reason=request.Step==MonthlyStep.Email?
            "Confirmed that the reviewed statement was sent externally.":"Confirmed monthly review: "+step.Label;
        if(!ReasonValid(reason))return new(false,"Enter a reason when skipping or reopening a step (maximum 500 characters).");
        var context=Context(clock,actor,reason!);
        var decision=new MonthlyChecklistDecisionDto(request.PropertyId,request.LeaseScopeId,month,request.Step,request.Decision,
            step.Fingerprint,request.Version,context.Reason,actor.Name,context.Timestamp);
        return await data.SaveAsync(decision,request.Version,context,ct);
    }
}
