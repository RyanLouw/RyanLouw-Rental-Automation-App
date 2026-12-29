using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Models.ViewModels;

public sealed record MonthlyChecklistStepVm(int PropertyId,int LeaseScopeId,int? ReturnLeaseId,DateOnly Month,
    MonthlyChecklistStepDto Step,bool ExcludeProjectedRent=false);
