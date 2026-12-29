using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Web.Services;
namespace RLRentalApp.Web.Controllers;
[Authorize(Roles="Admin")]
public sealed class TaxController(TaxManager manager,TaxReportPdfService pdf,DocumentStorageManager storage) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? propertyId,string? from,string? to,CancellationToken ct)
    {
        if(!TryRange(from,to,out var start,out var end)) return BadRequest("Select a valid date range of up to 36 months.");
        return View(await manager.GetAsync(propertyId,start,end,ct));
    }
    [HttpPost]
    public async Task<IActionResult> Add(TaxCaptureRequest request,string? from,string? to,CancellationToken ct)
    {
        if(!ModelState.IsValid) TempData["Error"]="Enter valid tax details.";
        else
        {
            var result=await manager.AddAsync(request,new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??""),ct);
            TempData[result.Success?"Success":"Error"]=result.Message;
        }
        return RedirectToAction(nameof(Index),new {propertyId=request.PropertyId,from,to});
    }
    [HttpGet]
    public async Task<IActionResult> Download(int propertyId,string? from,string? to,CancellationToken ct)
    {
        if(!TryRange(from,to,out var start,out var end)) return BadRequest("Select a valid report range.");
        var page=await manager.GetAsync(propertyId,start,end,ct);
        return page.Report is null||page.PropertyId!=propertyId?NotFound():File(pdf.Generate(page.Report),"application/pdf",$"Tax-Report-{propertyId}-{start:yyyy-MM}-to-{end:yyyy-MM}.pdf");
    }
    [HttpPost]
    public async Task<IActionResult> Archive(int propertyId,string? from,string? to,CancellationToken ct)
    {
        if(!TryRange(from,to,out var start,out var end))return BadRequest("Select a valid report range.");
        var page=await manager.GetAsync(propertyId,start,end,ct);
        if(page.Report is null||page.PropertyId!=propertyId)return NotFound();
        var result=await storage.ArchiveAsync(new ArchiveDocumentDto(propertyId,null,end,"Tax reports",
            $"Tax-Report-{propertyId}-{start:yyyy-MM}-to-{end:yyyy-MM}.pdf",pdf.Generate(page.Report),
            new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"")),ct);
        TempData[result.Success?"Success":"Error"]=result.Message;
        return RedirectToAction(nameof(Index),new {propertyId,from,to});
    }
    private static bool TryRange(string? from,string? to,out DateOnly start,out DateOnly end)
    {
        var now=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
        start=new DateOnly(now.Year,1,1);
        end=new DateOnly(now.Year,now.Month,1);
        if(!string.IsNullOrWhiteSpace(from)&&!ProcessingMonth.TryParse(from,out start))return false;
        if(!string.IsNullOrWhiteSpace(to)&&!ProcessingMonth.TryParse(to,out end))return false;
        return start<=end&&(end.Year-start.Year)*12+end.Month-start.Month<36;
    }
}
