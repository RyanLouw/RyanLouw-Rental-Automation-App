using Microsoft.AspNetCore.Http;
using QuestPDF.Infrastructure;
using QuestPDF.Helpers;
using QuestPDF.Fluent;
using RLRentalApp.Models;
using RLRentalApp.Web.DataAccess;
using RLRentalApp.Web.Services;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Net.Mail;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;

namespace RLRentalApp.Web.Managers;

public class PropertyDashboardManager : IPropertyDashboardManager
{
    private static readonly string[] TaxPdfProfileKeys =
    [
        "basic_electricity", "basic_water", "basic_sewerage", "property_rates_residential",
        "property_rates_rebate", "property_rates_residential_rebate", "levy", "csos", "hoa",
        "security_levy", "communal_electricity", "communal_water", "electricity_demand_charge",
        "electricity_surcharge", "electricity_basic_charge"
    ];
    private readonly IPropertyDashboardDataAccess _dataAccess;
    private readonly IEmailService _emailService;
    private readonly IGoogleDriveStorageService? _googleDriveStorageService;

    public PropertyDashboardManager(
        IPropertyDashboardDataAccess dataAccess,
        IEmailService emailService,
        IGoogleDriveStorageService? googleDriveStorageService = null)
    {
        _dataAccess = dataAccess;
        _emailService = emailService;
        _googleDriveStorageService = googleDriveStorageService;
    }

    private static string BuildFullAddress(PropertyOptionVm property)
    {
        return string.IsNullOrWhiteSpace(property.AddressLine2)
            ? property.AddressLine1
            : $"{property.AddressLine1}, {property.AddressLine2}";
    }

    private static class StatementPdfConstants
    {
        public const string CompanyLine1 = "MH & Sons";
        public const string CompanyLine2 = "Investment";
        public const string CompanyLine3 = "Properties";
        public const string HeaderTitle = "Statement";
        public const string LogoRelativePath = "wwwroot/Logo.enc";//C:\Users\louwr\Source\Repos\RyanLouw-Rental-Automation-App\RLRentalApp.Web\wwwroot\Logo.enc
        public const string OfficeAddressLine1 = "No 9 Waterberg straat";
        public const string OfficeAddressLine2 = "Noordheuwel X6";
        public const string OfficeAddressLine3 = "Krugersdorp";
        public const string OfficeAddressLine4 = "10/4/1904";
        public const string Phone = "084 588 4884";
        public const string Fax = "086 507 2111";
        public const string Email = "hrlouw@justice.gov.za";
    }

    public async Task<HomeIndexVm> GetDashboardAsync()
    {
        var properties = await _dataAccess.LoadPropertiesAsync();

        return new HomeIndexVm
        {
            Properties = properties
        };
    }

    public async Task<PropertyStatusVm?> GetPropertyStatusAsync(int propertyId)
    {
        var property = await _dataAccess.LoadPropertyAsync(propertyId);
        if (property is null)
        {
            return null;
        }

        var activeLease = await _dataAccess.LoadActiveLeaseAsync(propertyId);
        if (activeLease is null)
        {
            return new PropertyStatusVm
            {
                PropertyId = property.Id,
                PropertyName = property.Name,
                PropertyAddress = property.AddressLine1,
                IsPropertyActive = property.IsActive,
                HasActiveLease = false
            };
        }

        var currentMonthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var latestRent = await _dataAccess.LoadLatestRentAsync(activeLease.LeaseId, DateTime.UtcNow.Date);
        var snapshot = await _dataAccess.LoadStatementSnapshotAsync(activeLease.LeaseId, currentMonthStart);
        var openingOutstanding = await _dataAccess.LoadOpeningOutstandingAsync(activeLease.TenantId);

        return new PropertyStatusVm
        {
            PropertyId = property.Id,
            PropertyName = property.Name,
            PropertyAddress = property.AddressLine1,
            IsPropertyActive = property.IsActive,
            HasActiveLease = true,
            LeaseId = activeLease.LeaseId,
            TenantId = activeLease.TenantId,
            TenantName = activeLease.TenantName,
            TenantEmail = activeLease.TenantEmail,
            PaymentReference = activeLease.PaymentReference,
            LeaseStartDate = activeLease.StartDate,
            LatestRent = latestRent,
            OpeningOutstanding = openingOutstanding,
            CurrentMonthServiceTotal = snapshot.CurrentMonthServiceTotal,
            CurrentMonthPaymentTotal = snapshot.CurrentMonthPaymentTotal,
            CurrentBalance = openingOutstanding + snapshot.AmountThroughMonth
        };
    }

    public async Task<PropertyStatementVm?> GetPropertyStatementAsync(int propertyId, DateTime? statementMonth = null)
    {
        var property = await _dataAccess.LoadPropertyAsync(propertyId);
        var activeLease = await _dataAccess.LoadActiveLeaseAsync(propertyId);

        if (property is null || activeLease is null)
        {
            return null;
        }

        var openingOutstanding = await _dataAccess.LoadOpeningOutstandingAsync(activeLease.TenantId);
        var monthStart = new DateTime((statementMonth ?? DateTime.UtcNow).Year, (statementMonth ?? DateTime.UtcNow).Month, 1);
        var windowStart = monthStart.AddMonths(-2);
        var statementWindowOpening = openingOutstanding + await _dataAccess.LoadStatementAmountBeforeDateAsync(activeLease.LeaseId, windowStart);
        var snapshot = await _dataAccess.LoadStatementSnapshotAsync(activeLease.LeaseId, monthStart);
        var rawEntries = new List<StatementEntryDataModel>();
        for (var i = 0; i < 3; i++)
        {
            var windowMonth = windowStart.AddMonths(i);
            var monthEntries = await _dataAccess.LoadMonthEntriesAsync(activeLease.LeaseId, windowMonth);
            rawEntries.AddRange(monthEntries);
        }

        var statementEntries = rawEntries
            .OrderBy(x => x.EntryDate)
            .ThenBy(x => x.EntryType)
            .Select(x => new PropertyStatementEntryVm
            {
                StatementEntryId = x.StatementEntryId,
                EntryDate = x.EntryDate,
                EntryType = x.EntryType,
                Description = x.Description,
                Amount = x.Amount,
                CanEdit = string.Equals(x.SourceTable, "payment", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(x.SourceTable, "service_charge", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(x.SourceTable, "rent_rate", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(x.SourceTable, "tenant_deposit", StringComparison.OrdinalIgnoreCase)
            })
            .ToList();

        var runningBalance = statementWindowOpening;
        foreach (var entry in statementEntries)
        {
            runningBalance += entry.Amount;
            entry.RunningBalance = runningBalance;
        }

        return new PropertyStatementVm
        {
            PropertyId = property.Id,
            LeaseId = activeLease.LeaseId,
            TenantId = activeLease.TenantId,
            PropertyName = property.Name,
            PropertyAddress = BuildFullAddress(property),
            TenantName = activeLease.TenantName,
            PaymentReference = activeLease.PaymentReference,
            OpeningOutstanding = statementWindowOpening,
            CurrentBalance = openingOutstanding + snapshot.AmountThroughMonth,
            StatementMonth = monthStart,
            Entries = statementEntries
        };
    }



    public async Task<PropertyStatementPdfVm?> GeneratePropertyStatementPdfAsync(int propertyId, DateTime? statementMonth = null)
    {
        var statement = await GetPropertyStatementAsync(propertyId, statementMonth);
        if (statement is null)
        {
            return null;
        }

        var generatedOn = DateTime.Now;
        var dueMonth = new DateTime(statement.StatementMonth.Year, statement.StatementMonth.Month, 1).AddMonths(1);
        var dueDate = new DateTime(dueMonth.Year, dueMonth.Month, 4);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Content().Column(column =>
                {
                    column.Spacing(16);

                    column.Item().BorderBottom(2).BorderColor(Colors.Blue.Darken2).PaddingBottom(12).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(StatementPdfConstants.CompanyLine1).SemiBold().FontSize(20).FontColor(Colors.Blue.Darken3);
                            left.Item().Text(StatementPdfConstants.CompanyLine2).SemiBold().FontSize(20).FontColor(Colors.Blue.Darken3);
                            left.Item().Text(StatementPdfConstants.CompanyLine3).SemiBold().FontSize(20).FontColor(Colors.Blue.Darken3);
                        });

                        row.ConstantItem(130).Height(64).Column(logo =>
                        {
                            var logoPath = ResolveStatementLogoPath();
                            if (!string.IsNullOrWhiteSpace(logoPath))
                            {
                                logo.Item().AlignCenter().AlignMiddle().Image(logoPath).FitArea();
                            }
                            else
                            {
                                logo.Item()
                                    .Border(1)
                                    .BorderColor(Colors.Grey.Lighten1)
                                    .Background(Colors.Grey.Lighten4)
                                    .AlignCenter()
                                    .AlignMiddle()
                                    .Text("Logo")
                                    .SemiBold()
                                    .FontSize(12)
                                    .FontColor(Colors.Grey.Darken1);
                            }
                        });

                        row.RelativeItem().AlignRight().Column(right =>
                        {
                            right.Item().Text(StatementPdfConstants.HeaderTitle)
                                .SemiBold()
                                .FontSize(26)
                                .FontColor(Colors.Blue.Darken2);
                            right.Item().Text($"Issued {generatedOn:dd MMMM yyyy}").FontSize(9).FontColor(Colors.Grey.Darken1);
                        });
                    });

                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Padding(10).Background(Colors.Grey.Lighten4).Column(left =>
                        {
                            left.Item().Text("Office").SemiBold().FontColor(Colors.Grey.Darken2);
                            left.Item().Text(StatementPdfConstants.OfficeAddressLine1);
                            left.Item().Text(StatementPdfConstants.OfficeAddressLine2);
                            left.Item().Text(StatementPdfConstants.OfficeAddressLine3);
                            left.Item().Text(StatementPdfConstants.OfficeAddressLine4);
                        });

                        row.RelativeItem().Padding(10).Background(Colors.Grey.Lighten4).Column(right =>
                        {
                            right.Item().Text("Contact").SemiBold().FontColor(Colors.Grey.Darken2);
                            right.Item().Text($"Phone: {StatementPdfConstants.Phone}").SemiBold();
                            right.Item().Text($"Fax: {StatementPdfConstants.Fax}").SemiBold();
                            right.Item().Text($"E-mail: {StatementPdfConstants.Email}").FontColor(Colors.Blue.Medium);
                        });
                    });

                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Padding(12).Border(1).BorderColor(Colors.Grey.Lighten2).Column(left =>
                        {
                            left.Item().Text("Statement details").SemiBold().FontColor(Colors.Grey.Darken1);
                            left.Item().Text($"Statement month: {statement.StatementMonth:MMMM yyyy}");
                            left.Item().Text($"Payment due: {dueDate:dd MMMM yyyy}");
                            left.Item().Text($"Current balance: {FormatMoney(statement.CurrentBalance)}").SemiBold().FontSize(12);
                        });

                        row.RelativeItem().Padding(12).Border(1).BorderColor(Colors.Grey.Lighten2).Column(right =>
                        {
                            right.Item().Text("Statement To").SemiBold().FontColor(Colors.Grey.Darken1);
                            right.Item().Text(statement.TenantName).SemiBold().FontSize(13);
                            right.Item().Text(statement.PropertyName).FontSize(13);
                            right.Item().Text(statement.PropertyAddress).FontSize(11).FontColor(Colors.Grey.Darken1);
                        });
                    });

                    if (!string.IsNullOrWhiteSpace(statement.PaymentReference))
                    {
                        column.Item()
                            .Background(Colors.Blue.Lighten5)
                            .BorderLeft(4)
                            .BorderColor(Colors.Blue.Darken2)
                            .Padding(10)
                            .Text(text =>
                            {
                                text.Span("Payment reference: ").SemiBold();
                                text.Span(statement.PaymentReference).SemiBold().FontColor(Colors.Blue.Darken3);
                                text.Span(" — please use this exact reference when making payment.");
                            });
                    }

                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(85);
                            columns.ConstantColumn(80);
                            columns.RelativeColumn();
                            columns.ConstantColumn(90);
                            columns.ConstantColumn(100);
                        });

                        table.Header(header =>
                        {
                            static IContainer HeaderCell(IContainer container) => container
                                .Background(Colors.Grey.Lighten3)
                                .PaddingVertical(6)
                                .PaddingHorizontal(8)
                                .BorderBottom(1)
                                .BorderColor(Colors.Grey.Lighten1);

                            header.Cell().Element(HeaderCell).Text("Date").SemiBold();
                            header.Cell().Element(HeaderCell).Text("Type").SemiBold();
                            header.Cell().Element(HeaderCell).Text("Description").SemiBold();
                            header.Cell().Element(HeaderCell).AlignRight().Text("Amount").SemiBold();
                            header.Cell().Element(HeaderCell).AlignRight().Text("Balance").SemiBold();
                        });

                        foreach (var entry in statement.Entries)
                        {
                            static IContainer BodyCell(IContainer container) => container
                                .PaddingVertical(5)
                                .PaddingHorizontal(8)
                                .BorderBottom(1)
                                .BorderColor(Colors.Grey.Lighten3);

                            table.Cell().Element(BodyCell).Text(entry.EntryDate.ToString("dd MMM yyyy"));
                            table.Cell().Element(BodyCell).Text(entry.EntryType);
                            table.Cell().Element(BodyCell).Text(entry.Description);
                            table.Cell().Element(BodyCell).AlignRight().Text(FormatMoney(entry.Amount));
                            table.Cell().Element(BodyCell).AlignRight().Text(FormatMoney(entry.RunningBalance));
                        }
                    });

                    column.Item().PaddingTop(8).Text($"Amount to be paid by {dueDate:dd MMMM yyyy}: {FormatMoney(statement.CurrentBalance)}")
                        .SemiBold()
                        .FontSize(13);
                });

                page.Footer().AlignRight().Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();

        var fileName = BuildStatementPdfFileName(statement);
        var googleDriveFileId = _googleDriveStorageService is null
            ? null
            : await _googleDriveStorageService.UploadFileAsync(fileName, pdfBytes, "application/pdf");

        return new PropertyStatementPdfVm
        {
            PdfBytes = pdfBytes,
            FileName = fileName,
            GoogleDriveFileId = googleDriveFileId
        };
    }


    private static string? ResolveStatementLogoPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), StatementPdfConstants.LogoRelativePath),
            Path.Combine(AppContext.BaseDirectory, StatementPdfConstants.LogoRelativePath)
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string FormatMoney(decimal value) => $"R {value.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string BuildStatementPdfFileName(PropertyStatementVm statement)
    {
        var sanitizedName = Regex.Replace(statement.PropertyName.ToLowerInvariant(), "[^a-z0-9-]", "-");
        sanitizedName = Regex.Replace(sanitizedName, "-+", "-").Trim('-');
        return $"tenant-statement-{sanitizedName}-{statement.StatementMonth:yyyy-MM}.pdf";
    }





    public async Task<UpdateStatementEntryResultVm> UpdateStatementEntryAsync(UpdateStatementEntryRequestVm request)
    {
        if (request.StatementEntryId <= 0)
        {
            return new UpdateStatementEntryResultVm { Success = false, Message = "Invalid statement row." };
        }

        var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
        if (activeLease is null)
        {
            return new UpdateStatementEntryResultVm { Success = false, Message = "No active lease found for selected property." };
        }

        return await _dataAccess.UpdateStatementEntryAsync(
            activeLease.LeaseId,
            request.StatementEntryId,
            request.EntryDate,
            request.Amount,
            request.Description ?? string.Empty);
    }


    public async Task<SaveRentResultVm> SaveRentAsync(SaveRentRequestVm request)
    {
        if (request.Amount <= 0)
        {
            return new SaveRentResultVm
            {
                Success = false,
                Message = "Rent amount must be greater than zero."
            };
        }

        var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
        if (activeLease is null)
        {
            return new SaveRentResultVm
            {
                Success = false,
                Message = "No active lease found for the selected property."
            };
        }

        var effectiveFrom = new DateTime(request.EffectiveFrom.Year, request.EffectiveFrom.Month, 1);
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? "Captured from dashboard" : request.Notes;

        var changed = await _dataAccess.UpsertRentRateAsync(activeLease.LeaseId, effectiveFrom, request.Amount, notes);

        return new SaveRentResultVm
        {
            Success = changed > 0,
            Message = changed > 0
                ? $"Rent saved for {effectiveFrom:yyyy-MM}: {request.Amount:N2}."
                : "No rent changes were saved."
        };
    }

    public async Task<SaveServicesResultVm> SaveServicesAsync(SaveServicesRequestVm request)
    {
        var charges = new List<ServiceChargeInsertDataModel>();

        AddCharge(charges, "Electricity", request.ElectricityAmount, request.BillingPeriod, request.Notes);
        AddCharge(charges, "Water", request.WaterAmount, request.BillingPeriod, request.Notes);
        AddCharge(charges, "Sanitation", request.SewerageAmount, request.BillingPeriod, request.Notes);
        AddCharge(charges, "Refuse", request.RefuseAmount, request.BillingPeriod, request.Notes);

        var previousAmounts = await _dataAccess.LoadLatestServiceAmountsAsync(request.PropertyId);
        var unusual = FindUnusualServiceAmounts(charges, previousAmounts);
        if (unusual.Count > 0 && !request.ConfirmUnusualAmounts)
        {
            return new SaveServicesResultVm
            {
                Success = false,
                Message = $"Review and confirm the unusual amount(s) before saving: {string.Join(", ", unusual)}."
            };
        }

        var taxEntries = new List<PropertyTaxEntryInsertDataModel>();
        AddTaxEntries(taxEntries, request.PropertyId, request.BillingPeriod, request, request.Notes);

        if (charges.Count == 0 && taxEntries.Count == 0)
        {
            return new SaveServicesResultVm
            {
                Success = false,
                Message = "Please capture at least one service or tax amount."
            };
        }

        var insertedServices = 0;
        if (charges.Count > 0)
        {
            var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
            if (activeLease is null)
            {
                return new SaveServicesResultVm
                {
                    Success = false,
                    Message = "No active lease found for the selected property."
                };
            }

            insertedServices = await _dataAccess.InsertServiceChargesAsync(activeLease.LeaseId, charges);
        }

        var insertedTaxEntries = taxEntries.Count > 0
            ? await _dataAccess.InsertPropertyTaxEntriesAsync(taxEntries)
            : 0;

        var parts = new List<string>();
        if (insertedServices > 0)
        {
            parts.Add($"saved {insertedServices} service charge(s)");
        }
        if (insertedTaxEntries > 0)
        {
            parts.Add($"saved {insertedTaxEntries} tax entr{(insertedTaxEntries == 1 ? "y" : "ies")}");
        }

        return new SaveServicesResultVm
        {
            Success = insertedServices > 0 || insertedTaxEntries > 0,
            AddedCount = insertedServices + insertedTaxEntries,
            Message = parts.Count > 0 ? $"Successfully {string.Join(" and ", parts)}." : "No service charges or tax entries were saved."
        };
    }


    public async Task<SendTenantEmailResultVm> SendTenantEmailAsync(SendTenantEmailRequestVm request)
    {
        var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
        if (activeLease is null)
        {
            return new SendTenantEmailResultVm { Success = false, Message = "No active lease found for the selected property." };
        }

        if (string.IsNullOrWhiteSpace(activeLease.TenantEmail))
        {
            return new SendTenantEmailResultVm { Success = false, Message = "The active tenant does not have an email address saved.", RecipientEmail = string.Empty };
        }

        var recipientEmail = activeLease.TenantEmail.Trim();
        if (!MailAddress.TryCreate(recipientEmail, out var recipientAddress)
            || !string.Equals(recipientAddress.Address, recipientEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new SendTenantEmailResultVm
            {
                Success = false,
                RecipientEmail = recipientEmail,
                Message = $"The tenant email address '{recipientEmail}' is invalid. Update it in Admin and enter one address only, for example name@example.com."
            };
        }

        var statement = await GetPropertyStatementAsync(request.PropertyId, request.StatementMonth);
        var statementPdf = await GeneratePropertyStatementPdfAsync(request.PropertyId, request.StatementMonth);

        if (statement is null || statementPdf is null)
        {
            return new SendTenantEmailResultVm
            {
                Success = false,
                RecipientEmail = recipientEmail,
                Message = "Could not build the statement for this property."
            };
        }

        var subject = $"Statement - {statement.PropertyAddress} - {statement.StatementMonth:MMMM yyyy}";
        var body = $"Please see attached statement for {statement.StatementMonth:MMMM yyyy}.";

        try
        {
            await _emailService.SendEmailAsync(
                recipientEmail,
                subject,
                body,
                statementPdf.PdfBytes,
                statementPdf.FileName,
                "application/pdf");

            return new SendTenantEmailResultVm
            {
                Success = true,
                RecipientEmail = recipientEmail,
                Message = $"Statement email sent to {recipientEmail}."
            };
        }
        catch (Exception ex)
        {
            return new SendTenantEmailResultVm
            {
                Success = false,
                RecipientEmail = recipientEmail,
                Message = $"Failed to send email: {ex.Message}"
            };
        }
    }


    public async Task<SavePaymentsResultVm> SavePaymentsAsync(SavePaymentsRequestVm request)
    {
        if (request.RenterMatches.Count > 0)
        {
            return await SaveRenterMatchPaymentsAsync(request);
        }

        var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
        if (activeLease is null)
        {
            return new SavePaymentsResultVm
            {
                Success = false,
                Message = "No active lease found for the selected property."
            };
        }

        return await SavePaymentsForLeaseAsync(activeLease.LeaseId, request.Payments, request.Notes, "Captured from statement PDF");
    }

    private async Task<SavePaymentsResultVm> SaveRenterMatchPaymentsAsync(SavePaymentsRequestVm request)
    {
        var matches = request.RenterMatches
            .Where(x => x.LeaseId > 0 && x.Payments.Any(p => p.Amount > 0))
            .ToList();

        if (matches.Count == 0)
        {
            return new SavePaymentsResultVm
            {
                Success = false,
                Message = "No matched renter payments to save."
            };
        }

        var savedPayments = new List<PaymentCandidateVm>();
        var addedCount = 0;
        var skippedDuplicates = 0;

        foreach (var match in matches)
        {
            var result = await SavePaymentsForLeaseAsync(
                match.LeaseId,
                match.Payments,
                request.Notes,
                $"Captured from bank PDF for {match.PaymentReference}");

            addedCount += result.AddedCount;
            skippedDuplicates += result.SkippedDuplicates;
            savedPayments.AddRange(result.SavedPayments);
        }

        return new SavePaymentsResultVm
        {
            Success = addedCount > 0,
            AddedCount = addedCount,
            SkippedDuplicates = skippedDuplicates,
            SavedPayments = savedPayments,
            RenterMatches = request.RenterMatches,
            Message = addedCount > 0
                ? $"Saved {addedCount} payment(s) across {matches.Count} renter(s). Skipped {skippedDuplicates} duplicate(s)."
                : $"No new payments saved. Skipped {skippedDuplicates} duplicate(s)."
        };
    }


    public async Task<ManualLateChargeResultVm> SaveManualLateChargeAsync(ManualLateChargeRequestVm request)
    {
        var activeLease = await _dataAccess.LoadActiveLeaseAsync(request.PropertyId);
        if (activeLease is null)
        {
            return new ManualLateChargeResultVm { Success = false, Message = "No active lease found for selected property." };
        }

        if (request.InterestAmount <= 0 && !request.AddLetterFee)
        {
            return new ManualLateChargeResultVm { Success = false, Message = "Enter an interest amount or choose the R200 late payment letter fee." };
        }

        var chargeDate = request.ChargeDate == default ? DateTime.UtcNow.Date : request.ChargeDate.Date;
        var added = await _dataAccess.InsertManualLateChargesAsync(
            activeLease.LeaseId,
            chargeDate,
            request.InterestAmount,
            request.AddLetterFee,
            request.Notes);

        var emailAttempted = false;
        if (added > 0 && request.AddLetterFee && !string.IsNullOrWhiteSpace(activeLease.TenantEmail))
        {
            var status = await GetPropertyStatusAsync(request.PropertyId);
            emailAttempted = true;
            await SendManualLatePaymentNoticeAsync(
                activeLease.TenantName,
                activeLease.TenantEmail,
                chargeDate,
                request.InterestAmount,
                request.AddLetterFee ? 200m : 0m,
                status?.CurrentBalance ?? 0m,
                request.Notes);
        }

        return new ManualLateChargeResultVm
        {
            Success = added > 0,
            AddedCount = added,
            Message = added > 0
                ? $"Added {added} late charge row(s) to the statement.{(emailAttempted ? " Sent the late payment letter email." : string.Empty)}"
                : "No late charge rows were added."
        };
    }


    private async Task SendManualLatePaymentNoticeAsync(
        string tenantName,
        string tenantEmail,
        DateTime chargeDate,
        decimal interestAmount,
        decimal letterAmount,
        decimal currentBalance,
        string notes)
    {
        if (string.IsNullOrWhiteSpace(tenantEmail))
        {
            return;
        }

        var subject = $"Late rent - demand for payment - {chargeDate:dd MMMM yyyy}";
        var body = BuildManualLatePaymentNoticeBody(tenantName, chargeDate, interestAmount, letterAmount, currentBalance, notes);

        try
        {
            await _emailService.SendEmailAsync(tenantEmail.Trim(), subject, body);
        }
        catch
        {
            // Manual late-charge saving must not fail because the late-payment notice email could not be sent.
        }
    }

    private static string BuildManualLatePaymentNoticeBody(string tenantName, DateTime chargeDate, decimal interestAmount, decimal letterAmount, decimal currentBalance, string notes)
    {
        var interestLine = interestAmount > 0
            ? $"Interest added: {FormatMoney(interestAmount)}\n"
            : string.Empty;
        var letterLine = letterAmount > 0
            ? $"Late payment letter: {FormatMoney(letterAmount)}\n"
            : string.Empty;
        var notesLine = string.IsNullOrWhiteSpace(notes)
            ? string.Empty
            : $"Description: {notes.Trim()}\n";

        return $"Dear {tenantName}\n\n" +
               $"Late rent - demand for payment\n\n" +
               $"Your rent has not been received as of {chargeDate:dd MMMM yyyy}. As a result and according to our lease agreement, a late charge has been added to your total balance.\n\n" +
               notesLine +
               interestLine +
               letterLine +
               $"Total late charges added: {FormatMoney(interestAmount + letterAmount)}\n\n" +
               $"Your current balance is {FormatMoney(currentBalance)}. THIS ENTIRE BALANCE MUST BE PAID IMMEDIATELY. This is a serious matter and your urgent attention is required. Failure to act promptly may lead to eviction proceedings. If such is sought you may be liable / responsible for additional charges, such as, but not limited to attorney fees and your credit rating could be affected. Please contact me as soon as you receive this notice.\n\n" +
               $"Thank you in advance for your prompt attention to this matter. Feel free to contact me with any questions or concerns.";
    }

    private async Task<SavePaymentsResultVm> SavePaymentsForLeaseAsync(int leaseId, List<PaymentCandidateVm> payments, string notes, string defaultNotes)
    {
        var cleanedPayments = payments
            .Where(x => x.Amount > 0)
            .GroupBy(x => new { Date = x.PaidOn.Date, x.Amount, Description = x.Description.Trim() })
            .Select(g => g.First())
            .ToList();

        if (cleanedPayments.Count == 0)
        {
            return new SavePaymentsResultVm
            {
                Success = false,
                Message = "No valid payment items to save."
            };
        }

        var toInsert = new List<PaymentInsertDataModel>();
        var skippedDuplicates = 0;

        foreach (var payment in cleanedPayments)
        {
            var exists = await _dataAccess.PaymentExistsAsync(leaseId, payment.PaidOn, payment.Amount);
            if (exists)
            {
                skippedDuplicates++;
                continue;
            }

            toInsert.Add(new PaymentInsertDataModel
            {
                PaidOn = payment.PaidOn.Date,
                Amount = payment.Amount,
                Reference = payment.Description,
                Notes = string.IsNullOrWhiteSpace(notes) ? defaultNotes : notes
            });
        }

        var inserted = await _dataAccess.InsertPaymentsAsync(leaseId, toInsert);
        var lateChargeCandidates = toInsert
            .Where(x => x.PaidOn.Day > 4)
            .ToList();
        var lateCharges = inserted > 0 && lateChargeCandidates.Count > 0
            ? await _dataAccess.ApplyLatePaymentChargesAsync(leaseId, lateChargeCandidates)
            : [];

        foreach (var charge in lateCharges)
        {
            await SendLatePaymentNoticeAsync(charge);
        }

        var savedPayments = toInsert
            .Select(x => new PaymentCandidateVm
            {
                PaidOn = x.PaidOn,
                Amount = x.Amount,
                Description = x.Reference
            })
            .ToList();

        return new SavePaymentsResultVm
        {
            Success = inserted > 0,
            AddedCount = inserted,
            SkippedDuplicates = skippedDuplicates,
            SavedPayments = savedPayments,
            Message = inserted > 0
                ? $"Saved {inserted} payment(s). Skipped {skippedDuplicates} duplicate(s). Added late interest for {lateCharges.Count} late payment(s)."
                : $"No new payments saved. Skipped {skippedDuplicates} duplicate(s)."
        };
    }

    private async Task SendLatePaymentNoticeAsync(LatePaymentChargeDataModel charge)
    {
        if (string.IsNullOrWhiteSpace(charge.TenantEmail))
        {
            return;
        }

        var addedTotal = charge.InterestAmount + charge.LetterAmount;
        var subject = $"Late rent - demand for payment - {charge.PaidOn:dd MMMM yyyy}";
        var body = BuildLatePaymentNoticeBody(charge, addedTotal);

        try
        {
            await _emailService.SendEmailAsync(charge.TenantEmail.Trim(), subject, body);
        }
        catch
        {
            // Payment saving must not fail because the late-payment notice email could not be sent.
        }
    }

    private static string BuildLatePaymentNoticeBody(LatePaymentChargeDataModel charge, decimal addedTotal)
    {
        var letterLine = charge.LetterAmount > 0
            ? $"\nLate payment letter: {FormatMoney(charge.LetterAmount)}"
            : string.Empty;

        return $"Dear {charge.TenantName}\n\n" +
               $"Late rent - demand for payment\n\n" +
               $"Your payment was received after the 4th of the month. As a result and according to our lease agreement, a late charge has been added to your total balance.\n\n" +
               $"Interest calculation: {charge.InterestDescription}\n" +
               $"Interest added: {FormatMoney(charge.InterestAmount)}{letterLine}\n" +
               $"Total late charges added: {FormatMoney(addedTotal)}\n\n" +
               $"Your current balance is {FormatMoney(charge.CurrentBalance)}. THIS ENTIRE BALANCE MUST BE PAID IMMEDIATELY. This is a serious matter and your urgent attention is required. Failure to act promptly may lead to eviction proceedings. If such is sought you may be liable / responsible for additional charges, such as, but not limited to attorney fees and your credit rating could be affected. Please contact me as soon as you receive this notice.\n\n" +
               $"This is also a friendly reminder that your rent has not been received on time and is due. If this was an oversight, please send your payment immediately in order to avoid further late charges. Remember that paying your rent on time is of great importance, and the rent must be received by me on the due date in order to be considered on time.\n\n" +
               $"Thank you in advance for your prompt attention to this matter. Feel free to contact me with any questions or concerns.";
    }

    public async Task<PaymentPdfParseResultVm> ParsePaymentPdfAsync(IFormFile? file, string? descriptionContains)
    {
        if (file is null || file.Length == 0)
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Please choose a PDF file." };
        }

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Only PDF files are supported." };
        }

        await using var stream = file.OpenReadStream();
        var text = ExtractPdfText(stream);

        if (string.IsNullOrWhiteSpace(text))
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Could not read text from the PDF." };
        }

        var filter = string.IsNullOrWhiteSpace(descriptionContains) ? "Betaling Van Heino Huur" : descriptionContains.Trim();

        if (filter.Length < 3)
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Search text must be at least 3 characters." };
        }

        var payments = ParsePaymentRows(text, filter);

        return new PaymentPdfParseResultVm
        {
            Success = true,
            Payments = payments,
            RawTextPreview = text.Length > 4000 ? text[..4000] : text
        };
    }

    public async Task<PaymentPdfParseResultVm> ParseAllRentersPaymentPdfAsync(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Please choose a PDF file." };
        }

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Only PDF files are supported." };
        }

        await using var stream = file.OpenReadStream();
        var text = ExtractPdfText(stream);

        if (string.IsNullOrWhiteSpace(text))
        {
            return new PaymentPdfParseResultVm { Success = false, ErrorMessage = "Could not read text from the PDF." };
        }

        var renters = await _dataAccess.LoadActiveLeasesForPaymentMatchingAsync(DateTime.UtcNow.Date);
        var matches = BuildRenterPaymentMatches(text, renters);

        return new PaymentPdfParseResultVm
        {
            Success = true,
            RenterMatches = matches,
            RawTextPreview = text.Length > 4000 ? text[..4000] : text
        };
    }


    public async Task<ServicePdfParseResultVm> ParseServicePdfAsync(IFormFile? file, int propertyId, string? password = null)
    {
        if (file is null || file.Length == 0)
        {
            return new ServicePdfParseResultVm { Success = false, ErrorMessage = "Please choose a PDF file." };
        }

        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new ServicePdfParseResultVm { Success = false, ErrorMessage = "Only PDF files are supported." };
        }

        await using var stream = file.OpenReadStream();
        string text;
        try
        {
            text = ExtractPdfText(stream, password);
        }
        catch (Exception ex) when (IsPdfPasswordFailure(ex))
        {
            var message = string.IsNullOrWhiteSpace(password)
                ? "This PDF is password protected. Enter the PDF password and try again."
                : "Could not open the PDF with that password. Check the password and try again.";

            return new ServicePdfParseResultVm { Success = false, ErrorMessage = message };
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return new ServicePdfParseResultVm { Success = false, ErrorMessage = "Could not read text from the PDF." };
        }

        var profile = await GetServicePdfProfileAsync(propertyId);
        var electricity = ParseElectricity(text, profile.ElectricitySearchTerms);
        var water = ParseWater(text, profile.WaterSearchTerms);
        var sewerage = ParseSewerage(text, profile.SewerageSearchTerms);
        var refuse = ParseRefuse(text, profile.RefuseSearchTerms);

        var result = new ServicePdfParseResultVm
        {
            Success = true,
            Electricity = electricity,
            Water = water,
            Sewerage = sewerage,
            Refuse = refuse,
            Profile = profile,
            RawTextPreview = text.Length > 4000 ? text[..4000] : text
        };

        PopulateTaxParseValues(result, text, profile);
        var previousAmounts = await _dataAccess.LoadLatestServiceAmountsAsync(propertyId);
        AddServiceReview(result, "electricityAmount", "Electricity", electricity.LeviedAmount, previousAmounts, text,
            FindMatchedSearchTerm(text, "Electricity", profile.ElectricitySearchTerms));
        AddServiceReview(result, "waterAmount", "Water", water.LeviedAmount, previousAmounts, text,
            FindMatchedSearchTerm(text, "Water", profile.WaterSearchTerms));
        var sewerageLabel = FindMatchedSearchTerm(text, "ADD.SEWERAGE", profile.SewerageSearchTerms);
        AddServiceReview(result, "sewerageAmount", "Sewerage", sewerage.AmountInclVat, previousAmounts, text, sewerageLabel, "Sanitation",
            $"Selected the amount excluding VAT from the '{sewerageLabel}' row. Basic sewerage and the account closing balance were excluded.");
        AddServiceReview(result, "refuseAmount", "Refuse", refuse.AmountInclVat, previousAmounts, text,
            FindMatchedSearchTerm(text, "Refuse", profile.RefuseSearchTerms));
        return result;
    }

    public async Task<ServicePdfProfileVm> GetServicePdfProfileAsync(int propertyId)
    {
        var terms = await _dataAccess.LoadServicePdfSearchTermsAsync(propertyId);
        return new ServicePdfProfileVm
        {
            PropertyId = propertyId,
            ElectricitySearchTerms = terms.GetValueOrDefault("electricity", string.Empty),
            WaterSearchTerms = terms.GetValueOrDefault("water", string.Empty),
            SewerageSearchTerms = terms.GetValueOrDefault("sewerage", string.Empty),
            RefuseSearchTerms = terms.GetValueOrDefault("refuse", string.Empty),
            TaxSearchTerms = TaxPdfProfileKeys.ToDictionary(key => key, key => terms.GetValueOrDefault(key, string.Empty))
        };
    }

    public async Task<ServicePdfProfileVm> SaveServicePdfProfileAsync(ServicePdfProfileVm profile)
    {
        var suppliedTaxTerms = profile.TaxSearchTerms ?? [];
        var normalized = new ServicePdfProfileVm
        {
            PropertyId = profile.PropertyId,
            ElectricitySearchTerms = NormalizeSearchTerms(profile.ElectricitySearchTerms),
            WaterSearchTerms = NormalizeSearchTerms(profile.WaterSearchTerms),
            SewerageSearchTerms = NormalizeSearchTerms(profile.SewerageSearchTerms),
            RefuseSearchTerms = NormalizeSearchTerms(profile.RefuseSearchTerms)
        };
        normalized.TaxSearchTerms = TaxPdfProfileKeys.ToDictionary(
            key => key,
            key => NormalizeSearchTerms(suppliedTaxTerms.GetValueOrDefault(key, string.Empty)));
        var valuesToSave = new Dictionary<string, string>
        {
            ["electricity"] = normalized.ElectricitySearchTerms,
            ["water"] = normalized.WaterSearchTerms,
            ["sewerage"] = normalized.SewerageSearchTerms,
            ["refuse"] = normalized.RefuseSearchTerms
        };
        foreach (var taxTerm in normalized.TaxSearchTerms) valuesToSave[taxTerm.Key] = taxTerm.Value;
        await _dataAccess.SaveServicePdfSearchTermsAsync(profile.PropertyId, valuesToSave);
        return normalized;
    }

    private static string NormalizeSearchTerms(string? value)
    {
        var result = new List<string>();
        var length = 0;
        foreach (var term in SplitSearchTerms(value).Take(10))
        {
            var addedLength = term.Length + (result.Count > 0 ? 1 : 0);
            if (length + addedLength > 500) break;
            result.Add(term);
            length += addedLength;
        }
        return string.Join("\n", result);
    }

    private static List<string> SplitSearchTerms(string? value) => (value ?? string.Empty)
        .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(term => term.Length is >= 2 and <= 80)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static string BuildSearchPattern(string defaultPattern, string? customTerms)
    {
        var escapedTerms = SplitSearchTerms(customTerms).Select(Regex.Escape);
        var alternatives = string.Join("|", new[] { defaultPattern }.Concat(escapedTerms).Select(term => $"(?:{term})"));
        return $"(?:{alternatives})";
    }

    private static string FindMatchedSearchTerm(string text, string defaultTerm, string? customTerms) =>
        SplitSearchTerms(customTerms).FirstOrDefault(term => text.Contains(term, StringComparison.OrdinalIgnoreCase)) ?? defaultTerm;

    private static string TaxSearchPattern(ServicePdfProfileVm profile, string key, string defaultPattern) =>
        BuildSearchPattern(defaultPattern, profile.TaxSearchTerms?.GetValueOrDefault(key, string.Empty));

    private static void AddServiceReview(ServicePdfParseResultVm result, string field, string label, decimal? amount,
        List<PreviousServiceAmountDataModel> previousAmounts, string text, string searchText, string? storedName = null,
        string calculationNote = "Selected one matching charge row; account totals and balances were excluded.")
    {
        if (!amount.HasValue) return;
        var previous = previousAmounts.FirstOrDefault(x => string.Equals(x.ServiceTypeName, storedName ?? label, StringComparison.OrdinalIgnoreCase))?.Amount;
        var unusual = IsUnusual(amount.Value, previous);
        var historyExplanation = previous.HasValue
            ? unusual
                ? $"This is outside 50% to 150% of this property's previous {label.ToLowerInvariant()} amount ({previous:N2})."
                : $"This is within 50% to 150% of this property's previous {label.ToLowerInvariant()} amount ({previous:N2})."
            : "No earlier amount exists for this property, so this first value needs a careful visual check.";
        result.Reviews.Add(new ServiceAmountReviewVm
        {
            Field = field,
            Label = label,
            Amount = amount.Value,
            PreviousAmount = previous,
            RequiresConfirmation = unusual,
            Explanation = $"{historyExplanation} {calculationNote}",
            SourceText = ExtractEvidence(text, searchText, amount.Value)
        });
    }

    private static List<string> FindUnusualServiceAmounts(List<ServiceChargeInsertDataModel> charges,
        List<PreviousServiceAmountDataModel> previousAmounts) => charges
        .Where(charge => IsUnusual(charge.Amount, previousAmounts.FirstOrDefault(x =>
            string.Equals(x.ServiceTypeName, charge.ServiceTypeName, StringComparison.OrdinalIgnoreCase))?.Amount))
        .Select(charge => $"{charge.ServiceTypeName} {charge.Amount:N2}")
        .ToList();

    private static bool IsUnusual(decimal amount, decimal? previous) =>
        !previous.HasValue || previous.Value <= 0 || amount < previous.Value * 0.5m || amount > previous.Value * 1.5m;

    private static string ExtractEvidence(string text, string label, decimal amount)
    {
        var labelIndex = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        var amountText = amount.ToString("0.00", CultureInfo.InvariantCulture);
        var amountIndex = text.IndexOf(amountText, Math.Max(0, labelIndex), StringComparison.OrdinalIgnoreCase);
        var center = amountIndex >= 0 ? amountIndex : labelIndex;
        if (center < 0) return $"The parser selected {label} amount {amount:N2}; the matching source row was not isolated.";
        var start = Math.Max(0, center - 100);
        var length = Math.Min(text.Length - start, 240);
        return Regex.Replace(text.Substring(start, length), @"\s+", " ").Trim();
    }


    private static void AddCharge(List<ServiceChargeInsertDataModel> charges, string serviceType, decimal? amount, DateTime billingPeriod, string notes)
    {
        if (!amount.HasValue || amount.Value <= 0)
        {
            return;
        }

        charges.Add(new ServiceChargeInsertDataModel
        {
            ServiceTypeName = serviceType,
            Amount = amount.Value,
            BillingPeriod = new DateTime(billingPeriod.Year, billingPeriod.Month, 1),
            Notes = string.IsNullOrWhiteSpace(notes) ? "Captured from dashboard" : notes
        });
    }


    private static void AddTaxEntries(List<PropertyTaxEntryInsertDataModel> entries, int propertyId, DateTime entryDate, SaveServicesRequestVm request, string notes)
    {
        AddTaxExpense(entries, propertyId, entryDate, "Basic electricity", request.BasicElectricityAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Basic water", request.BasicWaterAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Basic sewerage", request.BasicSewerageAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Property Rates Residential", request.PropertyRatesResidentialAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "PROPERTY RATES REBATE", request.PropertyRatesRebate1Amount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "PROPERTY RATES REBATE", request.PropertyRatesRebate2Amount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Property Rates Residential REBATE", request.PropertyRatesResidentialRebateAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Levy", request.LevyAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, @"CSOS", request.CsosAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "HOA", request.HoaAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Levy Security Levy", request.LevySecurityAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Communal electricity", request.CommunalElectricityAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Communal water", request.CommunalWaterAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Electricity demand charge", request.ElectricityDemandChargeAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Electricity surcharge", request.ElectricitySurchargeAmount, notes);
        AddTaxExpense(entries, propertyId, entryDate, "Electricity basic charge", request.ElectricityBasicChargeAmount, notes);
    }

    private static void PopulateTaxParseValues(ServicePdfParseResultVm result, string text, ServicePdfProfileVm profile)
    {
        var basicElectricity = ParseTaxCharge(text, TaxSearchPattern(profile, "basic_electricity", "BASIC\\s+ELECTRICITY|BASIC\\s+ELEC"));
        var basicWater = ParseTaxCharge(text, TaxSearchPattern(profile, "basic_water", "BASIC\\s+WATER|WATER\\s+BASIC|WATER\\s+BASIC\\s+CHARGE"));
        var basicSewerage = ParseTaxCharge(text, TaxSearchPattern(profile, "basic_sewerage", "BAS\\.?\\s*SEWERAGE|BASIC\\s+SEWERAGE|SEWERAGE\\s+BASIC"));
        var propertyRatesResidentialRows = ParseTaxChargeValues(text, TaxSearchPattern(profile, "property_rates_residential", "Property\\s+Rates\\s+Residential(?!\\s+REBATE)"));
        var propertyRatesRebates = ParseTaxChargeValues(text, TaxSearchPattern(profile, "property_rates_rebate", "PROPERTY\\s+RATES\\s+REBATE"));
        var propertyRatesResidentialRebateRows = ParseTaxChargeValues(text, TaxSearchPattern(profile, "property_rates_residential_rebate", "Property\\s+Rates\\s+Residential\\s+REBATE"));

        result.BasicElectricityAmount = basicElectricity.Amount;
        result.BasicWaterAmount = basicWater.Amount;
        result.BasicSewerageAmount = basicSewerage.Amount;
        result.PropertyRatesResidentialAmount = GetTaxValueOrNull(propertyRatesResidentialRows, 0);
        result.PropertyRatesRebate1Amount = GetTaxValueOrNull(propertyRatesRebates, 0);
        result.PropertyRatesRebate2Amount = GetTaxValueOrNull(propertyRatesRebates, 1);
        result.PropertyRatesResidentialRebateAmount = GetTaxValueOrNull(propertyRatesResidentialRebateRows, 0);
        SetBodyCorporateTaxValues(result, text, profile);
    }

    private static void SetBodyCorporateTaxValues(ServicePdfParseResultVm result, string text, ServicePdfProfileVm profile)
    {
        decimal? Parse(string key, string pattern, string? exclude = null)
        {
            var searchPattern = TaxSearchPattern(profile, key, pattern);
            return ParseBodyCorporateLineAmount(text, searchPattern, exclude)
                ?? GetTaxValueOrNull(ParseTaxChargeValues(text, searchPattern), 0);
        }

        result.LevyAmount = Parse("levy", @"\bLevies\b|\bLevy\b", @"CSOS|HOA|Security");
        result.CsosAmount = Parse("csos", "CSOS");
        result.HoaAmount = Parse("hoa", @"\bHOA\b|HOME\s+OWNERS");
        result.LevySecurityAmount = Parse("security_levy", @"LEVY\s+SECURITY\s+LEVY|SECURITY\s+LEVY");
        result.CommunalElectricityAmount = Parse("communal_electricity", @"COMMUNAL\s+ELECTRICITY");
        result.CommunalWaterAmount = Parse("communal_water", @"COMMUNAL\s+WATER");
        result.ElectricityDemandChargeAmount = Parse("electricity_demand_charge", @"ELECTRICITY\s+DEMAND\s+CHARGE|DEMAND\s+CHARGE");
        result.ElectricitySurchargeAmount = Parse("electricity_surcharge", @"ELECTRICITY\s+SURCHARGE|SURCHARGE");
        result.ElectricityBasicChargeAmount = Parse("electricity_basic_charge", @"ELECTRICITY\s+BASIC\s+CHARGE|BASIC\s+ELECTRICITY\s+CHARGE");
    }

    private static void AddTaxExpense(List<PropertyTaxEntryInsertDataModel> entries, int propertyId, DateTime entryDate, string description, decimal? amount, string notes)
    {
        if (!amount.HasValue || amount.Value <= 0)
        {
            return;
        }

        var entryDescription = string.IsNullOrWhiteSpace(notes)
            ? description
            : $"{description} - {notes}";

        entries.Add(new PropertyTaxEntryInsertDataModel
        {
            PropertyId = propertyId,
            EntryDate = entryDate.Date,
            Description = entryDescription,
            Amount = -Math.Abs(amount.Value)
        });
    }


    private static string ExtractPdfText(Stream stream, string? password = null)
    {
        var builder = new StringBuilder();
        var options = string.IsNullOrWhiteSpace(password)
            ? null
            : new ParsingOptions { Password = password.Trim() };
        using var document = options is null
            ? PdfDocument.Open(stream)
            : PdfDocument.Open(stream, options);

        foreach (var page in document.GetPages())
        {
            builder.AppendLine(page.Text);
        }

        return builder.ToString();
    }

    private static bool IsPdfPasswordFailure(Exception ex)
    {
        var message = ex.Message ?? string.Empty;
        return message.Contains("password", StringComparison.OrdinalIgnoreCase)
            || message.Contains("encrypt", StringComparison.OrdinalIgnoreCase)
            || message.Contains("decrypt", StringComparison.OrdinalIgnoreCase);
    }

    private static ElectricityParseVm ParseElectricity(string text, string? customTerms = null)
    {
        var meter = ParseMeterReadingByType(text, BuildSearchPattern("ELECTRICITY", customTerms));

        return new ElectricityParseVm
        {
            OldReading = meter.OldReading,
            NewReading = meter.NewReading,
            LeviedAmount = meter.LeviedAmount
        };
    }

    private static WaterParseVm ParseWater(string text, string? customTerms = null)
    {
        var meter = ParseMeterReadingByType(text, BuildSearchPattern("WATER", customTerms));

        return new WaterParseVm
        {
            OldReading = meter.OldReading,
            NewReading = meter.NewReading,
            LeviedAmount = meter.LeviedAmount
        };
    }


    private static RefuseParseVm ParseRefuse(string text, string? customTerms = null)
    {
        var refuse = ParseAccountChargeByKeyword(text, BuildSearchPattern("REFUSE", customTerms));

        return new RefuseParseVm
        {
            Date = refuse.Date,
            Code = refuse.Code,
            AmountInclVat = refuse.Amount
        };
    }

    private static SewerageParseVm ParseSewerage(string text, string? customTerms = null)
    {
        var sewerage = ParseAdditionalSewerageCharge(text, BuildSearchPattern(@"ADD\.?\s*SEWERAGE(?:\s+RESIDENTIAL)?", customTerms));

        return new SewerageParseVm
        {
            Date = sewerage.Date,
            Code = sewerage.Code,
            AmountInclVat = sewerage.Amount
        };
    }

    private static AccountChargeResult ParseAdditionalSewerageCharge(string text, string labelPattern)
    {
        var accountSection = GetSection(text, "ACCOUNT DETAILS", "120+ DAYS");
        var row = Regex.Match(accountSection,
            $@"(?is)(\d{{2}}[\-/]\d{{2}}[\-/]\d{{4}})(\d{{4,8}})(?:{labelPattern})\s*" +
            @"-?\d+\.\d{3}\s*-?[\d,]+\.\d{8}\s*(-?[\d,]+\.\d{2})\s*(-?[\d,]+\.\d{2})\s*(-?[\d,]+\.\d{2})");

        if (row.Success)
        {
            return new AccountChargeResult
            {
                Date = row.Groups[1].Value,
                Code = row.Groups[2].Value,
                // Tenant sewerage is the charge before municipal VAT, not BASIC sewerage or TOTAL DUE.
                Amount = TryParseDecimal(row.Groups[3].Value)
            };
        }

        // Keep support for labelled layouts, but never sum repeated keywords or nearby account totals.
        var labelled = Regex.Match(accountSection,
            $@"(?is)(?:{labelPattern})[\s\S]{{0,160}}?AMOUNT\s+EXCL(?:UDING)?\s+VAT\s*[:\-]?\s*R?\s*(-?[\d,]+\.\d{{2}})");
        return new AccountChargeResult
        {
            Amount = labelled.Success ? TryParseDecimal(labelled.Groups[1].Value) : null
        };
    }

    private sealed class MeterReadResult
    {
        public decimal? OldReading { get; set; }
        public decimal? NewReading { get; set; }
        public decimal? LeviedAmount { get; set; }
    }

    private sealed class AccountChargeResult
    {
        public string Date { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public decimal? Amount { get; set; }
    }

    private static MeterReadResult ParseMeterReadingByType(string text, string meterType)
    {
        var result = new MeterReadResult();
        var meterSection = GetSection(text, "METER READINGS", "ACCOUNT DETAILS");

        var rowMatches = Regex.Matches(
            meterSection,
            $@"(?is){meterType}\s*(\d+\.\d{{3}})\s*(\d+\.\d{{3}})\s*[A-Z]?\s*(\d*\.\d{{3}})\s*([\d,]+\.\d{{2}})");

        if (rowMatches.Count > 0)
        {
            var selected = rowMatches
                .Cast<Match>()
                .FirstOrDefault(m => (TryParseDecimal(m.Groups[3].Value) ?? 0m) > 0)
                ?? rowMatches[0];

            result.OldReading = TryParseDecimal(selected.Groups[1].Value);
            result.NewReading = TryParseDecimal(selected.Groups[2].Value);
            result.LeviedAmount = TryParseDecimal(selected.Groups[4].Value);
            return result;
        }

        var invoiceLineMatches = Regex.Matches(
            text,
            $@"(?is)\b{meterType}\b[\s\S]{{0,180}}?Previous\s*:\s*(\d+(?:\.\d+)?)\s*,\s*Current\s*:\s*(\d+(?:\.\d+)?)[\s\S]{{0,80}}?Usage\s*:\s*([0-9][0-9\s,.]{{0,50}})");

        foreach (var invoiceLineMatch in invoiceLineMatches.Cast<Match>())
        {
            var oldReading = TryParseDecimal(invoiceLineMatch.Groups[1].Value);
            var newReading = TryParseDecimal(invoiceLineMatch.Groups[2].Value);
            var amount = TryParseInvoiceMeterAmount(invoiceLineMatch.Groups[3].Value, oldReading, newReading);

            if (amount.HasValue)
            {
                // Statements are ordered oldest to newest; retain the latest complete meter line.
                result.OldReading = oldReading;
                result.NewReading = newReading;
                result.LeviedAmount = amount;
            }
        }

        if (result.OldReading.HasValue)
        {
            return result;
        }

        var oldMatch = Regex.Match(text, $@"(?i){meterType}[\s\S]{{0,120}}?old\s*read(?:ing)?\s*[:\-]?\s*(\d+(?:\.\d+)?)");
        var newMatch = Regex.Match(text, $@"(?i){meterType}[\s\S]{{0,120}}?new\s*read(?:ing)?\s*[:\-]?\s*(\d+(?:\.\d+)?)");
        var leviedMatch = Regex.Match(text, $@"(?i){meterType}[\s\S]{{0,200}}?(levied\s*amount|amount\s*incl\s*vat|amount)\s*[:\-]?\s*(?:R)?\s*([\d,]+(?:\.\d{{1,2}})?)");

        result.OldReading = TryParseDecimal(oldMatch.Groups[1].Value);
        result.NewReading = TryParseDecimal(newMatch.Groups[1].Value);
        result.LeviedAmount = TryParseDecimal(leviedMatch.Groups[2].Value);

        return result;
    }

    private static decimal? TryParseInvoiceMeterAmount(string usageAndAmountText, decimal? oldReading, decimal? newReading)
    {
        var compactText = Regex.Replace(usageAndAmountText, @"[\s,]", string.Empty);
        if (oldReading.HasValue && newReading.HasValue)
        {
            var expectedUsage = newReading.Value - oldReading.Value;
            var expectedUsageText = expectedUsage.ToString("0.###", CultureInfo.InvariantCulture);
            if (compactText.StartsWith(expectedUsageText, StringComparison.OrdinalIgnoreCase))
            {
                compactText = compactText[expectedUsageText.Length..];
            }
        }

        var amountMatch = Regex.Match(compactText, @"^(\d+\.\d{2})");
        return TryParseDecimal(amountMatch.Groups[1].Value);
    }

    private static AccountChargeResult ParseAccountChargeByKeyword(string text, string keywordPattern)
    {
        var result = new AccountChargeResult();
        var accountSection = GetSection(text, "ACCOUNT DETAILS", string.Empty);
        var keywordMatches = Regex.Matches(accountSection, $@"(?i)({keywordPattern})");

        if (keywordMatches.Count > 0)
        {
            decimal total = 0m;

            foreach (Match keyword in keywordMatches)
            {
                var keywordIndex = keyword.Index;
                var backStart = Math.Max(0, keywordIndex - 60);
                var backWindow = accountSection.Substring(backStart, keywordIndex - backStart);
                var dateCodeMatches = Regex.Matches(backWindow, @"(\d{2}[\-/]\d{2}[\-/]\d{4})(\d{4,8})");
                var dateCode = dateCodeMatches.Count > 0 ? dateCodeMatches[^1] : null;

                if (string.IsNullOrWhiteSpace(result.Date) && dateCode is not null)
                {
                    result.Date = dateCode.Groups[1].Value;
                    result.Code = dateCode.Groups[2].Value;
                }

                var forward = accountSection.Substring(keywordIndex, Math.Min(260, accountSection.Length - keywordIndex));
                var nextDate = Regex.Match(forward[1..], @"\d{2}[\-/]\d{2}[\-/]\d{4}");
                var chunk = nextDate.Success ? forward[..(nextDate.Index + 1)] : forward;

                var decimalTokens = Regex.Matches(chunk, @"-?\d+(?:,\d{3})*(?:\.\d{2})")
                    .Cast<Match>()
                    .Select(m => TryParseDecimal(m.Value))
                    .Where(v => v.HasValue)
                    .Select(v => v!.Value)
                    .ToList();

                if (decimalTokens.Count > 0)
                {
                    total += decimalTokens[^1];
                }
            }

            if (total != 0m)
            {
                result.Amount = total;
                return result;
            }
        }

        var block = Regex.Match(text, $@"(?is)({keywordPattern})[\s\S]{{0,420}}").Value;
        if (!string.IsNullOrWhiteSpace(block))
        {
            var dateMatch = Regex.Match(block, @"\b(\d{4}[\-/]\d{2}[\-/]\d{2}|\d{2}[\-/]\d{2}[\-/]\d{4})\b");
            var codeMatch = Regex.Match(block, @"(?i)code\s*[:\-]?\s*([A-Za-z0-9\-]+)");
            var amountMatch = Regex.Match(block, @"(?i)(amount\s*incl\s*vat|incl\s*vat|amount)\s*[:\-]?\s*(?:R)?\s*([\d,]+(?:\.\d{1,2})?)");

            result.Date = dateMatch.Groups[1].Value;
            result.Code = codeMatch.Groups[1].Value;
            result.Amount = TryParseDecimal(amountMatch.Groups[2].Value);
        }

        return result;
    }


    private static AccountChargeResult ParseTaxCharge(string text, string keywordPattern)
    {
        var accountRowsResult = ParseTaxChargeFromAccountRows(text, keywordPattern);
        return accountRowsResult.Amount.HasValue
            ? accountRowsResult
            : ParseAccountChargeByKeyword(text, keywordPattern);
    }



    private static decimal? ParseBodyCorporateLineAmount(string text, string labelPattern, string? excludePattern = null)
    {
        var labelMatches = Regex.Matches(text, labelPattern, RegexOptions.IgnoreCase);
        foreach (Match labelMatch in labelMatches.Cast<Match>())
        {
            var lineEndMatch = Regex.Match(text[labelMatch.Index..], @"(?=\d{4}-\d{2}-\d{2}(?:Invoice|Journal|STANDARD|Balance)|120\+ days|BANKING DETAILS|Total Due)", RegexOptions.IgnoreCase);
            var maxLength = lineEndMatch.Success && lineEndMatch.Index > 0
                ? lineEndMatch.Index
                : Math.Min(180, text.Length - labelMatch.Index);
            var line = text.Substring(labelMatch.Index, maxLength);

            if (!string.IsNullOrWhiteSpace(excludePattern) && Regex.IsMatch(line, excludePattern, RegexOptions.IgnoreCase))
            {
                continue;
            }

            line = Regex.Replace(line, @"\b(January|February|March|April|May|June|July|August|September|October|November|December)\s+20\d{2}", string.Empty, RegexOptions.IgnoreCase);
            var amountMatch = Regex.Match(line, @"\d+(?:\.\d{2})");
            var amount = TryParseDecimal(amountMatch.Value);
            if (amount.HasValue)
            {
                return amount.Value;
            }
        }

        return null;
    }

    private static decimal? GetTaxValueOrNull(List<decimal> values, int index)
    {
        return index >= 0 && index < values.Count ? values[index] : null;
    }

    private static List<decimal> ParseTaxChargeValues(string text, string keywordPattern)
    {
        return ParseTaxChargeRows(text, keywordPattern)
            .Select(row => ParseLastStatementMoneyValue(row.Row))
            .Where(amount => amount.HasValue)
            .Select(amount => Math.Abs(amount!.Value))
            .ToList();
    }

    private static AccountChargeResult ParseTaxChargeFromAccountRows(string text, string keywordPattern)
    {
        var result = new AccountChargeResult();
        var accountSection = GetSection(text, "ACCOUNT DETAILS", "120+ DAYS");
        if (string.IsNullOrWhiteSpace(accountSection))
        {
            return result;
        }

        decimal total = 0m;

        foreach (var row in ParseTaxChargeRows(text, keywordPattern))
        {
            var amount = ParseLastStatementMoneyValue(row.Row);
            if (!amount.HasValue)
            {
                continue;
            }

            total += amount.Value;

            if (string.IsNullOrWhiteSpace(result.Date))
            {
                result.Date = row.Date;
                result.Code = row.Code;
            }
        }

        if (total != 0m)
        {
            result.Amount = total;
        }

        return result;
    }


    private static List<(string Row, string Date, string Code)> ParseTaxChargeRows(string text, string keywordPattern)
    {
        var accountSection = GetSection(text, "ACCOUNT DETAILS", "120+ DAYS");
        if (string.IsNullOrWhiteSpace(accountSection))
        {
            return [];
        }

        var rowStarts = Regex.Matches(accountSection, @"\d{2}[\-/]\d{2}[\-/]\d{4}\d{4,8}")
            .Cast<Match>()
            .ToList();

        var rows = new List<(string Row, string Date, string Code)>();

        for (var index = 0; index < rowStarts.Count; index++)
        {
            var rowStart = rowStarts[index];
            var nextStart = index + 1 < rowStarts.Count ? rowStarts[index + 1].Index : accountSection.Length;
            var row = accountSection[rowStart.Index..nextStart];

            if (Regex.IsMatch(row, keywordPattern, RegexOptions.IgnoreCase))
            {
                rows.Add((row, rowStart.Value[..10], rowStart.Value[10..]));
            }
        }

        return rows;
    }

    private static decimal? ParseLastStatementMoneyValue(string row)
    {
        var matches = Regex.Matches(row, @"\d+(?:,\d{3})*(?:\.\d{2})-?")
            .Cast<Match>()
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        var token = matches[^1].Value;
        var isNegative = token.EndsWith("-", StringComparison.Ordinal);
        var amount = TryParseDecimal(isNegative ? token[..^1] : token);

        if (!amount.HasValue)
        {
            return null;
        }

        return isNegative ? -amount.Value : amount.Value;
    }




    private static List<RenterPaymentMatchVm> BuildRenterPaymentMatches(string text, List<ActiveLeasePaymentMatchDataModel> renters)
    {
        var matches = new List<RenterPaymentMatchVm>();

        foreach (var renter in renters)
        {
            var reference = renter.PaymentReference?.Trim() ?? string.Empty;
            var payments = reference.Length >= 3 ? ParsePaymentRows(text, reference) : new List<PaymentCandidateVm>();
            var paidTotal = payments.Sum(x => x.Amount);
            var expectedAmount = renter.ExpectedMonthlyTotal;
            var rentAmount = renter.LatestRent;
            var warning = string.Empty;

            if (string.IsNullOrWhiteSpace(reference))
            {
                warning = "No payment reference saved for this renter.";
            }
            else if (payments.Count == 0)
            {
                warning = "No payment found in the bank PDF for this renter.";
            }
            else if (rentAmount.HasValue && paidTotal < rentAmount.Value)
            {
                warning = $"Paid {FormatMoney(paidTotal)}, which is less than rent {FormatMoney(rentAmount.Value)}.";
            }
            else if (expectedAmount.HasValue && paidTotal < expectedAmount.Value)
            {
                warning = $"Paid rent but not all services: paid {FormatMoney(paidTotal)}, expected rent plus services {FormatMoney(expectedAmount.Value)}.";
            }

            matches.Add(new RenterPaymentMatchVm
            {
                PropertyId = renter.PropertyId,
                PropertyName = renter.PropertyName,
                LeaseId = renter.LeaseId,
                TenantId = renter.TenantId,
                TenantName = renter.TenantName,
                PaymentReference = reference,
                ExpectedAmount = expectedAmount,
                PaidTotal = paidTotal,
                HasPayment = payments.Count > 0,
                IsShortPaid = expectedAmount.HasValue && paidTotal > 0 && paidTotal < expectedAmount.Value,
                Warning = warning,
                Payments = payments
            });
        }

        return matches;
    }


    private static List<PaymentCandidateVm> ParsePaymentRows(string text, string descriptionFilter)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var statementYear = InferStatementYear(text);
        var descriptionPattern = BuildLooseDescriptionPattern(descriptionFilter);
        var descriptionMatches = Regex.Matches(text, descriptionPattern, RegexOptions.IgnoreCase);

        var results = new List<PaymentCandidateVm>();

        foreach (Match descriptionMatch in descriptionMatches)
        {
            var backStart = Math.Max(0, descriptionMatch.Index - 120);
            var backWindow = text.Substring(backStart, descriptionMatch.Index - backStart);

            var forwardStart = descriptionMatch.Index + descriptionMatch.Length;
            var forwardWindowLength = Math.Min(140, Math.Max(0, text.Length - forwardStart));
            var forwardWindow = forwardWindowLength > 0 ? text.Substring(forwardStart, forwardWindowLength) : string.Empty;

            var dateMatches = Regex.Matches(backWindow, @"(?i)(?<!\d)(\d{1,2})\s*(Jan|Feb|Mar|Apr|May|Mei|Jun|Jul|Aug|Sep|Oct|Okt|Nov|Dec|Des)");
            if (dateMatches.Count == 0)
            {
                continue;
            }

            var dateToken = dateMatches[^1].Value;
            if (!TryParseStatementDate(dateToken, statementYear, out var paidOn))
            {
                continue;
            }

            var amountMatch = Regex.Match(forwardWindow, @"(-?\d{1,3}(?:,\d{3})*(?:\.\d{2})|-?\d+(?:\.\d{2}))\s*(?:Kt|CT|Dt|Cr|Dr)?");
            if (!amountMatch.Success)
            {
                continue;
            }

            var amount = ParsePaymentAmount(forwardWindow, amountMatch);
            if (!amount.HasValue || amount.Value <= 0)
            {
                continue;
            }

            results.Add(new PaymentCandidateVm
            {
                PaidOn = paidOn.Date,
                Amount = amount.Value,
                Description = descriptionFilter
            });
        }

        return results
            .GroupBy(x => new { Date = x.PaidOn.Date, x.Amount })
            .Select(g => g.First())
            .OrderBy(x => x.PaidOn)
            .ThenBy(x => x.Amount)
            .ToList();
    }


    private static decimal? ParsePaymentAmount(string forwardWindow, Match amountMatch)
    {
        var amountText = amountMatch.Groups[1].Value;
        var amount = TryParseDecimal(amountText);
        if (!amount.HasValue)
        {
            return null;
        }

        if (ShouldTrimReferenceDigitBeforeAmount(forwardWindow, amountMatch, amount.Value, out var trimmedAmountText))
        {
            var trimmedAmount = TryParseDecimal(trimmedAmountText);
            if (trimmedAmount.HasValue)
            {
                return trimmedAmount;
            }
        }

        return amount;
    }

    private static bool ShouldTrimReferenceDigitBeforeAmount(string forwardWindow, Match amountMatch, decimal amount, out string trimmedAmountText)
    {
        trimmedAmountText = string.Empty;

        if (amountMatch.Index <= 0 || amount < 25000m)
        {
            return false;
        }

        var previousCharacter = forwardWindow[amountMatch.Index - 1];
        if (!char.IsLetterOrDigit(previousCharacter))
        {
            return false;
        }

        var value = amountMatch.Groups[1].Value;
        var commaIndex = value.IndexOf(',');
        if (commaIndex != 2)
        {
            return false;
        }

        trimmedAmountText = value[1..];
        return true;
    }

    private static string BuildLooseDescriptionPattern(string description)
    {
        var tokens = description
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Regex.Escape)
            .ToList();

        if (tokens.Count == 0)
        {
            return Regex.Escape(description);
        }

        return string.Join(@"\W*", tokens);
    }


    private static int InferStatementYear(string text)
    {
        var explicitYear = Regex.Match(text, @"(?is)Staatdatum\s*:\s*\d{1,2}\s+[A-Za-z]+\s+(20\d{2})");
        if (explicitYear.Success && int.TryParse(explicitYear.Groups[1].Value, out var stateYear))
        {
            return stateYear;
        }

        var periodYear = Regex.Match(text, @"(?is)Staat\s*Periode\s*:\s*\d{1,2}\s+[A-Za-z]+\s+(20\d{2})\s+tot\s+\d{1,2}\s+[A-Za-z]+\s+(20\d{2})");
        if (periodYear.Success)
        {
            var first = int.TryParse(periodYear.Groups[1].Value, out var y1) ? y1 : 0;
            var second = int.TryParse(periodYear.Groups[2].Value, out var y2) ? y2 : 0;

            if (first >= 2000 && first <= 2100)
            {
                return first;
            }

            if (second >= 2000 && second <= 2100)
            {
                return second;
            }
        }

        var years = Regex.Matches(text, @"(?<!\d)(20\d{2})(?![\d,.])")
            .Cast<Match>()
            .Select(x => int.TryParse(x.Groups[1].Value, out var value) ? value : 0)
            .Where(x => x >= 2000 && x <= 2100)
            .ToList();

        return years.Count > 0 ? years.Max() : DateTime.UtcNow.Year;
    }

    private static bool TryParseStatementDate(string dateToken, int year, out DateTime date)
    {
        var tokenMatch = Regex.Match(dateToken, @"(?i)^\s*(\d{1,2})\s*([A-Za-z]+)\s*$");
        if (tokenMatch.Success
            && int.TryParse(tokenMatch.Groups[1].Value, out var day)
            && TryParseStatementMonth(tokenMatch.Groups[2].Value, out var month))
        {
            date = new DateTime(year, month, day);
            return true;
        }

        var composed = $"{dateToken} {year}";

        return DateTime.TryParseExact(composed, "d MMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
               || DateTime.TryParseExact(composed, "dd MMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static bool TryParseStatementMonth(string monthToken, out int month)
    {
        month = monthToken.Trim().ToLowerInvariant() switch
        {
            "jan" => 1,
            "feb" => 2,
            "mar" => 3,
            "mrt" => 3,
            "apr" => 4,
            "may" => 5,
            "mei" => 5,
            "jun" => 6,
            "jul" => 7,
            "aug" => 8,
            "sep" => 9,
            "oct" => 10,
            "okt" => 10,
            "nov" => 11,
            "dec" => 12,
            "des" => 12,
            _ => 0
        };

        return month > 0;
    }


    private static string GetSection(string fullText, string startMarker, string endMarker)
    {
        if (string.IsNullOrWhiteSpace(fullText))
        {
            return string.Empty;
        }

        var startIndex = fullText.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (startIndex < 0)
        {
            return fullText;
        }

        var remaining = fullText[startIndex..];

        if (string.IsNullOrWhiteSpace(endMarker))
        {
            return remaining;
        }

        var endIndex = remaining.IndexOf(endMarker, startMarker.Length, StringComparison.OrdinalIgnoreCase);
        return endIndex > 0 ? remaining[..endIndex] : remaining;
    }

    private static decimal? TryParseDecimal(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var normalized = input.Replace(",", "").Trim();

        return decimal.TryParse(normalized, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
