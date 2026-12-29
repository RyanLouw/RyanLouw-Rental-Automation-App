using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Enums;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class MonthlyChecklistDataAccess(RentalDbContext db,AdminWriteService writer) : IMonthlyChecklistDataAccess
{
    private static MonthlyChecklistDecisionDto Map(MonthlyChecklistEntity e)=>
        new(e.PropertyId,e.LeaseScopeId,e.Month,e.Step,e.Decision,e.Fingerprint,e.Version,e.Reason,e.ActorName,e.ChangedAt);

    public async Task<MonthlyChecklistEvidenceDto> GetAsync(DateOnly month,int[] propertyIds,int[] leaseIds,CancellationToken ct)
    {
        var next=month.AddMonths(1);var following=month.AddMonths(2);
        // Read in bulk for the monthly property overview; include history needed for statement balances.
        var ledger=await db.LedgerEntries.AsNoTracking()
            .Where(e=>leaseIds.Contains(e.LeaseId)&&e.DeletedAt==null&&e.EntryDate<following)
            .Select(e=>new MonthlyLedgerEvidenceDto(e.LeaseId,new LedgerEntryDto(e.Id,e.EntryDate,e.EntryType,e.Description,e.Amount,e.SourceTable,e.Reference,e.Version,e.SourceFileId))).ToListAsync(ct);
        var rates=await db.RentRates.AsNoTracking().Where(r=>leaseIds.Contains(r.LeaseId)&&r.EffectiveFrom<following)
            .Select(r=>new MonthlyRateEvidenceDto(r.LeaseId,new RentRateDto(r.EffectiveFrom,r.Amount))).ToListAsync(ct);
        var owner=await db.TaxEntries.AsNoTracking().Where(t=>propertyIds.Contains(t.PropertyId)&&t.Date>=month&&t.Date<next)
            .Select(t=>new TaxEntryDto(t.Id,t.PropertyId,t.Date,t.Description,t.EntryType,t.Amount,t.SourceFileId)).ToListAsync(ct);
        var suppliers=await db.Set<SupplierTemplateEntity>().AsNoTracking().Where(t=>propertyIds.Contains(t.PropertyId))
            .Select(t=>new MonthlySupplierRevisionDto(t.PropertyId,t.Id,t.Version,t.Active)).ToListAsync(ct);
        var decisions=await db.Set<MonthlyChecklistEntity>().AsNoTracking().Where(r=>r.Month<=month&&propertyIds.Contains(r.PropertyId)).ToListAsync(ct);
        var reviews=await db.Set<RentHistoryReviewEntity>().AsNoTracking().Where(r=>r.Month<=month&&propertyIds.Contains(r.PropertyId)).ToListAsync(ct);
        return new(ledger,rates,owner,suppliers,decisions.Select(Map).ToList(),reviews.Select(MapHistory).ToList());
    }

    private static RentHistoryReviewDto MapHistory(RentHistoryReviewEntity e)=>
        new(e.PropertyId,e.LeaseScopeId,e.Month,e.Approved,e.Fingerprint,e.Version,e.Reason,e.ActorName,e.ChangedAt);

    public Task<AdminResultDto> SaveRentHistoryAsync(RentHistoryReviewDto decision,int expectedVersion,AdminChangeContextDto context,CancellationToken ct)=>
        writer.RunAsync(async()=>{
            if(!await db.Properties.AnyAsync(p=>p.Id==decision.PropertyId,ct))
                return new(false,"Property not found.");
            if(decision.LeaseScopeId>0&&!await db.Leases.AnyAsync(l=>l.Id==decision.LeaseScopeId&&l.PropertyId==decision.PropertyId,ct))
                return new(false,"Contract does not belong to this property.");
            var item=await db.Set<RentHistoryReviewEntity>().SingleOrDefaultAsync(r=>r.PropertyId==decision.PropertyId&&
                r.LeaseScopeId==decision.LeaseScopeId&&r.Month==decision.Month,ct);
            if((item?.Version??0)!=expectedVersion)return new(false,"Rent history changed. Reload and try again.");
            var before=item is null?null:AdminWriteService.Snapshot(MapHistory(item));
            if(item is null)
            {
                item=new(){PropertyId=decision.PropertyId,LeaseScopeId=decision.LeaseScopeId,Month=decision.Month};
                db.Add(item);
            }
            item.Approved=decision.Approved;item.Fingerprint=decision.Fingerprint;item.Version++;
            item.Reason=decision.Reason;item.ActorName=decision.ActorName;item.ChangedAt=decision.ChangedAt;
            writer.Audit("RentHistory",decision.PropertyId,decision.Approved?"Approve exception":"Reopen",context,before,MapHistory(item));
            return new(true,"Rent history review updated.");
        },ct);

    public Task<AdminResultDto> SaveAsync(MonthlyChecklistDecisionDto decision,int expectedVersion,AdminChangeContextDto context,CancellationToken ct)=>
        writer.RunAsync(async()=>{
            if(!await db.Properties.AnyAsync(p=>p.Id==decision.PropertyId,ct))return new(false,"Property not found.");
            if(decision.Step==MonthlyStep.OwnerExpenses?decision.LeaseScopeId!=0:
                decision.LeaseScopeId<=0||!await db.Leases.AnyAsync(l=>l.Id==decision.LeaseScopeId&&l.PropertyId==decision.PropertyId,ct))
                return new(false,"The checklist scope does not match this property and contract.");
            var entity=await db.Set<MonthlyChecklistEntity>().SingleOrDefaultAsync(r=>r.PropertyId==decision.PropertyId&&
                r.LeaseScopeId==decision.LeaseScopeId&&r.Month==decision.Month&&r.Step==decision.Step,ct);
            if((entity?.Version??0)!=expectedVersion)return new(false,"The checklist changed. Reload the month and try again.");
            var before=entity is null?null:AdminWriteService.Snapshot(Map(entity));
            if(entity is null)
            {
                entity=new(){PropertyId=decision.PropertyId,LeaseScopeId=decision.LeaseScopeId,Month=decision.Month,Step=decision.Step};
                db.Add(entity);
            }
            entity.Decision=decision.Decision;entity.Fingerprint=decision.Fingerprint;entity.Version++;
            entity.Reason=context.Reason;entity.ActorName=context.Actor.Name;entity.ChangedAt=context.Timestamp;
            writer.Audit("MonthlyChecklist",decision.PropertyId,decision.Decision.ToString(),context,before,Map(entity));
            return new(true,"Monthly checklist updated.");
        },ct);
}
