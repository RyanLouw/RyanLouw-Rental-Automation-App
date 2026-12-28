using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Interfaces;

public interface ILedgerEditorDataAccess
{
    Task<LedgerSaveResultDto> SaveAsync(LedgerEditBatchDto batch, CancellationToken ct);
    Task<IReadOnlyList<LedgerAuditDto>> GetHistoryAsync(int leaseId, CancellationToken ct);
}
