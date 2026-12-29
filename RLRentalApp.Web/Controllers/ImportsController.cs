using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.DTOs;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Web.Services;
namespace RLRentalApp.Web.Controllers;
public sealed class ImportsController(DocumentImportManager manager) : Controller
{
    private AuditActorDto Actor=>new(User.FindFirstValue(ClaimTypes.NameIdentifier)??"",User.Identity?.Name??"");

    [HttpPost,RequestSizeLimit(11*1024*1024)]
    public async Task<IActionResult> Preview(IFormFile? pdfFile,string? pdfPassword,string kind,int propertyId,int? leaseId,string? month,CancellationToken ct,int templateId=0,string? sourceInvoiceMonth=null)
    {
        if((kind is "Tax" or "Supplier")&&!User.IsInRole("Admin")) return Forbid();
        if(!ProcessingMonth.TryParse(month,out var period)||pdfFile is null||pdfFile.Length<=0||pdfFile.Length>DocumentImportManager.MaxPdfBytes)
        { TempData["Error"]="Select a processing month and a PDF up to 10 MB."; return Back(kind,propertyId,leaseId,month); }
        DateOnly? invoiceMonth=null;
        if(kind=="Supplier"&&!string.IsNullOrWhiteSpace(sourceInvoiceMonth))
        {
            if(!ProcessingMonth.TryParse(sourceInvoiceMonth,out var sourcePeriod))
            {TempData["Error"]="Select a valid invoice month.";return Back(kind,propertyId,leaseId,month);}
            invoiceMonth=sourcePeriod;
        }
        await using var stream=new MemoryStream();
        await pdfFile.CopyToAsync(stream,ct);
        var (id,message)=await manager.PreviewAsync(kind,propertyId,leaseId,period,pdfFile.FileName,stream.ToArray(),pdfPassword,Actor,ct,templateId,invoiceMonth);
        if(id is null){TempData["Error"]=message;return Back(kind,propertyId,leaseId,month);}
        return RedirectToAction(nameof(Review),new {id});
    }

    [HttpGet]
    public async Task<IActionResult> Review(long id,CancellationToken ct)
    {
        var vm=await manager.GetAsync(id,Actor,ct);
        if(vm is null) return NotFound();
        if((vm.Document.Kind is "Tax" or "Supplier")&&!User.IsInRole("Admin")) return Forbid();
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Confirm(ImportConfirmRequest request,CancellationToken ct)
    {
        var vm=await manager.GetAsync(request.DocumentId,Actor,ct,request);
        if(vm is null) return NotFound();
        if((vm.Document.Kind is "Tax" or "Supplier")&&!User.IsInRole("Admin")) return Forbid();
        if(ModelState.IsValid)
        {
            var result=await manager.ConfirmAsync(request,Actor,ct);
            if(result.Success)
            {
                TempData["Success"]=result.Message;
                return Back(vm.Document.Kind,vm.Document.PropertyId,vm.Document.LeaseId,vm.Document.Month.ToString("yyyy-MM"));
            }
            ModelState.AddModelError("",result.Message);
        }
        return View("Review",vm);
    }

    [HttpPost,Authorize(Roles="Admin")]
    public async Task<IActionResult> Check(ImportConfirmRequest request,CancellationToken ct)
    {
        request.ConfirmWarnings=false;
        var vm=await manager.GetAsync(request.DocumentId,Actor,ct,request);
        return vm is null?NotFound():View("Review",vm);
    }

    [HttpGet,Authorize(Roles="Admin")]
    public async Task<IActionResult> Download(long id,CancellationToken ct)
    {
        var file=await manager.GetFileAsync(id,ct);
        return file is null?NotFound():File(file.Content,"application/pdf",file.FileName);
    }

    private IActionResult Back(string kind,int propertyId,int? leaseId,string? month)=>
        (kind=="Tax"||kind=="Supplier"&&leaseId is null)?RedirectToAction("Index","Tax",new {propertyId,from=month,to=month}):RedirectToAction("Index","Home",new {leaseId,month});
}
