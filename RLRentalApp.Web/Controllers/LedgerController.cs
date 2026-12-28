using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;

namespace RLRentalApp.Web.Controllers;

public sealed class LedgerController(LedgerManager manager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? leaseId, CancellationToken ct) =>
        View(await manager.GetAsync(leaseId, ct));
}
