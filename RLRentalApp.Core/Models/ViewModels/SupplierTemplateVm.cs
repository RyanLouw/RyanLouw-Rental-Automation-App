using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
namespace RLRentalApp.Core.Models.ViewModels;
public sealed record SupplierTemplateVm(IReadOnlyList<PropertyDto> Properties,IReadOnlyList<SupplierTemplateDto> Templates,
    SupplierTemplateRequest Form,SupplierExtractionDto? Test=null,IReadOnlyList<SupplierCheckDto>? Checks=null);
