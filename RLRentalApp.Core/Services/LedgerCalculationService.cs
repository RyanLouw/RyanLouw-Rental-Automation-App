using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Services;

public sealed class LedgerCalculationService
{
    public IReadOnlyList<StatementRowDto> BuildRows(decimal openingBalance, IEnumerable<LedgerEntryDto> entries)
    {
        var balance = openingBalance;
        var rows = new List<StatementRowDto>();
        foreach (var entry in entries.OrderBy(e => e.Date).ThenBy(e => e.Id))
        {
            balance += entry.Amount;
            rows.Add(new StatementRowDto(entry.Id, entry.Date,
                IsRent(entry) ? "Rent" : entry.Description, entry.Amount, balance));
        }
        return rows;
    }

    public static bool IsRent(LedgerEntryDto entry) =>
        string.Equals(entry.EntryType, "Rent", StringComparison.OrdinalIgnoreCase);
}
