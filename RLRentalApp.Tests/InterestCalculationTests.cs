using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Services;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class InterestCalculationTests
{
    private readonly InterestCalculationService _service = new();
    private static readonly DateOnly Due = new(2027, 1, 4);
    private static readonly DateOnly End = new(2027, 1, 31);

    [Fact]
    public void PartialPayments_SplitPeriodsAndRoundOnlyTotal()
    {
        var result = _service.Calculate(Due, End, 4000m,
            [new(new(2027, 1, 5), 2000m), new(new(2027, 1, 15), 1000m)], .23m);
        Assert.Equal(new[] { 1, 10, 16 }, result.Periods.Select(p => p.Days).ToArray());
        Assert.Equal(new[] { 4000m, 2000m, 1000m }, result.Periods.Select(p => p.Principal).ToArray());
        Assert.Equal(25.21m, result.Total);
    }

    [Fact]
    public void NoPayments_AccruesToMonthEnd()
    {
        var quote = _service.Calculate(Due, End, 4000m, [], .23m);
        Assert.Equal(27, Assert.Single(quote.Periods).Days);
        Assert.Equal(68.05m, quote.Total);
    }

    [Fact]
    public void FullPayment_StopsFurtherInterest()
    {
        var quote = _service.Calculate(Due, End, 4000m, [new(new(2027, 1, 5), 4000m)], .23m);
        Assert.Equal(1, Assert.Single(quote.Periods).Days);
        Assert.Equal(2.52m, quote.Total);
    }

    [Fact]
    public void SameDayPaymentsAndOverpayment_AreGroupedAndNeverCreateNegativeInterest()
    {
        var quote = _service.Calculate(Due, End, 4000m,
            [new(new(2027, 1, 5), 3000m), new(new(2027, 1, 5), 2000m)], .23m);
        Assert.Single(quote.Periods);
        Assert.Equal(2.52m, quote.Total);
    }

    [Fact]
    public void NoOverdueBalanceProducesNoInterest()
    {
        Assert.Empty(_service.Calculate(Due, End, -50m, [], .23m).Periods);
    }

    [Fact]
    public void PaymentsOnDueDateAndAfterMonthEndAreNotAppliedToOpeningBalanceTwice()
    {
        var quote = _service.Calculate(Due, End, 4000m,
            [new(Due, 100m), new(End.AddDays(1), 4000m)], .23m);
        Assert.Equal(68.05m, quote.Total);
    }

    [Fact]
    public void LeapYearFebruary_UsesActualCalendarDaysAnd365DayBasis()
    {
        var quote = _service.Calculate(new(2028, 2, 4), new(2028, 2, 29), 1000m, [], .23m);
        Assert.Equal(25, Assert.Single(quote.Periods).Days);
        Assert.Equal(15.75m, quote.Total);
    }
}
