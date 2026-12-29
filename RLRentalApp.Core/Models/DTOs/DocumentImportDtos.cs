namespace RLRentalApp.Core.Models.DTOs;

public sealed record ImportCandidateDto(string Key, DateOnly Date, string Description, decimal Amount, string EntryType, string Raw, string Hint, int? RuleIndex = null, bool AlreadyImported = false,string? LegacyKey=null,DateOnly? InvoiceDate=null,string? SourceLabel=null,int SourceAmountPosition=-1,IReadOnlyList<decimal>? AvailableAmounts=null,bool SourceCredit=false);
public sealed record ImportDocumentDto(long Id, string FileName, string Kind, int PropertyId, int? LeaseId, DateOnly Month,
    string RawText, IReadOnlyList<ImportCandidateDto> Candidates, string ActorId, string Hash, SupplierTemplateDto? Template = null, IReadOnlyList<string>? Notices = null);
public sealed record ImportSaveResultDto(bool Success, string Message, int Saved = 0);
public sealed record ImportFileDto(string FileName, byte[] Content);
public sealed record ImportCaptureDto(string Key, DateOnly Date, string Description, decimal Amount, string EntryType);
public sealed record ImportBatchDto(ImportDocumentDto Document, IReadOnlyList<ImportCaptureDto> Rows, AuditActorDto Actor,
    DateTimeOffset ChangedAt, string Reason,IReadOnlyList<SupplierCheckDto>? AcknowledgedWarnings=null);
public sealed record TaxEntryDto(long Id, int PropertyId, DateOnly Date, string Description, string EntryType, decimal Amount, long? SourceFileId);
public sealed record TaxReportDto(int PropertyId, string PropertyName, DateOnly From, DateOnly To,
    IReadOnlyList<TaxEntryDto> Entries);

public sealed record SupplierBatchItemDto(ImportBatchDto? Posting,SupplierTemplateDto? LearnedTemplate);
