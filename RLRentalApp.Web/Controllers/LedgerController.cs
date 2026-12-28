using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RLRentalApp.Web.Controllers;

// Preserve the old bookmark; only the Admin area can edit history.
[Authorize(Roles="Admin")]
public sealed class LedgerController : Controller
{
    [HttpGet]
    public IActionResult Index(int? leaseId,string? month) =>
        RedirectToAction("Index","Ledger",new { area="Admin",leaseId,month });
}
