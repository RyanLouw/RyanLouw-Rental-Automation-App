namespace RLRentalApp.DataAccess.Entities;

internal sealed class BillingSettingsEntity
{
    public int Id { get; set; }
    public int DueDay { get; set; }
    public decimal AnnualInterestRate { get; set; }
    public decimal LatePaymentFee { get; set; }
}
