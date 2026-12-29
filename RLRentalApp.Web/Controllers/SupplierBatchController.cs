using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Web.Services;

namespace RLRentalApp.Web.Controllers;

[Authorize(Roles="Admin")]
public sealed class SupplierBatchController(SupplierBatchManager manager) : Controller
{
    private AuditActorDto Actor=>new(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"");

    [HttpPost,RequestSizeLimit(55*1024*1024)]
    public async Task<IActionResult> Upload(List<IFormFile> pdfFiles,string? pdfPassword,int propertyId,int? leaseId,string? month,bool setup,CancellationToken ct)
    {
        if(!ProcessingMonth.TryParse(month,out var period)||pdfFiles.Count is <1 or >SupplierBatchManager.MaxFiles||pdfFiles.Any(f=>f.Length<5||f.Length>DocumentImportManager.MaxPdfBytes))
        {
            TempData["Error"]="Choose 1–5 PDFs, each up to 10 MB, and a valid processing month. Skip supplier upload if no statements apply.";
            return Back(propertyId,leaseId,month,setup);
        }
        var files=new List<ImportFileDto>();
        foreach(var pdf in pdfFiles)
        {
            await using var stream=new MemoryStream();
            await pdf.CopyToAsync(stream,ct);
            files.Add(new(Path.GetFileName(pdf.FileName),stream.ToArray()));
        }
        var (page,errors)=await manager.UploadAsync(propertyId,leaseId,period,files,pdfPassword,Actor,ct);
        if(page is null){TempData["Error"]=string.Join(" ",errors);return Back(propertyId,leaseId,month,setup);}
        ViewData["Setup"]=setup;
        return View("Review",page);
    }

    [HttpPost,RequestFormLimits(ValueCountLimit=18000)]
    public async Task<IActionResult> Review(SupplierBatchRequest request,string? command,int? applyIndex,bool setup,CancellationToken ct)
    {
        ViewData["Setup"]=setup;
        var page=await manager.GetAsync(request,Actor,ct,applyIndex);
        if(page is null)return NotFound();
        if(applyIndex.HasValue||command=="check")
        {
            request.ConfirmWarnings=false;request.ConfirmReviewed=false;
            ModelState.Clear();
            return View(page);
        }
        if(ModelState.IsValid&&(command is "saveTemplates" or "post"))
        {
            var result=await manager.SaveAsync(page,command=="saveTemplates",Actor,ct);
            if(result.Success)
            {
                TempData["Success"]=result.Message;
                return Back(page.PropertyId,page.LeaseId,page.Month.ToString("yyyy-MM"),setup);
            }
            ModelState.AddModelError("",result.Message);
        }
        return View(page);
    }

    private IActionResult Back(int propertyId,int? leaseId,string? month,bool setup)=>
        setup?RedirectToAction("Index","SupplierTemplates",new {area="Admin",propertyId}):
        leaseId is null?RedirectToAction("Index","Tax",new {propertyId,from=month,to=month}):
        RedirectToAction("Index","Home",new {leaseId,month});
}
