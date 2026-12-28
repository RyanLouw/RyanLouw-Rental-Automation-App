using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Services;

namespace RLRentalApp.Core.Managers;

public sealed class LedgerManager(ILedgerDataAccess dataAccess, LedgerCalculationService calculator, ILedgerEditorDataAccess editor)
{
    public async Task<LedgerVm> GetAsync(int? leaseId, CancellationToken ct)
    {
        var leases = await dataAccess.GetLeasesAsync(ct);
        var selectedId = leaseId ?? leases.FirstOrDefault()?.Id;
        if (selectedId is null) return new(leases, null, 0, [], 0, [], []);
        var data = await dataAccess.GetLeaseLedgerAsync(selectedId.Value, ct);
        if (data is null) return new(leases, null, 0, [], 0, [], []);
        var rows = calculator.BuildRows(data.Lease.OpeningOutstanding, data.Entries);
        return new(leases, data.Lease, data.Lease.OpeningOutstanding, rows,
            rows.LastOrDefault()?.Balance ?? data.Lease.OpeningOutstanding, data.Entries,
            await editor.GetHistoryAsync(data.Lease.Id, ct));
    }
}
