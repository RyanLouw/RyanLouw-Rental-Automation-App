using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Services;

namespace RLRentalApp.Core.Managers;

public sealed class StatementManager(ILedgerDataAccess dataAccess, StatementCalculationService statements,
    InterestCalculationService interest)
{
    public async Task<StatementVm?> GetAsync(int leaseId, DateOnly month, bool includeNextRent, CancellationToken ct)
    {
        var data = await dataAccess.GetLeaseLedgerAsync(leaseId, ct);
        if (data is null) return null;
        var statement = statements.Build(data, month, includeNextRent);
        var due = statement.PeriodStart.AddDays(3);
        var principal = data.Lease.OpeningOutstanding + data.Entries.Where(e => e.Date <= due).Sum(e => e.Amount);
        var payments = data.Entries.Where(e => string.Equals(e.EntryType, "Payment", StringComparison.OrdinalIgnoreCase)
                && e.Amount < 0).Select(e => new PaymentEventDto(e.Date, -e.Amount));
        // Preview only. The credit/fee eligibility policy and persistence will be approved separately.
        var quote = interest.Calculate(due, statement.PeriodEnd, principal, payments, 0.23m);
        return new(statement, quote, includeNextRent);
    }
}
