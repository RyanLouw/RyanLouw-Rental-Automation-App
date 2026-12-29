namespace RLRentalApp.Core.Models.DTOs;

public sealed record SupplierRuleDto(string Description,string MatchText,bool RegexMatch,string EntryType,
    int AmountPosition,bool AutoCredit,bool Required,decimal? Minimum,decimal? Maximum,decimal? DeviationPercent,int HistoryMonths,bool ExactDescription=false);
public sealed record SupplierTemplateDto(int Id,int PropertyId,string Name,string SupplierType,bool Active,int Version,
    IReadOnlyList<SupplierRuleDto> Rules);
public sealed record SupplierHistoryDto(DateOnly Date,string Description,string EntryType,decimal Amount);
public sealed record SupplierCheckDto(string Description,string Message,bool Warning);
public sealed record SupplierUnmatchedChargeDto(string Description,decimal Amount,bool Credit,DateOnly InvoiceDate,string Raw);
public sealed record SupplierExtractionDto(IReadOnlyList<ImportCandidateDto> Candidates,IReadOnlyList<string> Notices,
    IReadOnlyList<SupplierUnmatchedChargeDto>? Unmatched=null,string? Summary=null);
