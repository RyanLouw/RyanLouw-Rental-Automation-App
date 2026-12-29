using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.ViewModels;
using RLRentalApp.Web.Services;
namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class IntegrationsController(DocumentStorageManager manager,GoogleDriveClient drive,DriveAuthorizationService authorization) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)=>View(new StoragePageVm(drive.Configured,await manager.StatusAsync(ct),await manager.ListAsync(ct)));

    [HttpPost]
    public IActionResult Connect(string? rootName)
    {
        var name=rootName?.Trim();
        if(!drive.Configured||string.IsNullOrWhiteSpace(name)||name.Length>100)
        {TempData["Error"]="Configure Google OAuth and enter a folder name of 1–100 characters.";return RedirectToAction(nameof(Index));}
        return Redirect(authorization.Begin(HttpContext,Actor.Id,name));
    }

    [HttpGet]
    public async Task<IActionResult> GoogleCallback(string? state,string? code,string? error,CancellationToken ct)
    {
        var challenge=authorization.Consume(HttpContext,Actor.Id,state);
        if(challenge is null||string.IsNullOrWhiteSpace(code)||error is not null)
            TempData["Error"]="Google authorization was cancelled or expired. Start again.";
        else
        {
            try{Flash(await manager.ConnectAsync(await drive.ConnectAsync(code,challenge.Verifier,challenge.RootName,ct),Actor,ct));}
            catch(Exception) when(!ct.IsCancellationRequested){TempData["Error"]="Could not connect Google Drive. Check OAuth settings, consent and permissions.";}
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Disconnect(CancellationToken ct)
    {Flash(await manager.DisconnectAsync(Actor,ct));return RedirectToAction(nameof(Index));}

    [HttpPost]
    public async Task<IActionResult> Queue(long id,CancellationToken ct)
    {
        if(!drive.Configured)TempData["Error"]="External uploads are disabled.";
        else Flash(await manager.QueueAsync(id,Actor,ct));
        return RedirectToAction(nameof(Index));
    }
}
