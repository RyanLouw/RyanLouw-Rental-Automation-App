using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Core.Interfaces;

public interface IBillingSettingsDataAccess
{
    Task<BillingSettingsDto> GetAsync(CancellationToken ct);
}
