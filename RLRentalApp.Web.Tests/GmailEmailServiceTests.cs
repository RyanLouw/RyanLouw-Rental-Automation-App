using Microsoft.Extensions.Options;
using RLRentalApp.Web.Services;

namespace RLRentalApp.Web.Tests;

public class GmailEmailServiceTests
{
    [Fact]
    public async Task SendEmailAsync_FallsBackToUsername_WhenFromEmailIsInvalid()
    {
        var service = CreateService("not an email");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("not a recipient", "Subject", "Body"));

        Assert.Contains("recipient email address", exception.Message);
    }

    [Fact]
    public async Task SendEmailAsync_IdentifiesInvalidSmtpUsername()
    {
        var service = CreateService("not an email", "also not an email");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("tenant@example.com", "Subject", "Body"));

        Assert.Contains("GmailSmtp:Username", exception.Message);
        Assert.Contains("one email address only", exception.Message);
        Assert.Contains("environment-variable overrides", exception.Message);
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

    [Fact]
    public async Task SendEmailAsync_AcceptsEmailConfigurationWrappedInQuotes()
    {
        var service = CreateService("\"sender@example.com\"", "'sender@example.com'");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("not a recipient", "Subject", "Body"));

        Assert.Contains("recipient email address", exception.Message);
    }

    private static GmailEmailService CreateService(string fromEmail, string username = "sender@example.com")
    {
        return new GmailEmailService(Options.Create(new GmailSmtpOptions
        {
            Host = "smtp.gmail.com",
            Port = 587,
            EnableSsl = true,
            Username = username,
            AppPassword = "app-password",
            FromEmail = fromEmail,
            FromDisplayName = "Rental App"
        }));
    }
}
