using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using static RLRentalApp.Core.Services.RentalAdminValidation;

namespace RLRentalApp.Core.Managers;

public sealed class TenantManager(ITenantAdminDataAccess data, TimeProvider clock)
{
    public async Task<TenantAdminVm> GetAsync(int? selected, CancellationToken ct, TenantRequest? form = null)
    {
        var tenants = await data.GetAsync(ct);
        var item = tenants.FirstOrDefault(x => x.Id == selected);
        return new(tenants, form ?? (item is null ? new() : new()
        {
            Id = item.Id, Version = item.Version, FullName = item.FullName, Email = item.Email, Phone = item.Phone,
            PaymentReference = item.PaymentReference, DepositHeld = item.DepositHeld, Notes = item.Notes
        }));
    }

    public Task<AdminResultDto> SaveAsync(TenantRequest request, AuditActorDto actor, CancellationToken ct)
    {
        request.FullName = Clean(request.FullName) ?? "";
        request.Email = Clean(request.Email);
        request.Phone = Clean(request.Phone);
        request.PaymentReference = Clean(request.PaymentReference);
        request.Notes = Clean(request.Notes);
        if (request.Id < 0 || request.Version < 0 || request.FullName.Length is < 1 or > 200 ||
            !Fits(request.Email,200) || !EmailValid(request.Email) || !Fits(request.Phone,50) ||
            !Fits(request.PaymentReference,200) || !Fits(request.Notes,4000) || !MoneyValid(request.DepositHeld) || !ReasonValid(request.Reason))
            return Task.FromResult(new AdminResultDto(false,"Enter a tenant name, valid contact and deposit details, and a reason."));
        return data.SaveAsync(request, Context(clock, actor, request.Reason), ct);
    }

    public Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, AuditActorDto actor, CancellationToken ct) =>
        request.Id <= 0 || request.Version < 0 || !ReasonValid(request.Reason)
            ? Task.FromResult(new AdminResultDto(false,"Select a tenant and enter a reason."))
            : data.SetArchivedAsync(request, Today(clock), Context(clock, actor, request.Reason), ct);
}
