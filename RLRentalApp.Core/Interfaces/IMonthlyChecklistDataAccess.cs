using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Interfaces;

public interface IMonthlyChecklistDataAccess
{
    Task<MonthlyChecklistEvidenceDto> GetAsync(DateOnly month,int[] propertyIds,int[] leaseIds,CancellationToken ct);
    Task<AdminResultDto> SaveRentHistoryAsync(RentHistoryReviewDto decision,int expectedVersion,AdminChangeContextDto context,CancellationToken ct);
    Task<AdminResultDto> SaveAsync(MonthlyChecklistDecisionDto decision,int expectedVersion,AdminChangeContextDto context,CancellationToken ct);
}
