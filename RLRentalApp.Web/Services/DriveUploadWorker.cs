using RLRentalApp.Core.Interfaces;
namespace RLRentalApp.Web.Services;

/// <summary>Durable outbox. Network calls never run inside the ledger transaction.</summary>
public sealed class DriveUploadWorker(IServiceScopeFactory scopes,ILogger<DriveUploadWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while(!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var drive=scope.ServiceProvider.GetRequiredService<GoogleDriveClient>();
                if(drive.Configured)await ProcessAsync(scope.ServiceProvider,drive,ct);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){break;}
            catch(Exception){logger.LogWarning("Document storage worker could not process the queue. Will retry.");}
            await Task.Delay(TimeSpan.FromSeconds(3),ct);
        }
    }

    private static async Task ProcessAsync(IServiceProvider services,GoogleDriveClient drive,CancellationToken ct)
    {
        var data=services.GetRequiredService<IDocumentStorageDataAccess>();
        var work=await data.ClaimAsync(ct);
        if(work is null)return;
        string? remoteId=work.RemoteId;
        string? error=null;
        try
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(4));
            var token=deadline.Token;
            var connection=await data.ConnectionAsync(token);
            if(connection is null||connection.AccountSubject!=work.AccountSubject||connection.RootId!=work.RootId)
                throw new InvalidOperationException("Reconnect the original account and folder.");
            var access=await drive.RefreshAsync(connection,token);
            if(remoteId is null)
            {
                remoteId=await drive.GenerateIdAsync(access,token);
                if(!await data.ReserveRemoteIdAsync(work.Id,work.Claim,remoteId,token))return;
            }
            await drive.UploadAsync(work,remoteId,access,token);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception ex)
        {
            // Never persist provider responses, URLs, PDF contents or tokens.
            error=ex is HttpRequestException?"Google rejected the request or could not be reached.": 
                "Upload unavailable. Check the Drive connection and retry.";
        }
        await data.CompleteAsync(work,remoteId,error,ct);
    }
}
