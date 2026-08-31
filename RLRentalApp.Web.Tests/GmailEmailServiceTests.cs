using Microsoft.Extensions.Options;
using RLRentalApp.Web.Services;

namespace RLRentalApp.Web.Tests;

public class GmailEmailServiceTests
{
    [Fact]
    public async Task SendEmailAsync_IdentifiesInvalidFromEmailConfiguration()
    {
        var service = CreateService("not an email");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("tenant@example.com", "Subject", "Body"));

        Assert.Contains("GmailSmtp:FromEmail", exception.Message);
        Assert.Contains("one email address only", exception.Message);
    }

    [Fact]
    public async Task SendEmailAsync_IdentifiesInvalidRecipientEmail()
    {
        var service = CreateService("sender@example.com");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("tenant@example.com;other@example.com", "Subject", "Body"));

        Assert.Contains("recipient email address", exception.Message);
        Assert.Contains("one email address only", exception.Message);
    }

    private static GmailEmailService CreateService(string fromEmail)
    {
        return new GmailEmailService(Options.Create(new GmailSmtpOptions
        {
            Host = "smtp.gmail.com",
            Port = 587,
            EnableSsl = true,
            Username = "sender@example.com",
            AppPassword = "app-password",
            FromEmail = fromEmail,
            FromDisplayName = "Rental App"
        }));
    }
}
