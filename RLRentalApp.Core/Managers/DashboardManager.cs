using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Core.Services;

namespace RLRentalApp.Core.Managers;

public sealed class DashboardManager(ILedgerDataAccess ledger, IPropertyAdminDataAccess properties,
    StatementManager statements, LedgerEditorManager editor,ISupplierTemplateDataAccess templates,MonthlyChecklistManager checklist)
{
    public async Task<DashboardVm> GetAsync(int? leaseId, DateOnly month, CancellationToken ct,int? propertyId=null,bool showChecklist=true)
    {
        var start = new DateOnly(month.Year,month.Month,1);
        var next = start.AddMonths(1);
        var leases = await ledger.GetLeasesAsync(ct);
        var active = leases.Where(l=>l.StartDate < next && (l.EndDate is null || l.EndDate >= start)).ToList();
        var allProperties=await properties.GetAsync(ct);
        var selected = leaseId.HasValue ? leases.FirstOrDefault(l=>l.Id==leaseId) :
            propertyId.HasValue?leases.Where(l=>l.PropertyId==propertyId&&MonthlyChecklistService.Relevant(l,start)).OrderByDescending(l=>RentHistoryService.Active(l,start)).ThenByDescending(l=>l.StartDate).FirstOrDefault():
            active.FirstOrDefault()??leases.FirstOrDefault(l=>MonthlyChecklistService.Relevant(l,start));
        var selectedProperty=selected?.PropertyId??allProperties.FirstOrDefault(p=>p.Id==propertyId)?.Id??allProperties.FirstOrDefault(p=>p.IsActive)?.Id;
        var propertyCount = allProperties.Count(p=>p.IsActive);
        var workflow=showChecklist?await checklist.GetAsync(start,selectedProperty,selected?.Id,ct,allProperties,leases):null;
        if (selected is null) return new(start,leases,null,propertyCount,active.Count,0,0,null,[],Checklist:workflow);
        var data = await ledger.GetLeaseLedgerAsync(selected.Id,ct);
        var entries = data?.Entries.Where(e=>e.Date>=start && e.Date<next).ToList() ?? [];
        var payments = -entries.Where(e=>e.EntryType.Equals("Payment",StringComparison.OrdinalIgnoreCase)).Sum(e=>e.Amount);
        var services = entries.Where(e=>e.EntryType.Equals("Service",StringComparison.OrdinalIgnoreCase)).Sum(e=>e.Amount);
        return new(start,leases,selected,propertyCount,active.Count,payments,services,
            await statements.GetAsync(selected.Id,start,workflow?.SelectedContract?.ExcludeProjectedRent!=true,ct),entries,(await templates.ListAsync(selected.PropertyId,ct)).Where(t=>t.Active).ToList(),workflow);
    }

    public async Task<CaptureVm?> GetCaptureAsync(CaptureTransactionRequest form, CancellationToken ct)
    {
        var lease = (await ledger.GetLeasesAsync(ct)).FirstOrDefault(l => l.Id == form.LeaseId);
        return lease is null ? null : new(form,lease);
    }

    public async Task<LedgerSaveResultDto> CaptureAsync(CaptureTransactionRequest request, AuditActorDto actor, CancellationToken ct)
    {
        if (!new[] {"Payment","Service","Rent","Adjustment","Credit","Other"}.Contains(request.EntryType,StringComparer.OrdinalIgnoreCase))
            return new(false,"Select a valid transaction type.");
        if(request.EntryType.Equals("Rent",StringComparison.OrdinalIgnoreCase))
        {
            var data=await ledger.GetLeaseLedgerAsync(request.LeaseId,ct);
            if(data is null||request.Date<data.Lease.StartDate||(data.Lease.EndDate is { } end && request.Date>end)) return new(false,"The rent date is outside this contract. No rent was posted.");
            if(data.Entries.Any(e=>e.EntryType.Equals("Rent",StringComparison.OrdinalIgnoreCase)&&e.Date.Year==request.Date.Year&&e.Date.Month==request.Date.Month)) return new(false,"Rent is already posted for this month. Correct the existing transaction in the admin ledger.");
        }
        return await editor.SaveAsync(new(request.LeaseId,request.Reason,[
            new(LedgerChangeAction.Add,null,0,request.Date,request.EntryType,request.Description,request.Amount,request.Reference)
        ]),actor,ct,request.EntryType.Equals("Rent",StringComparison.OrdinalIgnoreCase));
    }
}
