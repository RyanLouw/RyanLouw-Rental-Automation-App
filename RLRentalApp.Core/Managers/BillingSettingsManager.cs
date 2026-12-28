using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Core.Managers;
public sealed class BillingSettingsManager(IBillingSettingsDataAccess data)
{
    public Task<BillingSettingsDto> GetAsync(CancellationToken ct)=>data.GetAsync(ct);
}
