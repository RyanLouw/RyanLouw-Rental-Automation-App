using RLRentalApp.Core.Models.Enums;

namespace RLRentalApp.DataAccess.Entities;

internal sealed class MonthlyChecklistEntity
{
    public int PropertyId {get;set;}
    // 0 is the property-wide owner expenses review; tenant steps use the lease ID.
    public int LeaseScopeId {get;set;}
    public DateOnly Month {get;set;}
    public MonthlyStep Step {get;set;}
    public MonthlyDecision Decision {get;set;}
    public string Fingerprint {get;set;}="";
    public int Version {get;set;}
    public string Reason {get;set;}="";
    public string ActorName {get;set;}="";
    public DateTimeOffset ChangedAt {get;set;}
}
