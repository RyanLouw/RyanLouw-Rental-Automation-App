using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.ViewModels;

namespace RLRentalApp.Core.Managers;

public sealed class AdminAuditManager(IAdminAuditDataAccess data)
{
    public async Task<AdminAuditVm> GetAsync(CancellationToken ct) =>
        new(await data.GetAsync(ct), await data.GetLedgerAsync(ct));
}
