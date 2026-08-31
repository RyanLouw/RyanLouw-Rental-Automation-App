namespace RLRentalApp.Models;

public class HomeIndexVm
{
    public List<PropertyOptionVm> Properties { get; set; } = [];
}

public class PropertyOptionVm
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AddressLine1 { get; set; } = string.Empty;
    public string AddressLine2 { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class PropertyStatusVm
{
    public int PropertyId { get; set; }
    public string PropertyName { get; set; } = string.Empty;
    public string PropertyAddress { get; set; } = string.Empty;
    public bool IsPropertyActive { get; set; }
    public bool HasActiveLease { get; set; }
    public int? LeaseId { get; set; }
    public int? TenantId { get; set; }
    public string? TenantName { get; set; }
    public string? TenantEmail { get; set; }
    public string? PaymentReference { get; set; }
    public DateTime? LeaseStartDate { get; set; }
    public decimal? LatestRent { get; set; }
    public decimal OpeningOutstanding { get; set; }
    public decimal CurrentMonthServiceTotal { get; set; }
    public decimal CurrentMonthPaymentTotal { get; set; }
    public decimal CurrentBalance { get; set; }
}


public class ManualLateChargeRequestVm
{
    public int PropertyId { get; set; }
    public DateTime ChargeDate { get; set; }
    public decimal InterestAmount { get; set; }
    public bool AddLetterFee { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public class ManualLateChargeResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int AddedCount { get; set; }
}

public class SendTenantEmailRequestVm
{
    public int PropertyId { get; set; }
    public DateTime? StatementMonth { get; set; }
}

public class SendTenantEmailResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string RecipientEmail { get; set; } = string.Empty;
}

public class PropertyStatementVm
{
    public int PropertyId { get; set; }
    public int LeaseId { get; set; }
    public int TenantId { get; set; }
    public string PropertyName { get; set; } = string.Empty;
    public string PropertyAddress { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public string PaymentReference { get; set; } = string.Empty;
    public decimal OpeningOutstanding { get; set; }
    public decimal CurrentBalance { get; set; }
    public DateTime StatementMonth { get; set; }
    public List<PropertyStatementEntryVm> Entries { get; set; } = [];
}

public class PropertyStatementEntryVm
{
    public long StatementEntryId { get; set; }
    public DateTime EntryDate { get; set; }
    public string EntryType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal RunningBalance { get; set; }
    public bool CanEdit { get; set; }
}


public class PropertyStatementPdfVm
{
    public byte[] PdfBytes { get; set; } = [];
    public string FileName { get; set; } = string.Empty;
    public string? GoogleDriveFileId { get; set; }
}

public class ServicePdfParseResultVm
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public bool DocumentUploaded { get; set; }
    public string DocumentMessage { get; set; } = string.Empty;
    public ElectricityParseVm Electricity { get; set; } = new();
    public WaterParseVm Water { get; set; } = new();
    public SewerageParseVm Sewerage { get; set; } = new();
    public RefuseParseVm Refuse { get; set; } = new();
    public decimal? BasicElectricityAmount { get; set; }
    public decimal? BasicWaterAmount { get; set; }
    public decimal? BasicSewerageAmount { get; set; }
    public decimal? PropertyRatesResidentialAmount { get; set; }
    public decimal? PropertyRatesRebate1Amount { get; set; }
    public decimal? PropertyRatesRebate2Amount { get; set; }
    public decimal? PropertyRatesResidentialRebateAmount { get; set; }
    public decimal? LevyAmount { get; set; }
    public decimal? CsosAmount { get; set; }
    public decimal? HoaAmount { get; set; }
    public decimal? LevySecurityAmount { get; set; }
    public decimal? CommunalElectricityAmount { get; set; }
    public decimal? CommunalWaterAmount { get; set; }
    public decimal? ElectricityDemandChargeAmount { get; set; }
    public decimal? ElectricitySurchargeAmount { get; set; }
    public decimal? ElectricityBasicChargeAmount { get; set; }
    public string RawTextPreview { get; set; } = string.Empty;
    public List<ServiceAmountReviewVm> Reviews { get; set; } = [];
    public ServicePdfProfileVm Profile { get; set; } = new();
}

public class ServicePdfProfileVm
{
    public int PropertyId { get; set; }
    public string ElectricitySearchTerms { get; set; } = string.Empty;
    public string WaterSearchTerms { get; set; } = string.Empty;
    public string SewerageSearchTerms { get; set; } = string.Empty;
    public string RefuseSearchTerms { get; set; } = string.Empty;
    public Dictionary<string, string> TaxSearchTerms { get; set; } = [];
}

public class ServiceAmountReviewVm
{
    public string Field { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal? PreviousAmount { get; set; }
    public bool RequiresConfirmation { get; set; }
    public string Explanation { get; set; } = string.Empty;
    public string SourceText { get; set; } = string.Empty;
}

public class ElectricityParseVm
{
    public decimal? OldReading { get; set; }
    public decimal? NewReading { get; set; }
    public decimal? LeviedAmount { get; set; }
}


public class WaterParseVm
{
    public decimal? OldReading { get; set; }
    public decimal? NewReading { get; set; }
    public decimal? LeviedAmount { get; set; }
}

public class SewerageParseVm
{
    public string Date { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public decimal? AmountInclVat { get; set; }
}

public class RefuseParseVm
{
    public string Date { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public decimal? AmountInclVat { get; set; }
}



public class SaveServicesRequestVm
{
    public int PropertyId { get; set; }
    public DateTime BillingPeriod { get; set; }
    public decimal? ElectricityAmount { get; set; }
    public decimal? WaterAmount { get; set; }
    public decimal? SewerageAmount { get; set; }
    public decimal? RefuseAmount { get; set; }
    public decimal? BasicElectricityAmount { get; set; }
    public decimal? BasicWaterAmount { get; set; }
    public decimal? BasicSewerageAmount { get; set; }
    public decimal? PropertyRatesResidentialAmount { get; set; }
    public decimal? PropertyRatesRebate1Amount { get; set; }
    public decimal? PropertyRatesRebate2Amount { get; set; }
    public decimal? PropertyRatesResidentialRebateAmount { get; set; }
    public decimal? LevyAmount { get; set; }
    public decimal? CsosAmount { get; set; }
    public decimal? HoaAmount { get; set; }
    public decimal? LevySecurityAmount { get; set; }
    public decimal? CommunalElectricityAmount { get; set; }
    public decimal? CommunalWaterAmount { get; set; }
    public decimal? ElectricityDemandChargeAmount { get; set; }
    public decimal? ElectricitySurchargeAmount { get; set; }
    public decimal? ElectricityBasicChargeAmount { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool ConfirmUnusualAmounts { get; set; }
}

public class SaveServicesResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int AddedCount { get; set; }
}

public class PaymentPdfParseResultVm
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public List<PaymentCandidateVm> Payments { get; set; } = [];
    public List<RenterPaymentMatchVm> RenterMatches { get; set; } = [];
    public string RawTextPreview { get; set; } = string.Empty;
}

public class PaymentCandidateVm
{
    public DateTime PaidOn { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class SavePaymentsRequestVm
{
    public int PropertyId { get; set; }
    public List<PaymentCandidateVm> Payments { get; set; } = [];
    public List<RenterPaymentMatchVm> RenterMatches { get; set; } = [];
    public string Notes { get; set; } = string.Empty;
}

public class SavePaymentsResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int AddedCount { get; set; }
    public int SkippedDuplicates { get; set; }
    public List<PaymentCandidateVm> SavedPayments { get; set; } = [];
    public List<RenterPaymentMatchVm> RenterMatches { get; set; } = [];
}

public class LatePaymentChargeDataModel
{
    public int LeaseId { get; set; }
    public int TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string TenantEmail { get; set; } = string.Empty;
    public DateTime PaidOn { get; set; }
    public decimal PaymentAmount { get; set; }
    public decimal BalanceBeforePayment { get; set; }
    public decimal BalanceAfterPayment { get; set; }
    public int DaysLate { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LetterAmount { get; set; }
    public decimal CurrentBalance { get; set; }
    public string InterestDescription { get; set; } = string.Empty;
}

public class RenterPaymentMatchVm
{
    public int PropertyId { get; set; }
    public string PropertyName { get; set; } = string.Empty;
    public int LeaseId { get; set; }
    public int TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string PaymentReference { get; set; } = string.Empty;
    public decimal? ExpectedAmount { get; set; }
    public decimal PaidTotal { get; set; }
    public bool HasPayment { get; set; }
    public bool IsShortPaid { get; set; }
    public string Warning { get; set; } = string.Empty;
    public List<PaymentCandidateVm> Payments { get; set; } = [];
}


public class SaveRentRequestVm
{
    public int PropertyId { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public decimal Amount { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public class SaveRentResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}


public class UpdateStatementEntryRequestVm
{
    public int PropertyId { get; set; }
    public long StatementEntryId { get; set; }
    public DateTime EntryDate { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class UpdateStatementEntryResultVm
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}
