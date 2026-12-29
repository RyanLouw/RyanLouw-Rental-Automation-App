using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using static RLRentalApp.Core.Services.RentalAdminValidation;
namespace RLRentalApp.Core.Managers;
public sealed class TaxManager(ITaxDataAccess data,IPropertyAdminDataAccess properties,TimeProvider clock,ISupplierTemplateDataAccess templates)
{
    public async Task<TaxPageVm> GetAsync(int? propertyId,DateOnly from,DateOnly to,CancellationToken ct)
    {
        var all=await properties.GetAsync(ct);
        var property=all.FirstOrDefault(p=>p.Id==propertyId)??all.FirstOrDefault();
        if(property is null) return new(all,null,from,to,null);
        var report=new TaxReportDto(property.Id,property.Name,from,to,await data.GetAsync(property.Id,from,to.AddMonths(1),ct));
        return new(all,report,from,to,property.Id,(await templates.ListAsync(property.Id,ct)).Where(t=>t.Active).ToList());
    }
    public Task<ImportSaveResultDto> AddAsync(TaxCaptureRequest request,AuditActorDto actor,CancellationToken ct)
    {
        request.Description=Clean(request.Description)??"";
        if(request.PropertyId<=0||!DateValid(request.Date)||!MoneyValid(request.Amount)||request.Amount==0||
            request.Description.Length is <1 or >300||request.EntryType is not ("Income" or "Expense")||!ReasonValid(request.Reason))
            return Task.FromResult(new ImportSaveResultDto(false,"Enter a valid date, description, amount, type and reason."));
        return data.AddAsync(request,Context(clock,actor,request.Reason),ct);
    }
}
