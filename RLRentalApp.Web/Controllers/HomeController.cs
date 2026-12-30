using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Web.Services;

namespace RLRentalApp.Web.Controllers;

public sealed class HomeController(DashboardManager manager,MonthlyChecklistManager checklist) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? leaseId,string? month,CancellationToken ct,int? propertyId=null)
    {
        if (!ProcessingMonth.TryParse(month,out var period)) return BadRequest("Select a valid month.");
        return View(await manager.GetAsync(leaseId,period,ct,propertyId,User.IsInRole("Admin")));
    }
    [HttpPost,Authorize(Roles="Admin")]
    public async Task<IActionResult> UpdateChecklist(MonthlyChecklistRequest request,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.Month)||!ProcessingMonth.TryParse(request.Month,out var period))return BadRequest("Select a valid processing month.");
        if(!ModelState.IsValid){TempData["Error"]="Invalid checklist selection.";return RedirectToAction(nameof(Index),new {leaseId=request.ReturnLeaseId,propertyId=request.PropertyId,month=request.Month});}
        var actor=new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"");
        var result=await checklist.UpdateAsync(request,period,actor,ct);
        TempData[result.Success?"Success":"Error"]=result.Message;
        return RedirectToAction(nameof(Index),"Home",new {leaseId=request.ReturnLeaseId,propertyId=request.PropertyId,month=request.Month},"monthly-checklist");
    }
    [HttpPost,Authorize(Roles="Admin")]
    public async Task<IActionResult> UpdateRentHistory(RentHistoryReviewRequest request,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(request.ProcessingMonth)||!ProcessingMonth.TryParse(request.ProcessingMonth,out var period))
            return BadRequest("Select a valid processing month.");
        if(!ModelState.IsValid)TempData["Error"]="Invalid rent history review.";
        else
        {
            var actor=new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"");
            var result=await checklist.UpdateRentHistoryAsync(request,period,actor,ct);
            TempData[result.Success?"Success":"Error"]=result.Message;
        }
        return RedirectToAction(nameof(Index),"Home",new {leaseId=request.ReturnLeaseId,propertyId=request.PropertyId,month=request.ProcessingMonth},"rent-history");
    }
    [HttpGet]
    public async Task<IActionResult> Capture(int leaseId,string? month,string? type,CancellationToken ct)
    {
        if (!ProcessingMonth.TryParse(month,out var period)) return BadRequest("Select a valid month.");
        var entryType=new[]{"Payment","Service","Rent","Adjustment","Credit","Other"}.Contains(type) ? type! : "Payment";
        var today=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
        var date=entryType=="Rent" ? period.AddMonths(1) : today.Year==period.Year && today.Month==period.Month ? today : period.AddMonths(1).AddDays(-1);
        var vm=await manager.GetCaptureAsync(new()
        {
            LeaseId=leaseId,Month=period.ToString("yyyy-MM"),EntryType=entryType,Date=date,
            Description=entryType=="Payment"?"Payment received":entryType=="Rent"?"Rent":"",
            Reason="Monthly transaction capture"
        },ct);
        return vm is null?NotFound():View(vm);
    }
    [HttpPost]
    public async Task<IActionResult> Capture(CaptureTransactionRequest request,CancellationToken ct)
    {
        if (!ProcessingMonth.TryParse(request.Month,out var period)) ModelState.AddModelError("Month","Select a valid month.");
        if (ModelState.IsValid)
        {
            var actor=new AuditActorDto(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"");
            var result=await manager.CaptureAsync(request,actor,ct);
            if (result.Success)
            {
                TempData["Success"]=result.Message;
                return RedirectToAction(nameof(Index),new {leaseId=request.LeaseId,month=period.ToString("yyyy-MM")});
            }
            ModelState.AddModelError("",result.Message);
        }
        var vm=await manager.GetCaptureAsync(request,ct);
        return vm is null?NotFound():View(vm);
    }
}
