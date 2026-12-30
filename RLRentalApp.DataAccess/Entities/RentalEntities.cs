namespace RLRentalApp.DataAccess.Entities;

internal sealed class PropertyEntity { public int Id { get; set; } public string Name { get; set; } = ""; public string? AddressLine1 { get; set; } public string? AddressLine2 { get; set; } public string? Notes { get; set; } public bool IsActive { get; set; } public int Version { get; set; } public DateTime CreatedAt { get; set; } public DateOnly? RentTrackingStart { get; set; } }
internal sealed class TenantEntity { public int Id { get; set; } public string FullName { get; set; } = ""; public decimal CurrentAmountOutstanding { get; set; } public string? PaymentReference { get; set; } public string? Email { get; set; } public string? Phone { get; set; } public string? Notes { get; set; } public bool IsActive { get; set; } public decimal DepositHeld { get; set; } public int Version { get; set; } }
internal sealed class LeaseEntity
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int TenantId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; }
    public decimal? OpeningOutstanding { get; set; }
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
    public int PropertyId { get; set; }
    public int TenantId { get; set; }
    public long SourceId { get; set; }
    public string? Reference { get; set; }
    public int Version { get; set; }
    public long? SourceFileId { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
internal sealed class RentRateEntity
{
    public int Id { get; set; }
    public int LeaseId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public string? Notes { get; set; }
    public decimal Amount { get; set; }
}
internal sealed class ManualEntryEntity
{
    public long Id { get; set; }
    public int LeaseId { get; set; }
    public DateOnly EntryDate { get; set; }
    public string EntryType { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}
internal sealed class LedgerAuditEntity
{
    public long Id { get; set; }
    public int LeaseId { get; set; }
    public long LedgerEntryId { get; set; }
    public string Action { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    public DateTimeOffset ChangedAt { get; set; }
    public string Reason { get; set; } = "";
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}

internal sealed class AdminAuditEntity
{
    public long Id { get; set; }
    public string EntityType { get; set; } = "";
    public int EntityId { get; set; }
    public string Action { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    public DateTimeOffset ChangedAt { get; set; }
    public string Reason { get; set; } = "";
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}
