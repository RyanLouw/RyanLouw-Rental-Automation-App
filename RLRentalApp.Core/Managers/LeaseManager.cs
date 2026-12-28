using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using static RLRentalApp.Core.Services.RentalAdminValidation;

namespace RLRentalApp.Core.Managers;

public sealed class LeaseManager(ILeaseAdminDataAccess data, IPropertyAdminDataAccess properties,
    ITenantAdminDataAccess tenants, TimeProvider clock)
{
    public async Task<LeaseAdminVm> GetAsync(int? selected, CancellationToken ct, StartLeaseRequest? form = null)
    {
        var leases = await data.GetAsync(Today(clock),ct);
        var item = leases.FirstOrDefault(x=>x.Id==selected);
        return new(leases, await properties.GetAsync(ct), await tenants.GetAsync(ct),
            form ?? new() { StartDate=Today(clock) }, item, item is null ? [] : await data.GetRatesAsync(item.Id,ct));
    }

    public Task<AdminResultDto> StartAsync(StartLeaseRequest request, AuditActorDto actor, CancellationToken ct)
    {
        request.Notes = Clean(request.Notes);
        if (request.PropertyId <= 0 || request.TenantId <= 0 || !DateValid(request.StartDate) ||
            (request.EndDate is { } end && (!DateValid(end) || end < request.StartDate)) ||
            !MoneyValid(request.MonthlyRent) || !Fits(request.Notes,4000) || !ReasonValid(request.Reason))
            return Task.FromResult(new AdminResultDto(false,"Enter a property, tenant, valid lease dates, rent and reason."));
        return data.StartAsync(request, Context(clock,actor,request.Reason),ct);
    }

    public Task<AdminResultDto> EndAsync(LeaseDateRequest request, AuditActorDto actor, CancellationToken ct) =>
        ChangeEndAsync(request,false,actor,ct);
    public Task<AdminResultDto> RenewAsync(LeaseDateRequest request, AuditActorDto actor, CancellationToken ct) =>
        ChangeEndAsync(request,true,actor,ct);
    private Task<AdminResultDto> ChangeEndAsync(LeaseDateRequest request, bool renewal, AuditActorDto actor, CancellationToken ct) =>
        request.Id <= 0 || request.Version < 0 || !DateValid(request.EndDate) || !ReasonValid(request.Reason)
            ? Task.FromResult(new AdminResultDto(false,"Enter a lease, valid end date and reason."))
            : data.ChangeEndAsync(request,renewal,Context(clock,actor,request.Reason),ct);

    public Task<AdminResultDto> AddRateAsync(RentRateRequest request, AuditActorDto actor, CancellationToken ct) =>
        request.LeaseId <= 0 || !DateValid(request.EffectiveFrom) || !MoneyValid(request.MonthlyRent) || !ReasonValid(request.Reason)
            ? Task.FromResult(new AdminResultDto(false,"Enter an effective date, valid rent amount and reason."))
            : data.AddRateAsync(request,Context(clock,actor,request.Reason),ct);
}
