using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.DataAccess.Contexts;
using RLRentalApp.DataAccess.Entities;

namespace RLRentalApp.DataAccess.Repositories;

/// <summary>Shared atomic admin mutation and append-only audit persistence.</summary>
public sealed class AdminWriteService(RentalDbContext db)
{
    public async Task<AdminResultDto> RunAsync(Func<Task<AdminResultDto>> operation, CancellationToken ct)
    {
        // Serializable isolation protects lease-overlap / archive predicates as well as individual rows.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        try
        {
            var result = await operation();
            if (!result.Success) return result;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(false,"This record changed during editing. Reload and retry.");
        }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "23505" or "40P01")
        {
            return new(false,"Another change conflicts with this operation. Reload and retry.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && (pg.SqlState is "40001" or "23505" or "40P01"))
        {
            return new(false,"Another change conflicts with this operation. Reload and retry.");
        }
    }

    public void Audit(string type, int id, string action, AdminChangeContextDto context, string? before, object after) =>
        db.AdminAuditEntries.Add(new AdminAuditEntity
        {
            EntityType=type, EntityId=id, Action=action, ActorId=context.Actor.Id, ActorName=context.Actor.Name,
            Reason=context.Reason, ChangedAt=context.Timestamp, BeforeJson=before, AfterJson=Snapshot(after)
        });

    public static string Snapshot(object value) => JsonSerializer.Serialize(value);
}
