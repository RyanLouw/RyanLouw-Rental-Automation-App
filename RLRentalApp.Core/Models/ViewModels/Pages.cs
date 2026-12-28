using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Models.ViewModels;

public sealed record LedgerVm(IReadOnlyList<LeaseDto> Leases, LeaseDto? SelectedLease,
    decimal OpeningBalance, IReadOnlyList<StatementRowDto> Rows, decimal ClosingBalance, IReadOnlyList<LedgerEntryDto> Entries, IReadOnlyList<LedgerAuditDto> AuditHistory);
public sealed record StatementVm(StatementDto Statement, InterestQuoteDto Interest, BillingSettingsDto Settings, bool IncludeNextRent);
public sealed class LoginVm
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Error { get; set; }
}
