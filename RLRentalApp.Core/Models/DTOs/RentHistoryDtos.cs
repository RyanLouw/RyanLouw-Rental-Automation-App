namespace RLRentalApp.Core.Models.DTOs;

public sealed record RentHistoryReviewDto(int PropertyId,int LeaseScopeId,DateOnly Month,bool Approved,
    string Fingerprint,int Version,string Reason,string ActorName,DateTimeOffset ChangedAt);

public sealed record RentHistoryMonthDto(int LeaseScopeId,string TenantName,DateOnly Month,decimal? Expected,
    decimal Actual,int Count,string Status,string Detail,string Fingerprint,bool Complete,bool CanApprove,
    RentHistoryReviewDto? Saved)
{
    public bool CanReopen=>Saved?.Approved==true;
}

public sealed record RentHistoryDto(DateOnly Start,IReadOnlyList<RentHistoryMonthDto> Months)
{
    public int Unresolved=>Months.Count(r=>!r.Complete);
    public bool Complete=>Unresolved==0;
}
