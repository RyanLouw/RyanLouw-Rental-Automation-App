namespace RLRentalApp.DataAccess.Entities;
internal sealed class DriveConnectionEntity
{
    public int Id {get;set;}
    public string AccountSubject {get;set;}="";
    public string Email {get;set;}="";
    public string RootId {get;set;}="";
    public string RootName {get;set;}="";
    public string ProtectedToken {get;set;}="";
}
internal sealed class StorageJobEntity
{
    public long Id {get;set;}
    public long SourceFileId {get;set;}
    public string Key {get;set;}="";
    public int PropertyId {get;set;}
    public string PropertyName {get;set;}="";
    public DateOnly Month {get;set;}
    public string Category {get;set;}="";
    public string FileName {get;set;}="";
    public string Status {get;set;}="LocalStored";
    public int Attempts {get;set;}
    public DateTimeOffset NextAttempt {get;set;}
    public DateTimeOffset? LockedUntil {get;set;}
    public string? Claim {get;set;}
    public string? AccountSubject {get;set;}
    public string? RootId {get;set;}
    public string? RemoteId {get;set;}
    public string? Error {get;set;}
}
