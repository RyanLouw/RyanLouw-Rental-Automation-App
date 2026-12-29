using RLRentalApp.Web.Services;
using RLRentalApp.Core.Models.DTOs;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;

namespace RLRentalApp.Web.Controllers;

public sealed class StatementsController(StatementManager manager, IStatementPdfService pdf, DocumentStorageManager storage) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int leaseId, string? month, bool includeNextRent = true, CancellationToken ct = default)
    {
        if (!ProcessingMonth.TryParse(month, out var period)) return BadRequest("Select a valid month (YYYY-MM).");
        var vm = await manager.GetAsync(leaseId, period, includeNextRent, ct);
        return vm is null ? NotFound() : View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Download(int leaseId, string? month, bool includeNextRent = true, CancellationToken ct = default)
    {
        if (!ProcessingMonth.TryParse(month, out var period)) return BadRequest("Select a valid month (YYYY-MM).");
        var vm = await manager.GetAsync(leaseId, period, includeNextRent, ct);
        return vm is null ? NotFound() : File(pdf.Generate(vm.Statement), "application/pdf",
            $"Statement-{leaseId}-{vm.Statement.DueDate:yyyy-MM}-DRAFT.pdf");
    }

    [HttpPost,Authorize(Roles="Admin")]
    public async Task<IActionResult> Archive(int leaseId,string? month,bool includeNextRent=true,CancellationToken ct=default)
    {
        if(!ProcessingMonth.TryParse(month,out var period))return BadRequest("Select a valid month.");
        var vm=await manager.GetAsync(leaseId,period,includeNextRent,ct);
        if(vm is null)return NotFound();
        var result=await storage.ArchiveAsync(new ArchiveDocumentDto(vm.Statement.Lease.PropertyId,leaseId,period,"Statements",
            $"Statement-{leaseId}-{vm.Statement.DueDate:yyyy-MM}-DRAFT.pdf",pdf.Generate(vm.Statement),
            new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"")),ct);
        TempData[result.Success?"Success":"Error"]=result.Message;
        return RedirectToAction(nameof(Index),new {leaseId,month,includeNextRent});
    }
}
