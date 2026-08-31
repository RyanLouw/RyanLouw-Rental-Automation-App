using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Mail;

namespace RLRentalApp.Web.Services;

public class GmailEmailService : IEmailService
{
    private readonly GmailSmtpOptions _options;

    public GmailEmailService(IOptions<GmailSmtpOptions> options)
    {
        _options = options.Value;
    }

    public async Task SendEmailAsync(
        string toEmail,
        string subject,
        string body,
        byte[]? attachmentBytes = null,
        string? attachmentFileName = null,
        string? attachmentContentType = null)
    {
        ValidateOptions();

        var usernameAddress = ParseEmailAddress(_options.Username, "GmailSmtp:Username", requirePlainAddress: false);
        var sender = ResolveSenderAddress(usernameAddress);
        var recipient = ParseEmailAddress(toEmail, "recipient email address", requirePlainAddress: true);

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(usernameAddress.Address, _options.AppPassword)
        };

        using var message = new MailMessage
        {
            From = new MailAddress(sender.Address, _options.FromDisplayName?.Trim()),
            Subject = subject,
            Body = body,
            IsBodyHtml = false
        };

        message.To.Add(recipient);

        if (attachmentBytes is not null && attachmentBytes.Length > 0)
        {
            var stream = new MemoryStream(attachmentBytes);
            var attachmentName = string.IsNullOrWhiteSpace(attachmentFileName) ? "statement.pdf" : attachmentFileName;
            var mediaType = string.IsNullOrWhiteSpace(attachmentContentType) ? "application/pdf" : attachmentContentType;
            var attachment = new Attachment(stream, attachmentName, mediaType);
            message.Attachments.Add(attachment);
        }

        try
        {
            await client.SendMailAsync(message);
        }
        catch (SmtpException ex) when (IsGmailAuthenticationFailure(ex))
        {
            throw new InvalidOperationException(
                "Gmail SMTP authentication failed (5.7.0). " +
                "Use a Google App Password (not your normal password), ensure 2-Step Verification is enabled, " +
                "and keep GmailSmtp:FromEmail the same as GmailSmtp:Username unless Send As is configured in Gmail.",
                ex);
        }
    }

    private MailAddress ResolveSenderAddress(MailAddress usernameAddress)
    {
        if (TryParseEmailAddress(_options.FromEmail, out var fromAddress))
        {
            return fromAddress;
        }

        return usernameAddress;
    }

    private static MailAddress ParseEmailAddress(string? value, string settingName, bool requirePlainAddress)
    {
        var normalizedValue = NormalizeEmailValue(value);
        if (!MailAddress.TryCreate(normalizedValue, out var address)
            || (requirePlainAddress && !string.Equals(address.Address, normalizedValue, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                $"The effective {settingName} value is invalid. Enter one email address only, for example name@example.com. " +
                "Check appsettings.Development.json, appsettings.Local.json, user-secrets, and GmailSmtp__ environment-variable overrides, then restart the app.");
        }

        return address;
    }

    private static bool TryParseEmailAddress(string? value, out MailAddress address)
    {
        if (MailAddress.TryCreate(NormalizeEmailValue(value), out var parsedAddress))
        {
            address = parsedAddress;
            return true;
        }

        address = null!;
        return false;
    }

    private static string? NormalizeEmailValue(string? value)
    {
        var normalizedValue = value?.Trim();
        if (normalizedValue?.Length >= 2
            && ((normalizedValue[0] == '"' && normalizedValue[^1] == '"')
                || (normalizedValue[0] == '\'' && normalizedValue[^1] == '\'')))
        {
            normalizedValue = normalizedValue[1..^1].Trim();
        }

        return normalizedValue;
    }

    private void ValidateOptions()
    {
        if (string.IsNullOrWhiteSpace(_options.Host)
            || _options.Port <= 0
            || string.IsNullOrWhiteSpace(_options.Username)
            || string.IsNullOrWhiteSpace(_options.AppPassword))
        {
            throw new InvalidOperationException("Gmail SMTP settings are missing. Update GmailSmtp configuration in appsettings.");
        }
    }

    private static bool IsGmailAuthenticationFailure(SmtpException ex)
    {
        var message = ex.Message ?? string.Empty;
        return message.Contains("5.7.0", StringComparison.OrdinalIgnoreCase)
               || message.Contains("Authentication Required", StringComparison.OrdinalIgnoreCase)
               || message.Contains("client was not authenticated", StringComparison.OrdinalIgnoreCase);
    }
}
