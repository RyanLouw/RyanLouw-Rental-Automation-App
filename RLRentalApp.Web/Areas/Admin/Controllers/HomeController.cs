using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class HomeController : Controller
{
    [HttpGet] public IActionResult Index()=>View();
}
