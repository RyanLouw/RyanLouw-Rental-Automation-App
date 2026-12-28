namespace RLRentalApp.DataAccess.Entities;

internal sealed class PropertyEntity { public int Id { get; set; } public string Name { get; set; } = ""; }
internal sealed class TenantEntity { public int Id { get; set; } public string FullName { get; set; } = ""; public decimal CurrentAmountOutstanding { get; set; } }
internal sealed class LeaseEntity
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int TenantId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}
internal sealed class LedgerEntryEntity
{
    public long Id { get; set; }
    public int LeaseId { get; set; }
    public DateOnly EntryDate { get; set; }
    public string EntryType { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string SourceTable { get; set; } = "";
}
internal sealed class RentRateEntity
{
    public int Id { get; set; }
    public int LeaseId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public decimal Amount { get; set; }
}
