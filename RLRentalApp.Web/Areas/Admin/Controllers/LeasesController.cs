using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class LeasesController(LeaseManager manager) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(int? id,CancellationToken ct) => View(await manager.GetAsync(id,ct));
    [HttpPost]
    public async Task<IActionResult> Start(StartLeaseRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("Index",await manager.GetAsync(null,ct,request));
        var result=await manager.StartAsync(request,Actor,ct);
        if (!result.Success)
        {
            ModelState.AddModelError("",result.Message);
            return View("Index",await manager.GetAsync(null,ct,request));
        }
        Flash(result); return RedirectToAction(nameof(Index),new {id=result.Id});
    }
    [HttpPost]
    public async Task<IActionResult> End(LeaseDateRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) { TempData["Error"]="Invalid end date."; return RedirectToAction(nameof(Index),new {id=request.Id}); }
        Flash(await manager.EndAsync(request,Actor,ct));
        return RedirectToAction(nameof(Index),new {id=request.Id});
    }
    [HttpPost]
    public async Task<IActionResult> Renew(LeaseDateRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) { TempData["Error"]="Invalid renewal."; return RedirectToAction(nameof(Index),new {id=request.Id}); }
        Flash(await manager.RenewAsync(request,Actor,ct));
        return RedirectToAction(nameof(Index),new {id=request.Id});
    }
    [HttpPost]
    public async Task<IActionResult> AddRate(RentRateRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) { TempData["Error"]="Invalid rent rate."; return RedirectToAction(nameof(Index),new {id=request.LeaseId}); }
        Flash(await manager.AddRateAsync(request,Actor,ct));
        return RedirectToAction(nameof(Index),new {id=request.LeaseId});
    }
}
