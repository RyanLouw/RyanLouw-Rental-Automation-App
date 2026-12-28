using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Managers;

namespace RLRentalApp.Web.Controllers;

public sealed class StatementsController(StatementManager manager, IStatementPdfService pdf) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int leaseId, string? month, bool includeNextRent = true, CancellationToken ct = default)
    {
        if (!TryMonth(month, out var period)) return BadRequest("Select a valid month (YYYY-MM).");
        var vm = await manager.GetAsync(leaseId, period, includeNextRent, ct);
        return vm is null ? NotFound() : View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Download(int leaseId, string? month, bool includeNextRent = true, CancellationToken ct = default)
    {
        if (!TryMonth(month, out var period)) return BadRequest("Select a valid month (YYYY-MM).");
        var vm = await manager.GetAsync(leaseId, period, includeNextRent, ct);
        return vm is null ? NotFound() : File(pdf.Generate(vm.Statement), "application/pdf",
            $"Statement-{leaseId}-{vm.Statement.DueDate:yyyy-MM}-DRAFT.pdf");
    }

    private static bool TryMonth(string? text, out DateOnly month)
    {
        if (string.IsNullOrEmpty(text))
        {
            // South Africa uses UTC+2 year-round.
            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
            month = new DateOnly(today.Year, today.Month, 1);
            return true;
        }
        return DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month)
            && month.Year is >= 1900 and <= 9998;
    }
}
