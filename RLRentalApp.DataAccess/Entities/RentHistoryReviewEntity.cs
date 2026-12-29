namespace RLRentalApp.DataAccess.Entities;

internal sealed class RentHistoryReviewEntity
{
    public int PropertyId {get;set;}
    public int LeaseScopeId {get;set;}
    public DateOnly Month {get;set;}
    public bool Approved {get;set;}
    public string Fingerprint {get;set;}="";
    public int Version {get;set;}
    public string Reason {get;set;}="";
    public string ActorName {get;set;}="";
    public DateTimeOffset ChangedAt {get;set;}
}
