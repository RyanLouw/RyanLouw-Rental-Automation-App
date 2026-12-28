using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Services;

/// <summary>Simple interest quote. Dates are inclusive cutoffs measured by elapsed calendar days.
/// Payments reduce principal on their transaction date; no compounding or ledger writes.</summary>
public sealed class InterestCalculationService
{
    public InterestQuoteDto Calculate(DateOnly dueDate, DateOnly endDate, decimal overdueBalance,
        IEnumerable<PaymentEventDto> payments, decimal annualRate)
    {
        if (endDate < dueDate) throw new ArgumentOutOfRangeException(nameof(endDate));
        if (annualRate < 0) throw new ArgumentOutOfRangeException(nameof(annualRate));
        if (payments.Any(p => p.Amount < 0)) throw new ArgumentException("Payment amounts must be positive.", nameof(payments));

        var cursor = dueDate;
        var principal = Math.Max(0, overdueBalance);
        var periods = new List<InterestPeriodDto>();
        foreach (var day in payments.Where(p => p.Date > dueDate && p.Date <= endDate)
                     .GroupBy(p => p.Date).OrderBy(g => g.Key))
        {
            AddPeriod(periods, cursor, day.Key, principal, annualRate);
            principal = Math.Max(0, principal - day.Sum(p => p.Amount));
            cursor = day.Key;
        }
        AddPeriod(periods, cursor, endDate, principal, annualRate);
        return new(periods, Math.Round(periods.Sum(p => p.Interest), 2, MidpointRounding.AwayFromZero));
    }

    private static void AddPeriod(List<InterestPeriodDto> periods, DateOnly from, DateOnly to,
        decimal principal, decimal rate)
    {
        var days = to.DayNumber - from.DayNumber;
        if (days <= 0 || principal <= 0) return;
        periods.Add(new(from, to, days, principal, rate, principal * rate * days / 365m));
    }
}
