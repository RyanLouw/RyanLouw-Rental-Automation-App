namespace RLRentalApp.DataAccess.Entities;
internal sealed class SupplierTemplateEntity
{
    public int Id {get;set;}
    public int PropertyId {get;set;}
    public string Name {get;set;}="";
    public string SupplierType {get;set;}="";
    public bool Active {get;set;}=true;
    public int Version {get;set;}
    public string RulesJson {get;set;}="[]";
}
