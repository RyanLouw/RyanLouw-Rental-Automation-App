using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.Core.Models.Requests;

public sealed class MonthlyChecklistRequest
{
    public int PropertyId {get;set;}
    public int LeaseScopeId {get;set;}
    public int? ReturnLeaseId {get;set;}
    public string Month {get;set;}="";
    public MonthlyStep Step {get;set;}
    public MonthlyDecision Decision {get;set;}
    public int Version {get;set;}
    public string Fingerprint {get;set;}="";
    public string? Reason {get;set;}
}
