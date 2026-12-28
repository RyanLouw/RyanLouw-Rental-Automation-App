using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Core.Interfaces;

public interface IPropertyAdminDataAccess
{
    Task<IReadOnlyList<PropertyDto>> GetAsync(CancellationToken ct);
    Task<AdminResultDto> SaveAsync(PropertyRequest request, AdminChangeContextDto context, CancellationToken ct);
    Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, DateOnly today, AdminChangeContextDto context, CancellationToken ct);
}
public interface ITenantAdminDataAccess
{
    Task<IReadOnlyList<TenantDto>> GetAsync(CancellationToken ct);
    Task<AdminResultDto> SaveAsync(TenantRequest request, AdminChangeContextDto context, CancellationToken ct);
    Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, DateOnly today, AdminChangeContextDto context, CancellationToken ct);
}
public interface ILeaseAdminDataAccess
{
    Task<IReadOnlyList<LeaseAdminDto>> GetAsync(DateOnly today, CancellationToken ct);
    Task<IReadOnlyList<LeaseRateHistoryDto>> GetRatesAsync(int leaseId, CancellationToken ct);
    Task<AdminResultDto> StartAsync(StartLeaseRequest request, AdminChangeContextDto context, CancellationToken ct);
    Task<AdminResultDto> ChangeEndAsync(LeaseDateRequest request, bool renewal, AdminChangeContextDto context, CancellationToken ct);
    Task<AdminResultDto> AddRateAsync(RentRateRequest request, AdminChangeContextDto context, CancellationToken ct);
}
public interface IAdminAuditDataAccess
{
    Task<IReadOnlyList<AdminAuditDto>> GetAsync(CancellationToken ct);
    Task<IReadOnlyList<LedgerAuditDto>> GetLedgerAsync(CancellationToken ct);
}
