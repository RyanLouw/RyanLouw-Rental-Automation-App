using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

public sealed class DocumentStorageDataAccess(RentalDbContext db,AdminWriteService writer,TimeProvider clock) : IDocumentStorageDataAccess
{
    public Task<DriveConnectionDto?> ConnectionAsync(CancellationToken ct)=>db.Set<DriveConnectionEntity>().AsNoTracking()
        .Select(c=>new DriveConnectionDto(c.AccountSubject,c.Email,c.RootId,c.RootName,c.ProtectedToken)).SingleOrDefaultAsync(ct);

    public Task<AdminResultDto> SetConnectionAsync(DriveConnectionDto? connection,AuditActorDto actor,CancellationToken ct)=>writer.RunAsync(async()=>{
        var old=await db.Set<DriveConnectionEntity>().SingleOrDefaultAsync(ct);
        var before=old is null?null:AdminWriteService.Snapshot(new {old.Email,old.RootName});
        if(connection is null)
        {
            if(old is not null) db.Remove(old);
        }
        else
        {
            if(old is null){old=new(){Id=1};db.Add(old);}
            old.AccountSubject=connection.AccountSubject;old.Email=connection.Email;old.RootId=connection.RootId;
            old.RootName=connection.RootName;old.ProtectedToken=connection.ProtectedToken;
        }
        writer.Audit("DriveConnection",1,connection is null?"Disconnect":"Connect",
            new(actor,clock.GetUtcNow(),"Change central document storage"),before,new {Email=connection?.Email,Folder=connection?.RootName});
        return new(true,connection is null?"Disconnected. Local originals and Drive files remain untouched.":"Google Drive connected.");
    },ct);

    public async Task<IReadOnlyList<StorageJobDto>> ListAsync(CancellationToken ct)=>await db.Set<StorageJobEntity>().AsNoTracking()
        .OrderByDescending(j=>j.Id).Take(200)
        .Select(j=>new StorageJobDto(j.Id,j.SourceFileId,j.FileName,j.PropertyName,j.Month,j.Category,j.Status,j.Attempts,j.Error,j.Status=="Uploaded"?j.RemoteId:null)).ToListAsync(ct);

    internal async Task EnqueueAsync(SourceFileEntity source,string category,CancellationToken ct)
    {
        if(source.PropertyId is not int propertyId||source.Month is not DateOnly month||source.Content is null||source.Hash is null)
            throw new InvalidOperationException("Document has incomplete storage metadata.");
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{propertyId}|{month:yyyy-MM}|{category}|{source.Hash}")));
        if(await db.Set<StorageJobEntity>().AnyAsync(j=>j.Key==key,ct))return;
        var name=await db.Properties.Where(p=>p.Id==propertyId).Select(p=>p.Name).SingleAsync(ct);
        var connection=await ConnectionAsync(ct);
        db.Add(new StorageJobEntity{SourceFileId=source.Id,Key=key,PropertyId=propertyId,PropertyName=name,Month=month,Category=category,
            FileName=source.FileName,Status=connection is null?"LocalStored":"Pending",AccountSubject=connection?.AccountSubject,
            RootId=connection?.RootId,NextAttempt=clock.GetUtcNow()});
    }

    public Task<AdminResultDto> ArchiveAsync(ArchiveDocumentDto doc,CancellationToken ct)=>writer.RunAsync(async()=>{
        if(!await db.Properties.AnyAsync(p=>p.Id==doc.PropertyId,ct))return new(false,"Property not found.");
        var source=new SourceFileEntity{FileName=doc.FileName,ContentType="application/pdf",Content=doc.Content,
            Hash=Convert.ToHexString(SHA256.HashData(doc.Content)).ToLowerInvariant(),Kind=doc.Category=="Statements"?"Statement":"TaxReport",
            Status="Generated",PropertyId=doc.PropertyId,LeaseId=doc.LeaseId,Month=doc.Month,ActorId=doc.Actor.Id};
        db.Add(source);await db.SaveChangesAsync(ct);
        await EnqueueAsync(source,doc.Category,ct);
        writer.Audit("DocumentArchive",doc.PropertyId,"Archive",new(doc.Actor,clock.GetUtcNow(),"Archive generated PDF"),
            null,new {source.Id,source.FileName,doc.Month,doc.Category});
        return new(true,"PDF archived locally; Drive upload is queued if connected.");
    },ct);

    public Task<AdminResultDto> QueueAsync(long id,AuditActorDto actor,CancellationToken ct)=>writer.RunAsync(async()=>{
        var connection=await ConnectionAsync(ct);
        if(connection is null)return new(false,"Connect Google Drive first.");
        var j=await db.Set<StorageJobEntity>().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(j is null||j.Status is not ("LocalStored" or "Failed"))return new(false,"Only local or failed documents can be queued.");
        if(j.AccountSubject is not null&&(j.AccountSubject!=connection.AccountSubject||j.RootId!=connection.RootId))
            return new(false,"Reconnect the original Drive account and folder before retrying.");
        j.AccountSubject=connection.AccountSubject;j.RootId=connection.RootId;j.Status="Pending";j.Attempts=0;
        j.NextAttempt=clock.GetUtcNow();j.Error=null;
        writer.Audit("DocumentArchive",j.PropertyId,"Queue",new(actor,clock.GetUtcNow(),"Queue document for Drive"),
            null,new {j.Id,j.FileName,j.Status});
        return new(true,"Document queued for upload.");
    },ct);

    public async Task<StorageWorkDto?> ClaimAsync(CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var jobs=db.Set<StorageJobEntity>();
        await jobs.Where(j=>j.Status=="Uploading"&&j.LockedUntil<=now&&j.Attempts>=5)
            .ExecuteUpdateAsync(s=>s.SetProperty(j=>j.Status,"Failed").SetProperty(j=>j.Error,"Upload interrupted; retry manually."),ct);
        var candidates=jobs.Where(j=>(j.Status=="Pending"&&j.NextAttempt<=now||j.Status=="Uploading"&&j.LockedUntil<=now)&&j.Attempts<5);
        var id=await candidates.OrderBy(j=>j.Id).Select(j=>(long?)j.Id).FirstOrDefaultAsync(ct);
        if(id is null)return null;
        var claim=Guid.NewGuid().ToString("N");
        if(await candidates.Where(j=>j.Id==id).ExecuteUpdateAsync(s=>s.SetProperty(j=>j.Status,"Uploading")
            .SetProperty(j=>j.Claim,claim).SetProperty(j=>j.LockedUntil,now.AddMinutes(10)).SetProperty(j=>j.Attempts,j=>j.Attempts+1),ct)!=1)return null;
        return await (from j in jobs.AsNoTracking() join f in db.SourceFiles.AsNoTracking() on j.SourceFileId equals f.Id
            where j.Id==id && j.Claim==claim
            select new StorageWorkDto(j.Id,claim,j.Key,j.PropertyId,j.PropertyName,j.Month,j.Category,j.FileName,f.Content!,
                j.AccountSubject!,j.RootId!,j.Attempts,j.RemoteId)).SingleAsync(ct);
    }

    public async Task<bool> ReserveRemoteIdAsync(long id,string claim,string remoteId,CancellationToken ct)=>
        await db.Set<StorageJobEntity>().Where(j=>j.Id==id&&j.Claim==claim&&j.Status=="Uploading"&&j.RemoteId==null)
            .ExecuteUpdateAsync(s=>s.SetProperty(j=>j.RemoteId,remoteId),ct)==1;

    public Task CompleteAsync(StorageWorkDto work,string? remoteId,string? error,CancellationToken ct)
    {
        var status=error is null?"Uploaded":work.Attempts>=5?"Failed":"Pending";
        var next=clock.GetUtcNow().AddMinutes(Math.Pow(2,work.Attempts-1));
        return db.Set<StorageJobEntity>().Where(j=>j.Id==work.Id&&j.Claim==work.Claim&&j.Status=="Uploading")
            .ExecuteUpdateAsync(s=>s.SetProperty(j=>j.Status,status).SetProperty(j=>j.Error,error)
                .SetProperty(j=>j.RemoteId,j=>remoteId??j.RemoteId).SetProperty(j=>j.NextAttempt,next)
                .SetProperty(j=>j.Claim,(string?)null).SetProperty(j=>j.LockedUntil,(DateTimeOffset?)null),ct);
    }
}
