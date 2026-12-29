namespace RLRentalApp.Core.Models.Requests;

public sealed class SupplierBatchRequest
{
    public List<SupplierFileReviewRequest> Files { get; set; } = [];
    public string Reason { get; set; } = "Reviewed supplier invoices";
    public bool ConfirmReviewed { get; set; }
    public bool ConfirmWarnings { get; set; }
    public string? WarningFingerprint { get; set; }
}

public sealed class SupplierFileReviewRequest
{
    public long DocumentId { get; set; }
    public int TemplateId { get; set; }
    public int TemplateVersion { get; set; }
    public int ChooseTemplateId { get; set; }
    public string? InvoiceMonth { get; set; }
    public string? ChooseInvoiceMonth { get; set; }
    public string? TemplateName { get; set; }
    public string SupplierType { get; set; } = "Other";
    public bool Remember { get; set; }
    public bool Skip { get; set; }
    public List<SupplierClassificationRequest> Rows { get; set; } = [];
}

public sealed class SupplierClassificationRequest
{
    public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    public string EntryType { get; set; } = "Unclassified";
    public decimal Amount { get; set; }
    public int AmountPosition { get; set; } = -1;
}
