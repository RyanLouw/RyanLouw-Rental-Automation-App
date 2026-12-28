using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Models.DTOs;

public sealed record LedgerChangeDto(LedgerChangeAction Action, long? Id, int Version,
    DateOnly Date, string EntryType, string Description, decimal Amount, string? Reference);
public sealed record AuditActorDto(string Id, string Name);
public sealed record LedgerEditBatchDto(int LeaseId, string Reason, AuditActorDto Actor,
    DateTimeOffset Timestamp, IReadOnlyList<LedgerChangeDto> Changes, bool RequireUniqueRentMonth = false);
public sealed record LedgerSaveResultDto(bool Success, string Message, bool Conflict = false, int Saved = 0,
    IReadOnlyList<LedgerEntryDto>? Entries = null);
public sealed record LedgerAuditDto(long Id, long LedgerEntryId, string Action, string Actor,
    DateTimeOffset ChangedAt, string Reason, string? BeforeJson, string? AfterJson, int LeaseId = 0);
