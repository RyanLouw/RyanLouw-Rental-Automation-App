using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class SettingsController(BillingSettingsManager manager):Controller
{
    [HttpGet] public async Task<IActionResult> Index(CancellationToken ct)=>View(await manager.GetAsync(ct));
}
