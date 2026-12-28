using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
namespace RLRentalApp.Core.Models.ViewModels;
public sealed record ImportReviewVm(ImportDocumentDto Document, string PropertyName, string? TenantName, ImportConfirmRequest Form);
public sealed record TaxPageVm(IReadOnlyList<PropertyDto> Properties, TaxReportDto? Report, DateOnly From, DateOnly To, int? PropertyId);
