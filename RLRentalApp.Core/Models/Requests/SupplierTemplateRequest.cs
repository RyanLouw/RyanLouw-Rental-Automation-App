namespace RLRentalApp.Core.Models.Requests;

public sealed class SupplierRuleRequest
{
    public string Description {get;set;}="";
    public string MatchText {get;set;}="";
    public bool RegexMatch {get;set;}
    public bool ExactDescription {get;set;}
    public string EntryType {get;set;}="Service";
    public int AmountPosition {get;set;}=-1;
    public bool Required {get;set;}
    public decimal? Minimum {get;set;}
    public decimal? Maximum {get;set;}
    public decimal? DeviationPercent {get;set;}=50;
    public int HistoryMonths {get;set;}=0;
}
public sealed class SupplierTemplateRequest
{
    public int Id {get;set;}
    public int PropertyId {get;set;}
    public int Version {get;set;}
    public string Name {get;set;}="";
    public string SupplierType {get;set;}="Municipality";
    public bool Active {get;set;}=true;
    public string? Reason {get;set;}
    public List<SupplierRuleRequest> Rules {get;set;}=[];
    public string? SampleText {get;set;}
}
