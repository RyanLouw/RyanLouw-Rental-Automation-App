using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Models.Requests;
using Xunit;

namespace RLRentalApp.Tests;
public sealed class LedgerEditorManagerTests
{
    private readonly TestStore _store = new();
    private readonly AuditActorDto _actor = new("demo", "Demo User");

    [Fact]
    public async Task PositivePaymentIsNormalisedToCredit_AndServiceIsCharge()
    {
        var manager = new LedgerEditorManager(_store, TimeProvider.System);
        var result = await manager.SaveAsync(new(1, "Test capture", [
            new(LedgerChangeAction.Add, null, 0, new(2027,1,5), "Payment", "Payment received", 2000m, "REF"),
            new(LedgerChangeAction.Add, null, 0, new(2027,1,27), "Service", "Water", 350m, null)
        ]), _actor, default);
        Assert.True(result.Success);
        Assert.Equal(-2000m, _store.Saved!.Changes[0].Amount);
        Assert.Equal(350m, _store.Saved.Changes[1].Amount);
        Assert.Equal("REF", _store.Saved.Changes[0].Reference);
    }

    [Fact]
    public async Task ReasonAndAtMostTwoDecimalPlacesAreRequired()
    {
        var manager = new LedgerEditorManager(_store, TimeProvider.System);
        var changes = new[] { new LedgerChangeRequest(LedgerChangeAction.Add, null, 0, new(2027,1,5), "Payment", "Payment received", 1.001m, null) };
        Assert.False((await manager.SaveAsync(new(1,"",changes),_actor,default)).Success);
        Assert.False((await manager.SaveAsync(new(1,"Reason",changes),_actor,default)).Success);
        Assert.Null(_store.Saved);
    }

    [Fact]
    public async Task DuplicateIdsInBatchAreRejected()
    {
        var manager = new LedgerEditorManager(_store, TimeProvider.System);
        var item = new LedgerChangeRequest(LedgerChangeAction.Delete, 1, 0, default, null, null, 0, null);
        Assert.False((await manager.SaveAsync(new(1,"Test",[item,item]),_actor,default)).Success);
        Assert.Null(_store.Saved);
    }

    private sealed class TestStore : ILedgerEditorDataAccess
    {
        public LedgerEditBatchDto? Saved { get; private set; }
        public Task<IReadOnlyList<LedgerAuditDto>> GetHistoryAsync(int leaseId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<LedgerAuditDto>>([]);
        public Task<LedgerSaveResultDto> SaveAsync(LedgerEditBatchDto batch, CancellationToken ct)
        {
            Saved = batch;
            return Task.FromResult(new LedgerSaveResultDto(true,"Saved"));
        }
    }
}
