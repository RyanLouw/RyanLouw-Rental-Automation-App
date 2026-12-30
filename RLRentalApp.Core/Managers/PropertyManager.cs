using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using static RLRentalApp.Core.Services.RentalAdminValidation;

namespace RLRentalApp.Core.Managers;

public sealed class PropertyManager(IPropertyAdminDataAccess data, TimeProvider clock)
{
    public async Task<PropertyAdminVm> GetAsync(int? selected, CancellationToken ct, PropertyRequest? form = null)
    {
        var properties = await data.GetAsync(ct);
        var item = properties.FirstOrDefault(x => x.Id == selected);
        return new(properties, form ?? (item is null ? new() : new()
        {
            Id = item.Id, Version = item.Version, Name = item.Name, AddressLine1 = item.AddressLine1,
            AddressLine2 = item.AddressLine2, Notes = item.Notes, RentTrackingStart = item.RentTrackingStart
        }));
    }

    public Task<AdminResultDto> SaveAsync(PropertyRequest request, AuditActorDto actor, CancellationToken ct)
    {
        request.Name = Clean(request.Name) ?? "";
        request.AddressLine1 = Clean(request.AddressLine1);
        request.AddressLine2 = Clean(request.AddressLine2);
        request.Notes = Clean(request.Notes);
        if (request.Id < 0 || request.Version < 0 || request.Name.Length is < 1 or > 200 ||
            (request.RentTrackingStart is { } start && (!DateValid(start) || start>Today(clock))) ||
            !Fits(request.AddressLine1,300) || !Fits(request.AddressLine2,300) || !Fits(request.Notes,4000) || !ReasonValid(request.Reason))
            return Task.FromResult(new AdminResultDto(false,"Enter a property name, valid details and a reason (up to 500 characters)."));
        return data.SaveAsync(request, Context(clock, actor, request.Reason), ct);
    }

    public Task<AdminResultDto> SetArchivedAsync(ArchiveRequest request, AuditActorDto actor, CancellationToken ct) =>
        request.Id <= 0 || request.Version < 0 || !ReasonValid(request.Reason)
            ? Task.FromResult(new AdminResultDto(false,"Select a property and enter a reason."))
            : data.SetArchivedAsync(request, Today(clock), Context(clock, actor, request.Reason), ct);
}
