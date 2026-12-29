namespace RLRentalApp.Core.Models.DTOs;

public sealed record PropertyDto(int Id, string Name, string? AddressLine1, string? AddressLine2, string? Notes, bool IsActive, int Version, DateOnly? AddedOn = null, DateOnly? RentTrackingStart = null)
{
    public DateOnly? EffectiveRentTrackingStart => RentTrackingStart ?? AddedOn;
}
public sealed record TenantDto(int Id, string FullName, string? Email, string? Phone, string? PaymentReference,
    string? Notes, bool IsActive, decimal DepositHeld, int Version);
public sealed record LeaseAdminDto(int Id, int PropertyId, int TenantId, string PropertyName, string TenantName,
    DateOnly StartDate, DateOnly? EndDate, string? Notes, int Version, decimal? CurrentRent);
public sealed record LeaseRateHistoryDto(int Id, DateOnly EffectiveFrom, decimal Amount, string? Notes);
public sealed record AdminChangeContextDto(AuditActorDto Actor, DateTimeOffset Timestamp, string Reason);
public sealed record AdminResultDto(bool Success, string Message, int? Id = null);
public sealed record AdminAuditDto(long Id, string EntityType, int EntityId, string Action, string Actor,
    DateTimeOffset ChangedAt, string Reason, string? BeforeJson, string? AfterJson);
