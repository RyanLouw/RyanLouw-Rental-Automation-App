namespace RLRentalApp.Core.Models.DTOs;

public sealed record LeaseDto(int Id, int TenantId, string TenantName, string PropertyName,
    DateOnly StartDate, DateOnly? EndDate, decimal OpeningOutstanding, string? PropertyAddress = null, string? PaymentReference = null, int PropertyId = 0);
public sealed record LedgerEntryDto(long Id, DateOnly Date, string EntryType, string Description, decimal Amount, string SourceTable, string? Reference = null, int Version = 0, long? SourceFileId = null);
public sealed record RentRateDto(DateOnly EffectiveFrom, decimal Amount);
public sealed record LeaseLedgerDto(LeaseDto Lease, IReadOnlyList<LedgerEntryDto> Entries, IReadOnlyList<RentRateDto> RentRates);
public sealed record StatementRowDto(long? Id, DateOnly Date, string Description, decimal Amount, decimal Balance, bool IsProjected = false);
public sealed record InterestPeriodDto(DateOnly From, DateOnly To, int Days, decimal Principal, decimal AnnualRate, decimal Interest);
public sealed record InterestQuoteDto(IReadOnlyList<InterestPeriodDto> Periods, decimal Total);
public sealed record PaymentEventDto(DateOnly Date, decimal Amount);
public sealed record StatementDto(LeaseDto Lease, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly DueDate,
    decimal OpeningBalance, IReadOnlyList<StatementRowDto> Rows, decimal Total, IReadOnlyList<string> Warnings);
