using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Web.Areas.Admin.Controllers;

public abstract class AdminControllerBase : Controller
{
    protected AuditActorDto Actor => new(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",User.Identity?.Name ?? "");
    protected void Flash(AdminResultDto result) => TempData[result.Success ? "Success" : "Error"] = result.Message;
}
