using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Core.Models.ViewModels;

public sealed record PropertyAdminVm(IReadOnlyList<PropertyDto> Properties, PropertyRequest Form);
public sealed record TenantAdminVm(IReadOnlyList<TenantDto> Tenants, TenantRequest Form);
public sealed record LeaseAdminVm(IReadOnlyList<LeaseAdminDto> Leases, IReadOnlyList<PropertyDto> Properties,
    IReadOnlyList<TenantDto> Tenants, StartLeaseRequest Form, LeaseAdminDto? Selected, IReadOnlyList<LeaseRateHistoryDto> Rates);
public sealed record AdminAuditVm(IReadOnlyList<AdminAuditDto> Administration, IReadOnlyList<LedgerAuditDto> Ledger);
public sealed record DashboardVm(DateOnly Month, IReadOnlyList<LeaseDto> Leases, LeaseDto? Selected,
    int ActiveProperties, int ActiveLeases, decimal MonthlyPayments, decimal MonthlyServices,
    StatementVm? Statement, IReadOnlyList<LedgerEntryDto> MonthlyEntries,IReadOnlyList<SupplierTemplateDto>? SupplierTemplates=null,MonthlyChecklistDto? Checklist=null);
public sealed record CaptureVm(CaptureTransactionRequest Form, LeaseDto Lease);
