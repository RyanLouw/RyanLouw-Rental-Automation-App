using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Web.Services;

public sealed class StatementPdfService(IConfiguration config) : IStatementPdfService
{
    public byte[] Generate(StatementDto statement) => Document.Create(document =>
    {
        document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            page.DefaultTextStyle(x => x.FontSize(10));
            page.Header().Column(column =>
            {
                column.Item().Text(config["Statement:CompanyName"] ?? "MH & Sons Investment Properties").Bold().FontSize(17);
                column.Item().Text("DRAFT STATEMENT").FontColor(Colors.Blue.Darken3).Bold().FontSize(15);
                column.Item().Text($"Property: {statement.Lease.PropertyName}  |  Tenant: {statement.Lease.TenantName}");
                column.Item().Text($"Period: {statement.PeriodStart:MMMM yyyy}  |  Due: {statement.DueDate:dd MMM yyyy}");
            });
            page.Content().PaddingTop(16).Column(column =>
            {
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(77); columns.RelativeColumn(3);
                        columns.RelativeColumn(); columns.RelativeColumn();
                    });
                    table.Header(header =>
                    {
                        foreach (var label in new[] { "Date", "Description", "Amount (R)", "Balance (R)" })
                            header.Cell().Background(Colors.Blue.Darken3).Padding(6).Text(label).FontColor(Colors.White).Bold();
                    });
                    AddRow(table, statement.PeriodStart, "Balance brought forward", null, statement.OpeningBalance);
                    foreach (var row in statement.Rows)
                        AddRow(table, row.Date, row.Description, row.Amount, row.Balance);
                });
                column.Item().PaddingTop(12).AlignRight().Text($"Amount payable by {statement.DueDate:dd MMM yyyy}: R {Money(statement.Total)}").Bold().FontSize(13);
                column.Item().PaddingTop(6).Text("Demo preview; not an issued statement.").FontSize(9);
                foreach (var warning in statement.Warnings)
                    column.Item().Text(warning).FontSize(8);
            });
            page.Footer().AlignRight().Text(text =>
            {
                text.Span("Page "); text.CurrentPageNumber(); text.Span(" of "); text.TotalPages();
            });
        });
    }).GeneratePdf();

    private static void AddRow(TableDescriptor table, DateOnly date, string description, decimal? amount, decimal balance)
    {
        table.Cell().Element(Cell).Text(date.ToString("dd/MM/yyyy"));
        table.Cell().Element(Cell).Text(description);
        table.Cell().Element(Cell).AlignRight().Text(amount is null ? "" : Money(amount.Value));
        table.Cell().Element(Cell).AlignRight().Text(Money(balance));
    }

    private static IContainer Cell(IContainer c) => c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(5);
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.GetCultureInfo("en-ZA"));
}
