using RLRentalApp.Web.Services;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;

namespace RLRentalApp.Web.Controllers;

public sealed class StatementsController(StatementManager manager, IStatementPdfService pdf) : Controller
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

}
