using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Models.ViewModels;

public sealed record RentHistoryVm(MonthlyPropertyChecklistDto Property,DateOnly ProcessingMonth,int? ReturnLeaseId);
