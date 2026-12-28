using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RLRentalApp.Core.Interfaces;
using RLRentalApp.Core.Models.DTOs;

namespace RLRentalApp.Web.Services;

public sealed class StatementPdfService(IConfiguration config, IWebHostEnvironment environment) : IStatementPdfService
{
    public byte[] Generate(StatementDto statement) => Document.Create(document =>
    {
        document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(10));
            page.Header().Element(ComposeHeader);
            page.Content().PaddingTop(16).Column(column =>
            {
                column.Spacing(14);
                column.Item().Element(ComposeOffice);
                column.Item().Element(c => ComposeDetails(c, statement));
                if (!string.IsNullOrWhiteSpace(statement.Lease.PaymentReference))
                    column.Item().Background(Colors.Blue.Lighten5).BorderLeft(4).BorderColor(Colors.Blue.Darken2)
                        .Padding(10).Text(text =>
                        {
                            text.Span("Payment reference: ").SemiBold();
                            text.Span(statement.Lease.PaymentReference!).SemiBold().FontColor(Colors.Blue.Darken3);
                            text.Span(" — please use this exact reference when making payment.");
                        });
                column.Item().Element(c => ComposeTable(c, statement));
                column.Item().PaddingTop(8).Text($"Amount to be paid by {statement.DueDate:dd MMMM yyyy}: {Money(statement.Total)}")
                    .SemiBold().FontSize(13);
                column.Item().Text("DRAFT — demo preview, not an issued statement.").FontSize(8).FontColor(Colors.Grey.Darken1);
            });
            page.Footer().AlignRight().Text(text =>
            {
                text.Span("Page "); text.CurrentPageNumber(); text.Span(" of "); text.TotalPages();
            });
        });
    }).GeneratePdf();

    private void ComposeHeader(IContainer container)
    {
        var logoPath = Path.Combine(environment.WebRootPath, "Logo.jpg");
        container.BorderBottom(2).BorderColor(Colors.Blue.Darken2).PaddingBottom(12).Row(row =>
        {
            row.RelativeItem().Column(left =>
            {
                foreach (var line in config.GetSection("Statement:CompanyLines").Get<string[]>() ?? ["MH & Sons", "Investment", "Properties"])
                    left.Item().Text(line).SemiBold().FontSize(20).FontColor(Colors.Blue.Darken3);
            });
            row.ConstantItem(130).Height(72).AlignCenter().AlignMiddle().Image(logoPath).FitArea();
            row.RelativeItem().AlignRight().Column(right =>
            {
                right.Item().Text("Statement").SemiBold().FontSize(26).FontColor(Colors.Blue.Darken2);
                right.Item().Text($"Issued {DateTime.UtcNow.AddHours(2):dd MMMM yyyy}").FontSize(9).FontColor(Colors.Grey.Darken1);
                right.Item().Text("Draft").FontSize(9).FontColor(Colors.Grey.Darken1);
            });
        });
    }

    private void ComposeOffice(IContainer container) => container.Row(row =>
    {
        row.RelativeItem().Padding(10).Background(Colors.Grey.Lighten4).Column(left =>
        {
            left.Item().Text("Office").SemiBold().FontColor(Colors.Grey.Darken2);
            foreach (var line in config.GetSection("Statement:OfficeAddress").Get<string[]>() ?? [])
                left.Item().Text(line);
        });
        row.RelativeItem().Padding(10).Background(Colors.Grey.Lighten4).Column(right =>
        {
            right.Item().Text("Contact").SemiBold().FontColor(Colors.Grey.Darken2);
            right.Item().Text($"Phone: {config["Statement:Phone"]}").SemiBold();
            right.Item().Text($"Fax: {config["Statement:Fax"]}").SemiBold();
            right.Item().Text($"E-mail: {config["Statement:Email"]}").FontColor(Colors.Blue.Medium);
        });
    });

    private static void ComposeDetails(IContainer container, StatementDto statement) => container.Row(row =>
    {
        row.RelativeItem().Padding(12).Border(1).BorderColor(Colors.Grey.Lighten2).Column(left =>
        {
            left.Item().Text("Statement details").SemiBold().FontColor(Colors.Grey.Darken1);
            left.Item().Text($"Statement month: {statement.DueDate:MMMM yyyy}");
            left.Item().Text($"Payment due: {statement.DueDate:dd MMMM yyyy}");
            left.Item().Text($"Current balance: {Money(statement.Total)}").SemiBold().FontSize(12);
        });
        row.RelativeItem().Padding(12).Border(1).BorderColor(Colors.Grey.Lighten2).Column(right =>
        {
            right.Item().Text("Statement To").SemiBold().FontColor(Colors.Grey.Darken1);
            right.Item().Text(statement.Lease.TenantName).SemiBold().FontSize(13);
            right.Item().Text(statement.Lease.PropertyName).FontSize(13);
            right.Item().Text(statement.Lease.PropertyAddress?.Trim() ?? "").FontSize(11).FontColor(Colors.Grey.Darken1);
        });
    });

    private static void ComposeTable(IContainer container, StatementDto statement) => container.Table(table =>
    {
        table.ColumnsDefinition(columns =>
        {
            columns.ConstantColumn(85); columns.RelativeColumn();
            columns.ConstantColumn(90); columns.ConstantColumn(100);
        });
        table.Header(header =>
        {
            header.Cell().Element(HeaderCell).Text("Date").SemiBold();
            header.Cell().Element(HeaderCell).Text("Description").SemiBold();
            header.Cell().Element(HeaderCell).AlignRight().Text("Amount").SemiBold();
            header.Cell().Element(HeaderCell).AlignRight().Text("Balance").SemiBold();
        });
        AddRow(table, statement.PeriodStart, "Balance brought forward", null, statement.OpeningBalance);
        foreach (var row in statement.Rows)
            AddRow(table, row.Date, row.Description, row.Amount, row.Balance);
    });

    private static void AddRow(TableDescriptor table, DateOnly date, string description, decimal? amount, decimal balance)
    {
        table.Cell().Element(BodyCell).Text(date.ToString("dd MMM yyyy"));
        table.Cell().Element(BodyCell).Text(description);
        table.Cell().Element(BodyCell).AlignRight().Text(amount is null ? "" : Money(amount.Value));
        table.Cell().Element(BodyCell).AlignRight().Text(Money(balance));
    }

    private static IContainer HeaderCell(IContainer c) => c.Background(Colors.Grey.Lighten3)
        .PaddingVertical(6).PaddingHorizontal(8).BorderBottom(1).BorderColor(Colors.Grey.Lighten1);
    private static IContainer BodyCell(IContainer c) => c.PaddingVertical(5).PaddingHorizontal(8)
        .BorderBottom(1).BorderColor(Colors.Grey.Lighten3);
    private static string Money(decimal amount) => $"R {amount.ToString("N2", CultureInfo.InvariantCulture)}";
}
