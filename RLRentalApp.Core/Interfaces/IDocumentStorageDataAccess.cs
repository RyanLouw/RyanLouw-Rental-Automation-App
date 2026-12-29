using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Interfaces;

public interface IDocumentStorageDataAccess
{
    Task<DriveConnectionDto?> ConnectionAsync(CancellationToken ct);
    Task<AdminResultDto> SetConnectionAsync(DriveConnectionDto? connection,AuditActorDto actor,CancellationToken ct);
    Task<IReadOnlyList<StorageJobDto>> ListAsync(CancellationToken ct);
    Task<AdminResultDto> QueueAsync(long id,AuditActorDto actor,CancellationToken ct);
    Task<AdminResultDto> ArchiveAsync(ArchiveDocumentDto document,CancellationToken ct);
    Task<StorageWorkDto?> ClaimAsync(CancellationToken ct);
    Task<bool> ReserveRemoteIdAsync(long id,string claim,string remoteId,CancellationToken ct);
    Task CompleteAsync(StorageWorkDto work,string? remoteId,string? error,CancellationToken ct);
}
