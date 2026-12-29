using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Models.DTOs;

public sealed record MonthlyChecklistDecisionDto(int PropertyId,int LeaseScopeId,DateOnly Month,MonthlyStep Step,
    MonthlyDecision Decision,string Fingerprint,int Version,string Reason,string ActorName,DateTimeOffset ChangedAt);
public sealed record MonthlyLedgerEvidenceDto(int LeaseId,LedgerEntryDto Entry);
public sealed record MonthlyRateEvidenceDto(int LeaseId,RentRateDto Rate);
public sealed record MonthlySupplierRevisionDto(int PropertyId,int Id,int Version,bool Active);
public sealed record MonthlyChecklistEvidenceDto(IReadOnlyList<MonthlyLedgerEvidenceDto> Ledger,
    IReadOnlyList<MonthlyRateEvidenceDto> Rates,IReadOnlyList<TaxEntryDto> OwnerEntries,
    IReadOnlyList<MonthlySupplierRevisionDto> Suppliers,IReadOnlyList<MonthlyChecklistDecisionDto> Decisions,
    IReadOnlyList<RentHistoryReviewDto>? RentHistoryReviews=null);
public sealed record MonthlyChecklistStepDto(MonthlyStep Step,MonthlyStatus Status,string Label,string Detail,string Fingerprint,
    MonthlyChecklistDecisionDto? Saved,bool CanReview,bool CanSkip,bool CanReopen,bool RequiresReason=false)
{
    public bool Complete=>Status is MonthlyStatus.Reviewed or MonthlyStatus.NotApplicable or MonthlyStatus.Posted;
}
public sealed record MonthlyLeaseChecklistDto(LeaseDto Lease,IReadOnlyList<MonthlyChecklistStepDto> Steps)
{
    public bool ExcludeProjectedRent=>Steps.Any(s=>s.Step==MonthlyStep.Rent&&s.Status==MonthlyStatus.NotApplicable);
}
public sealed record MonthlyPropertyChecklistDto(PropertyDto Property,MonthlyChecklistStepDto OwnerExpenses,IReadOnlyList<MonthlyLeaseChecklistDto> Contracts,RentHistoryDto? RentHistory=null)
{
    public int Total=>1+Contracts.Sum(c=>c.Steps.Count);
    public int Completed=>(OwnerExpenses.Complete?1:0)+Contracts.Sum(c=>c.Steps.Count(s=>s.Complete));
    public bool IsComplete=>Completed==Total&&(RentHistory?.Complete!=false);
}
public sealed record MonthlyChecklistDto(DateOnly Month,IReadOnlyList<MonthlyPropertyChecklistDto> Properties,int? SelectedPropertyId,int? SelectedLeaseId)
{
    public MonthlyPropertyChecklistDto? Selected=>Properties.FirstOrDefault(p=>p.Property.Id==SelectedPropertyId);
    public MonthlyLeaseChecklistDto? SelectedContract=>Selected?.Contracts.FirstOrDefault(c=>c.Lease.Id==SelectedLeaseId);
    public int CompletedProperties=>Properties.Count(p=>p.IsComplete);
}
