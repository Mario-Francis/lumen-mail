using LumenMail.Api.Contracts;
using LumenMail.Api.Settings;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace LumenMail.Api.Services;

/// <summary>
/// SMTP-backed sender. Plain text and HTML are combined into multipart/alternative when
/// both are present; attachments (if any) are appended as MIME parts.
/// </summary>
public class SmtpMailSender : IMailSender
{
    private readonly SmtpSettings _settings;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<SmtpMailSender> _logger;

    public SmtpMailSender(IOptions<SmtpSettings> settings, IHostEnvironment environment, ILogger<SmtpMailSender> logger)
    {
        _settings = settings.Value;
        _environment = environment;
        _logger = logger;
    }

    public async Task<string> SendAsync(SendMailRequest request, CancellationToken cancellationToken)
    {
        var builder = new BodyBuilder();
        if (!string.IsNullOrEmpty(request.TextBody))
            builder.TextBody = request.TextBody;
        if (!string.IsNullOrEmpty(request.HtmlBody))
            builder.HtmlBody = request.HtmlBody;

        if (request.Attachments is { Count: > 0 })
        {
            foreach (var attachment in request.Attachments)
                AddAttachment(builder, attachment);
        }

        var msg = new MimeMessage();
        msg.MessageId = $"{request.MessageId:N}@lumen-mail.local";
        var fromName = string.IsNullOrWhiteSpace(request.FromName) ? _settings.FromName : request.FromName.Trim();
        // _settings.FromAddress is guaranteed non-blank by SmtpSettings.IsConfigured, checked at startup.
        var fromAddress = string.IsNullOrWhiteSpace(request.FromAddress) ? _settings.FromAddress! : request.FromAddress.Trim();
        msg.From.Add(new MailboxAddress(fromName ?? "", fromAddress));
        msg.To.Add(MailboxAddress.Parse(request.To));
        msg.Subject = request.Subject;
        msg.Body = builder.ToMessageBody();

        using var client = new SmtpClient();

        // MailKit does an online OCSP/CRL revocation lookup during the TLS handshake by
        // default. .NET on macOS can't complete that lookup (it delegates to Apple APIs
        // that report "status unknown"), which fails the handshake with "An incomplete
        // certificate revocation check occurred". Skip it in Development only — Production
        // keeps full validation, including revocation.
        if (_environment.IsDevelopment())
        {
            _logger.LogWarning(
                "Development environment: skipping TLS certificate revocation check (name, chain and expiry are still validated).");
            client.CheckCertificateRevocation = false;
        }

        // Port 465 = implicit TLS (SslOnConnect); 587 = STARTTLS; anything else
        // we let MailKit auto-detect. Mirrors the main backends' SmtpEmailService.
        var secureOption = _settings.Port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.Auto,
        };

        try
        {
            await client.ConnectAsync(_settings.Host!, _settings.Port, secureOption, cancellationToken);

            if (_settings.AuthenticateMail)
            {
                // IsConfigured (checked at startup) guarantees these are non-null when AuthenticateMail is true.
                await client.AuthenticateAsync(_settings.Username!, _settings.Password!, cancellationToken);
            }

            var providerResponse = await client.SendAsync(msg, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Email sent to {To} (subject: {Subject})", request.To, request.Subject);
            return string.IsNullOrWhiteSpace(providerResponse) ? msg.MessageId : providerResponse;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email to {To} (subject: {Subject})", request.To, request.Subject);
            throw;
        }
    }

    private static void AddAttachment(BodyBuilder builder, MailAttachment attachment)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(attachment.ContentBase64);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"Attachment '{attachment.FileName}' has invalid base64 content.", ex);
        }

        var contentType = ContentType.Parse(
            string.IsNullOrWhiteSpace(attachment.ContentType) ? "application/octet-stream" : attachment.ContentType);
        builder.Attachments.Add(attachment.FileName, bytes, contentType);
    }
}
