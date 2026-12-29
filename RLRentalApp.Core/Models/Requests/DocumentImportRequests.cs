namespace RLRentalApp.Core.Models.Requests;

public sealed class ImportRowRequest
{
    public string Key { get; set; } = "";
    public bool Selected { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string EntryType { get; set; } = "";
}
public sealed class ImportConfirmRequest
{
    public long DocumentId { get; set; }
    public string Reason { get; set; } = "";
    public List<ImportRowRequest> Rows { get; set; } = [];
    public bool ConfirmReviewed { get; set; }
    public bool ConfirmWarnings { get; set; }
    public string? WarningFingerprint { get; set; }
}
public sealed class TaxCaptureRequest
{
    public int PropertyId { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = "";
    public string EntryType { get; set; } = "Expense";
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
}
