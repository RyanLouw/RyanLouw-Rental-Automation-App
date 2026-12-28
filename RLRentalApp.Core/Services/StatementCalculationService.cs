using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Services;

public sealed class StatementCalculationService(LedgerCalculationService ledger)
{
    public StatementDto Build(LeaseLedgerDto data, DateOnly month, bool includeNextRent, int dueDay = 4)
    {
        if (dueDay is < 1 or > 28) throw new ArgumentOutOfRangeException(nameof(dueDay));
        var start = new DateOnly(month.Year, month.Month, 1);
        var next = start.AddMonths(1);
        var end = next.AddDays(-1);
        var following = next.AddMonths(1);
        var warnings = new List<string>();

        // The previous statement includes this month's posted rent. Bring that amount
        // forward instead of charging the same rent again on the new statement.
        var priorEntries = data.Entries.Where(e => e.Date < start ||
            (e.Date >= start && e.Date < next && LedgerCalculationService.IsRent(e)));
        var opening = data.Lease.OpeningOutstanding + priorEntries.Sum(e => e.Amount);
        var visible = data.Entries.Where(e => e.Date >= start && e.Date < next &&
            !LedgerCalculationService.IsRent(e)).ToList();
        var nextRent = data.Entries.Where(e => e.Date >= next && e.Date < following &&
            LedgerCalculationService.IsRent(e)).ToList();

        // Never silently hide a posted financial entry on a preview.
        visible.AddRange(nextRent);
        var rows = ledger.BuildRows(opening, visible).ToList();
        var balance = rows.LastOrDefault()?.Balance ?? opening;

        var leaseActiveNextMonth = data.Lease.StartDate <= next &&
            (data.Lease.EndDate is null || data.Lease.EndDate >= next);
        if (nextRent.Count == 0 && leaseActiveNextMonth && includeNextRent)
        {
            var rate = data.RentRates.Where(r => r.EffectiveFrom <= next)
                .OrderByDescending(r => r.EffectiveFrom).FirstOrDefault();
            if (rate is null)
                warnings.Add("No rental rate is configured for next month.");
            else
            {
                balance += rate.Amount;
                rows.Add(new(null, next, "Rent", rate.Amount, balance, true));
                warnings.Add("Next month's rent is a draft projection only; it has not been posted to the ledger.");
            }
        }
        if (!includeNextRent && nextRent.Count > 0)
            warnings.Add("Already-posted rent cannot be excluded by a preview option.");
        if (data.Lease.StartDate > next && data.Lease.StartDate < following)
            warnings.Add("Lease starts partway through next month. Review the rental charge manually.");
        if (data.Lease.EndDate is { } leaseEnd && leaseEnd >= next && leaseEnd < following.AddDays(-1))
            warnings.Add("Lease ends partway through next month; review whether rent needs adjusting.");

        return new(data.Lease, start, end, next.AddDays(dueDay - 1), opening, rows, balance, warnings);
    }
}
