namespace RLRentalApp.Core.Models.DTOs;

public sealed record ImportCandidateDto(string Key, DateOnly Date, string Description, decimal Amount, string EntryType, string Raw, string Hint);
public sealed record ImportDocumentDto(long Id, string FileName, string Kind, int PropertyId, int? LeaseId, DateOnly Month,
    string RawText, IReadOnlyList<ImportCandidateDto> Candidates, string ActorId, string Hash);
public sealed record ImportSaveResultDto(bool Success, string Message, int Saved = 0);
public sealed record ImportFileDto(string FileName, byte[] Content);
public sealed record ImportCaptureDto(string Key, DateOnly Date, string Description, decimal Amount, string EntryType);
public sealed record ImportBatchDto(ImportDocumentDto Document, IReadOnlyList<ImportCaptureDto> Rows, AuditActorDto Actor,
    DateTimeOffset ChangedAt, string Reason);
public sealed record TaxEntryDto(long Id, int PropertyId, DateOnly Date, string Description, string EntryType, decimal Amount, long? SourceFileId);
public sealed record TaxReportDto(int PropertyId, string PropertyName, DateOnly From, DateOnly To,
    IReadOnlyList<TaxEntryDto> Entries);
