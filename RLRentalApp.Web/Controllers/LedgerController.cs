using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;

namespace RLRentalApp.Web.Controllers;

public sealed class LedgerController(LedgerManager manager, LedgerEditorManager editor) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? leaseId, CancellationToken ct) =>
        View(await manager.GetAsync(leaseId, ct));

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] LedgerEditRequest? request, CancellationToken ct)
    {
        if (request is null || !ModelState.IsValid) return BadRequest(new { message = "Invalid batch." });
        var actor = new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", User.Identity?.Name ?? "");
        var result = await editor.SaveAsync(request, actor, ct);
        if (result.Success) return Ok(result);
        return result.Conflict ? Conflict(result) : BadRequest(result);
    }
}
