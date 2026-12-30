namespace RLRentalApp.Core.Models.Requests;

public sealed class RentHistoryReviewRequest
{
    public int PropertyId {get;set;}
    public int LeaseScopeId {get;set;}
    public int? ReturnLeaseId {get;set;}
    public string ProcessingMonth {get;set;}="";
    public DateOnly Month {get;set;}
    public bool Approved {get;set;}
    public string Fingerprint {get;set;}="";
    public int Version {get;set;}
    public string Reason {get;set;}="";
}
