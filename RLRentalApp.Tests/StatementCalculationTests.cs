using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Services;
using Xunit;

namespace RLRentalApp.Tests;

public sealed class StatementCalculationTests
{
    private readonly StatementCalculationService _service = new(new LedgerCalculationService());
    private static readonly DateOnly Month = new(2026, 12, 1);
    private static LeaseLedgerDto Data(DateOnly? end = null) => new(
        new(1, 1, "Tenant A", "Demo Aloe", new(2026, 11, 1), end, 0),
        [
            new(1, new(2026, 11, 1), "Rent", "Rental", 10000m, "rent_rate"),
            new(2, new(2026, 11, 8), "Payment", "Payment received", -10000m, "payment"),
            new(3, Month, "Rent", "Rental", 10000m, "rent_rate"),
            new(4, Month.AddDays(9), "Payment", "Payment received", -3000m, "payment"),
            new(5, Month.AddDays(21), "Payment", "Payment received", -7000m, "payment"),
            new(6, Month.AddDays(24), "Service", "Water", 350m, "service_charge")
        ],
        [new(Month, 10000m)]);

    [Fact]
    public void MonthlyPreviewBringsPriorChargesForwardAndShowsNextRentOnce()
    {
        var statement = _service.Build(Data(), Month, true);
        Assert.Equal(new DateOnly(2027, 1, 4), statement.DueDate);
        Assert.Equal(10000m, statement.OpeningBalance);
        Assert.Equal(4, statement.Rows.Count);
        Assert.Equal(10350m, statement.Total);
        Assert.Equal("Rent", statement.Rows.Last().Description);
        Assert.True(statement.Rows.Last().IsProjected);
        Assert.Equal(0m, statement.Rows[1].Balance);
    }

    [Fact]
    public void EndedLeaseIncludesLastServicesWithoutNextRent()
    {
        var statement = _service.Build(Data(Month.AddMonths(1).AddDays(-1)), Month, true);
        Assert.Equal(350m, statement.Total);
        Assert.DoesNotContain(statement.Rows, r => r.Description == "Rent");
    }

    [Fact]
    public void UserCanExcludeProjectedRent()
    {
        Assert.Equal(350m, _service.Build(Data(), Month, false).Total);
    }

    [Fact]
    public void PostedNextRentIsNotDuplicatedOrSilentlyHidden()
    {
        var data = Data();
        data = data with { Entries = data.Entries.Append(new LedgerEntryDto(7, Month.AddMonths(1), "Rent", "Rental", 10000m, "rent_rate")).ToList() };
        var statement = _service.Build(data, Month, false);
        Assert.Equal(10350m, statement.Total);
        Assert.Single(statement.Rows.Where(r => r.Description == "Rent"));
        Assert.False(statement.Rows.Last().IsProjected);
    }
    [Fact]
    public void CustomDueDayIsUsedForNextStatement()
    {
        var statement = _service.Build(Data(), Month, true, dueDay: 7);
        Assert.Equal(new DateOnly(2027, 1, 7), statement.DueDate);
    }
}
