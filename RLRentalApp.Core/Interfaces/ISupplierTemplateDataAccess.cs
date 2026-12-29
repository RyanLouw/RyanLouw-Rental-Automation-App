using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Interfaces;
public interface ISupplierTemplateDataAccess
{
    Task<IReadOnlyList<SupplierTemplateDto>> ListAsync(int propertyId,CancellationToken ct);
    Task<AdminResultDto> SaveAsync(SupplierTemplateDto template,AdminChangeContextDto context,CancellationToken ct);
    Task<IReadOnlyList<SupplierHistoryDto>> HistoryAsync(int propertyId,DateOnly from,DateOnly toExclusive,CancellationToken ct);
}
