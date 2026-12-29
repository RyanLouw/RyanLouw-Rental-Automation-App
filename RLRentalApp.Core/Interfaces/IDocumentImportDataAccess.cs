using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
namespace RLRentalApp.Core.Interfaces;
public interface IDocumentImportDataAccess
{
    Task<long> StageAsync(ImportDocumentDto document, byte[] content, CancellationToken ct);
    Task<ImportDocumentDto?> GetAsync(long id, string actorId, CancellationToken ct);
    Task<ImportFileDto?> GetFileAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<string>> ImportedKeysAsync(ImportDocumentDto document,CancellationToken ct);
    Task<ImportSaveResultDto> SaveAsync(ImportBatchDto batch, CancellationToken ct);
    Task<ImportSaveResultDto> SaveSupplierBatchAsync(IReadOnlyList<SupplierBatchItemDto> items,AdminChangeContextDto context,CancellationToken ct);
}
public interface ITaxDataAccess
{
    Task<IReadOnlyList<TaxEntryDto>> GetAsync(int propertyId, DateOnly from, DateOnly toExclusive, CancellationToken ct);
    Task<ImportSaveResultDto> AddAsync(TaxCaptureRequest request, AdminChangeContextDto context, CancellationToken ct);
}
public interface IPdfTextReader
{
    string Read(byte[] content, string? password);
}
