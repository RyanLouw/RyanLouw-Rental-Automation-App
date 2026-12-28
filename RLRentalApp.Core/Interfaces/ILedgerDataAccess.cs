using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Interfaces;

public interface ILedgerDataAccess
{
    Task<IReadOnlyList<LeaseDto>> GetLeasesAsync(CancellationToken ct);
    Task<LeaseLedgerDto?> GetLeaseLedgerAsync(int leaseId, CancellationToken ct);
}
