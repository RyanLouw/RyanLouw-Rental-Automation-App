using RLRentalApp.Core.Services;
using Xunit;
namespace RLRentalApp.Tests;
public sealed class DocumentExtractionTests
{
    private readonly DocumentExtractionService _service=new();
    [Fact]
    public void BankExtractionRetainsAlternateReferencesAndSeparateSameAmountPayments()
    {
        var rows=_service.Extract("2027-01-04 DEMO ALOE 2,000.00 Cr\n2027-01-05 OTHER REF 2,000.00 Cr\n2027-01-05 CARD 100.00 Dr\n2027-01-06 UNKNOWN 300.00\n2027-01-01 Opening Balance 9000.00", "Payment",new(2027,1,1),"DEMO-ALOE");
        Assert.Equal(3,rows.Count);
        Assert.Equal("DEMO ALOE",rows[0].Description);
        Assert.Equal("OTHER REF",rows[1].Description);
        Assert.Contains("Matches saved reference",rows[0].Hint);
        Assert.Contains("Direction not confirmed",rows[2].Hint);
        Assert.NotEqual(rows[0].Key,rows[1].Key);
    }
    [Fact]
    public void OwnerExpenseAndTenantChargeAreSeparate()
    {
        const string text="Water 200.00\nElectricity 400.00\nBasic electricity 100.00\nLevy 900.00\nProperty Rates Residential REBATE 100.00\nTotal 1700.00";
        var services=_service.Extract(text,"Service",new(2027,1,1),null);
        var tax=_service.Extract(text,"Tax",new(2027,1,1),null);
        Assert.Equal(new[]{"Water","Electricity"},services.Select(x=>x.Description));
        Assert.Equal(3,tax.Count);
        Assert.Equal("Income",tax.Single(x=>x.Description.Contains("REBATE")).EntryType);
        Assert.Equal("Expense",tax.Single(x=>x.Description=="Levy").EntryType);
    }
    [Fact]
    public void BankStatementDateWithoutYearUsesSelectedPeriod()
    {
        var row=Assert.Single(_service.Extract("29 Dec REF 100.00 Cr","Payment",new(2027,1,1),null));
        Assert.Equal(new DateOnly(2026,12,29),row.Date);
    }
}
