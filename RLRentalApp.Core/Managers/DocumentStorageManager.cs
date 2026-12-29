using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Managers;

public sealed class DocumentStorageManager(IDocumentStorageDataAccess data)
{
    public async Task<DriveStatusDto?> StatusAsync(CancellationToken ct)
    {
        var c=await data.ConnectionAsync(ct);
        return c is null?null:new(c.Email,c.RootName,c.RootId);
    }
    public Task<AdminResultDto> ConnectAsync(DriveConnectionDto connection,AuditActorDto actor,CancellationToken ct)=>
        data.SetConnectionAsync(connection,actor,ct);
    public Task<AdminResultDto> DisconnectAsync(AuditActorDto actor,CancellationToken ct)=>data.SetConnectionAsync(null,actor,ct);
    public Task<IReadOnlyList<StorageJobDto>> ListAsync(CancellationToken ct)=>data.ListAsync(ct);
    public Task<AdminResultDto> QueueAsync(long id,AuditActorDto actor,CancellationToken ct)=>data.QueueAsync(id,actor,ct);
    public Task<AdminResultDto> ArchiveAsync(ArchiveDocumentDto doc,CancellationToken ct)=>
        (doc.Content.Length is >0 and <=10485760) && (doc.Category is "Statements" or "Tax reports")
            ?data.ArchiveAsync(doc,ct):Task.FromResult(new AdminResultDto(false,"Invalid archive document."));
}
