namespace RLRentalApp.DataAccess.Entities;
internal sealed class SourceFileEntity
{
    public long Id {get;set;}
    public string FileName {get;set;}="";
    public string? ContentType {get;set;}
    public string? Hash {get;set;}
    public string? Kind {get;set;}
    public string? Status {get;set;}
    public string? RawText {get;set;}
    public byte[]? Content {get;set;}
    public int? PropertyId {get;set;}
    public int? LeaseId {get;set;}
    public DateOnly? Month {get;set;}
    public string? ActorId {get;set;}
    public string? Candidates {get;set;}
    public string? SupplierSnapshot {get;set;}
    public string? SupplierNotices {get;set;}
}
internal sealed class PropertyTaxEntryEntity
{
    public long Id {get;set;}
    public int PropertyId {get;set;}
    public DateOnly Date {get;set;}
    public string Description {get;set;}="";
    public string EntryType {get;set;}="";
    public decimal Amount {get;set;}
    public long? SourceFileId {get;set;}
}
internal sealed class ImportPostingEntity
{
    public long Id {get;set;}
    public long SourceFileId {get;set;}
    public string Hash {get;set;}="";
    public string Kind {get;set;}="";
    public int ScopeId {get;set;}
    public string RowKey {get;set;}="";
    public long? LedgerEntryId {get;set;}
    public long? TaxEntryId {get;set;}
}
