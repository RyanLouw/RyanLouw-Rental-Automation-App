using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Core.Managers;

public sealed class LedgerEditorManager(ILedgerEditorDataAccess dataAccess, TimeProvider clock)
{
    public async Task<LedgerSaveResultDto> SaveAsync(LedgerEditRequest request, AuditActorDto actor, CancellationToken ct, bool requireUniqueRentMonth = false)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (request.LeaseId <= 0 || reason.Length is < 1 or > 500)
            return new(false, "Select a lease and enter a reason (up to 500 characters).");
        if (request.Changes is not { Count: > 0 and <= 500 })
            return new(false, "Provide between 1 and 500 changes.");
        if (request.Changes.Where(c => c.Id.HasValue).GroupBy(c => c.Id).Any(g => g.Count() > 1))
            return new(false, "A transaction cannot appear twice in one save.");
        if (string.IsNullOrWhiteSpace(actor.Id)) return new(false, "A signed-in user is required.");

        var changes = new List<LedgerChangeDto>();
        foreach (var row in request.Changes)
        {
            var (change, error) = Validate(row);
            if (change is null) return new(false, error!);
            changes.Add(change);
        }
        return await dataAccess.SaveAsync(new(request.LeaseId, reason, actor, clock.GetUtcNow(), changes, requireUniqueRentMonth), ct);
    }

    private static (LedgerChangeDto? Change, string? Error) Validate(LedgerChangeRequest row)
    {
        if (!Enum.IsDefined(row.Action) || row.Version < 0 ||
            (row.Action == LedgerChangeAction.Add ? row.Id is not null : row.Id is null or <= 0))
            return (null, "Invalid transaction identity or action.");
        if (row.Action == LedgerChangeAction.Delete)
            return (new(row.Action, row.Id, row.Version, default, "", "", 0, null), null);

        var type = row.EntryType?.Trim() ?? "";
        var description = row.Description?.Trim() ?? "";
        var reference = row.Reference?.Trim();
        if (row.Date.Year is < 1900 or > 9998 || type.Length is < 1 or > 50 ||
            description.Length is < 1 or > 300 || reference?.Length > 200)
            return (null, "Each transaction needs a valid date, type and description.");
        if (row.Amount is < -9999999999.99m or > 9999999999.99m || decimal.Round(row.Amount, 2) != row.Amount)
            return (null, "Amounts must fit the ledger and use at most two decimal places.");
        if (row.Action == LedgerChangeAction.Add && row.Amount == 0)
            return (null, "New financial transactions must have a non-zero amount.");

        var amount = row.Amount;
        if (type.Equals("Payment", StringComparison.OrdinalIgnoreCase) || type.Equals("Credit", StringComparison.OrdinalIgnoreCase))
            amount = -Math.Abs(amount);
        else if (new[] { "Rent", "Service", "Interest", "Late Fee" }.Contains(type, StringComparer.OrdinalIgnoreCase))
            amount = Math.Abs(amount);
        if (type.Equals("Rent", StringComparison.OrdinalIgnoreCase)) description = "Rent";
        return (new(row.Action, row.Id, row.Version, row.Date, type, description, amount,
            string.IsNullOrWhiteSpace(reference) ? null : reference), null);
    }
}
