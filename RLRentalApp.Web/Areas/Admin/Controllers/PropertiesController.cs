using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class PropertiesController(PropertyManager manager) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(int? id,CancellationToken ct) => View(await manager.GetAsync(id,ct));
    [HttpPost]
    public async Task<IActionResult> Save(PropertyRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("Index",await manager.GetAsync(request.Id,ct,request));
        var result=await manager.SaveAsync(request,Actor,ct);
        if (!result.Success)
        {
            ModelState.AddModelError("",result.Message);
            return View("Index",await manager.GetAsync(request.Id,ct,request));
        }
        Flash(result); return RedirectToAction(nameof(Index),new {id=result.Id});
    }
    [HttpPost]
    public async Task<IActionResult> Archive(ArchiveRequest request,CancellationToken ct)
    {
        if (!ModelState.IsValid) { TempData["Error"]="Invalid archive request."; return RedirectToAction(nameof(Index)); }
        Flash(await manager.SetArchivedAsync(request,Actor,ct));
        return RedirectToAction(nameof(Index),new {id=request.Id});
    }
}
