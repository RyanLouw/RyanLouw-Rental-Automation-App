using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Models.Requests;

public sealed record LedgerChangeRequest(LedgerChangeAction Action, long? Id, int Version,
    DateOnly Date, string? EntryType, string? Description, decimal Amount, string? Reference);
public sealed record LedgerEditRequest(int LeaseId, string? Reason, IReadOnlyList<LedgerChangeRequest>? Changes);
