namespace RLRentalApp.Core.Models.DTOs;

public sealed record BillingSettingsDto(int DueDay, decimal AnnualInterestRate, decimal LatePaymentFee);
