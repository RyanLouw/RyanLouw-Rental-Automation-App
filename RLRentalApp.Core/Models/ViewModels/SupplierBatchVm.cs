using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Core.Models.ViewModels;

public sealed record SupplierBatchFileVm(ImportDocumentDto Document,SupplierFileReviewRequest Form,
    IReadOnlyList<SupplierCheckDto> Checks,string? Error);
public sealed record SupplierBatchVm(int PropertyId,int? LeaseId,DateOnly Month,string PropertyName,string? TenantName,
    IReadOnlyList<SupplierTemplateDto> Templates,IReadOnlyList<SupplierBatchFileVm> Files,SupplierBatchRequest Form,
    string WarningFingerprint,IReadOnlyList<string> UploadErrors);
