namespace RLRentalApp.Core.Models.DTOs;

public sealed record DriveConnectionDto(string AccountSubject,string Email,string RootId,string RootName,string ProtectedToken);
public sealed record DriveStatusDto(string Email,string RootName,string RootId);
public sealed record StorageJobDto(long Id,long SourceFileId,string FileName,string PropertyName,DateOnly Month,string Category,
    string Status,int Attempts,string? Error,string? ExternalId);
public sealed record StorageWorkDto(long Id,string Claim,string Key,int PropertyId,string PropertyName,DateOnly Month,
    string Category,string FileName,byte[] Content,string AccountSubject,string RootId,int Attempts,string? RemoteId);
public sealed record ArchiveDocumentDto(int PropertyId,int? LeaseId,DateOnly Month,string Category,string FileName,byte[] Content,AuditActorDto Actor);
