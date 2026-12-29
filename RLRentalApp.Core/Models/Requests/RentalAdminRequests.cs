namespace RLRentalApp.Core.Models.Requests;

public sealed class PropertyRequest
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string Name { get; set; } = "";
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? Notes { get; set; }
    public DateOnly? RentTrackingStart { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class TenantRequest
{
    public int Id { get; set; }
    public int Version { get; set; }
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? PaymentReference { get; set; }
    public decimal DepositHeld { get; set; }
    public string? Notes { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class ArchiveRequest
{
    public int Id { get; set; }
    public int Version { get; set; }
    public bool Archive { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class StartLeaseRequest
{
    public int PropertyId { get; set; }
    public int TenantId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal MonthlyRent { get; set; }
    public string? Notes { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class LeaseDateRequest
{
    public int Id { get; set; }
    public int Version { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class RentRateRequest
{
    public int LeaseId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public decimal MonthlyRent { get; set; }
    public string Reason { get; set; } = "";
}
public sealed class CaptureTransactionRequest
{
    public int LeaseId { get; set; }
    public string Month { get; set; } = "";
    public string EntryType { get; set; } = "Payment";
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public string Reason { get; set; } = "";
}
