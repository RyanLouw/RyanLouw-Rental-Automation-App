using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RLRentalApp.Core.Managers;
using RLRentalApp.Core.Models.Requests;
using RLRentalApp.Web.Services;
namespace RLRentalApp.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
public sealed class SupplierTemplatesController(SupplierTemplateManager manager) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(int? propertyId,int? id,CancellationToken ct,bool useDefaults=false)=>View(await manager.GetAsync(propertyId,id,ct,useDefaults:useDefaults));

    [HttpPost,RequestSizeLimit(12*1024*1024)]
    public async Task<IActionResult> AddRule(SupplierTemplateRequest request,string? addRule,string? testMonth,string? sourceInvoiceMonth,CancellationToken ct)
    {
        ViewData["TestMonth"]=testMonth;
        ViewData["SourceInvoiceMonth"]=sourceInvoiceMonth;
        manager.AddDraftRule(request,addRule);
        // This edits the unsaved draft, not the database. Incomplete rules are allowed here.
        ModelState.Clear();
        return View("Index",await manager.GetAsync(request.PropertyId,request.Id,ct,request));
    }

    [HttpPost,RequestSizeLimit(12*1024*1024)]
    public async Task<IActionResult> Save(SupplierTemplateRequest request,CancellationToken ct)
    {
        if(ModelState.IsValid)
        {
            var result=await manager.SaveAsync(request,Actor,ct);
            if(result.Success){Flash(result);return RedirectToAction(nameof(Index),new {propertyId=request.PropertyId,id=result.Id});}
            ModelState.AddModelError("",result.Message);
        }
        return View("Index",await manager.GetAsync(request.PropertyId,request.Id,ct,request));
    }

    [HttpPost,RequestSizeLimit(12*1024*1024)]
    public async Task<IActionResult> Test(SupplierTemplateRequest request,IFormFile? samplePdf,string? pdfPassword,string? testMonth,CancellationToken ct,string? sourceInvoiceMonth=null)
    {
        ViewData["TestMonth"]=testMonth;
        ViewData["SourceInvoiceMonth"]=sourceInvoiceMonth;
        DateOnly? invoiceMonth=null;
        if(!string.IsNullOrWhiteSpace(sourceInvoiceMonth))
        {
            if(ProcessingMonth.TryParse(sourceInvoiceMonth,out var sourcePeriod))invoiceMonth=sourcePeriod;
            else ModelState.AddModelError("","Select a valid invoice month.");
        }
        if(!ProcessingMonth.TryParse(testMonth,out var month))ModelState.AddModelError("","Select a valid test month.");
        if(samplePdf is {Length:>DocumentImportManager.MaxPdfBytes})ModelState.AddModelError("","PDF must be 10 MB or smaller.");
        if(ModelState.IsValid)
        {
            byte[]? bytes=null;
            if(samplePdf is {Length:>0}){await using var stream=new MemoryStream();await samplePdf.CopyToAsync(stream,ct);bytes=stream.ToArray();}
            var (test,checks,error)=await manager.TestAsync(request,bytes,pdfPassword,month,ct,invoiceMonth);
            if(error is null)return View("Index",await manager.GetAsync(request.PropertyId,request.Id,ct,request,test,checks));
            ModelState.AddModelError("",error);
        }
        return View("Index",await manager.GetAsync(request.PropertyId,request.Id,ct,request));
    }
}
