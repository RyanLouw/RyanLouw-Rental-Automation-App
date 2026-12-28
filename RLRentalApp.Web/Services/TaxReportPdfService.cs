using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RLRentalApp.Core.Models.DTOs;
namespace RLRentalApp.Web.Services;
public sealed class TaxReportPdfService
{
    public byte[] Generate(TaxReportDto report)=>Document.Create(doc=>doc.Page(page=>{
        page.Size(PageSizes.A4.Landscape());page.Margin(28);page.DefaultTextStyle(s=>s.FontSize(10));
        page.Header().Column(c=>{c.Item().Text("Property tax records").Bold().FontSize(20).FontColor(Colors.Blue.Darken2);
            c.Item().Text($"{report.PropertyName} | {report.From:MMM yyyy} – {report.To:MMM yyyy}");});
        page.Content().PaddingTop(16).Column(c=>{
            c.Item().Text($"Recorded income / credits: R {report.Entries.Where(e=>e.Amount>0).Sum(e=>e.Amount):N2}    Expenses: R {-report.Entries.Where(e=>e.Amount<0).Sum(e=>e.Amount):N2}    Net: R {report.Entries.Sum(e=>e.Amount):N2}").Bold();
            c.Item().PaddingTop(12).Table(t=>{
                t.ColumnsDefinition(cols=>{cols.ConstantColumn(90);cols.ConstantColumn(75);cols.RelativeColumn();cols.ConstantColumn(100);cols.ConstantColumn(95);});
                t.Header(h=>{foreach(var title in new[]{"Date","Type","Description","Source PDF","Amount (R)"})h.Cell().Element(Cell).Text(title).Bold();});
                foreach(var e in report.Entries){t.Cell().Element(Cell).Text(e.Date.ToString("dd/MM/yyyy"));t.Cell().Element(Cell).Text(e.EntryType);t.Cell().Element(Cell).Text(e.Description);t.Cell().Element(Cell).Text(e.SourceFileId?.ToString()??"Manual");t.Cell().Element(Cell).AlignRight().Text(e.Amount.ToString("N2"));}
            });
            c.Item().PaddingTop(10).Text("Recorded rental property cash-flow items; review classifications with your accountant.").FontSize(9);
        });
        page.Footer().AlignRight().Text(t=>{t.Span("Page ");t.CurrentPageNumber();});
    })).GeneratePdf();
    private static IContainer Cell(IContainer c)=>c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(6);
}
