using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LumenMail.Api.Contracts;
using LumenMail.Api.Services;
using LumenMail.Api.Settings;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection(SmtpSettings.SectionName));
builder.Services.Configure<LumenMailSettings>(builder.Configuration.GetSection(LumenMailSettings.SectionName));
builder.Services.AddSingleton<IMailSender, SmtpMailSender>();

// Fail fast on bad config rather than accepting requests we can't deliver — same
// philosophy as EmailDeliverySettings.Enabled in the main LumenCharge backends.
var smtpSettings = new SmtpSettings();
builder.Configuration.GetSection(SmtpSettings.SectionName).Bind(smtpSettings);
if (!smtpSettings.IsConfigured)
{
    throw new InvalidOperationException(
        "Smtp settings are incomplete. Set Smtp__Host, Smtp__FromAddress, and (unless " +
        "Smtp__AuthenticateMail=false) Smtp__Username/Smtp__Password before starting lumen-mail.");
}

var lumenMailSettings = new LumenMailSettings();
builder.Configuration.GetSection(LumenMailSettings.SectionName).Bind(lumenMailSettings);
if (string.IsNullOrWhiteSpace(lumenMailSettings.ApiKey))
{
    throw new InvalidOperationException("LumenMail__ApiKey must be set before starting lumen-mail.");
}

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/mail/send", async (
    SendMailRequest request,
    HttpContext httpContext,
    IOptions<LumenMailSettings> apiKeySettings,
    IMailSender sender,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (!IsAuthorized(httpContext.Request, apiKeySettings.Value.ApiKey))
        return Results.Unauthorized();

    if (string.IsNullOrWhiteSpace(request.To) || string.IsNullOrWhiteSpace(request.Subject))
        return Results.BadRequest("to and subject are required.");

    if (string.IsNullOrWhiteSpace(request.TextBody) && string.IsNullOrWhiteSpace(request.HtmlBody))
        return Results.BadRequest("At least one of textBody or htmlBody is required.");

    try
    {
        var providerMessageId = await sender.SendAsync(request, cancellationToken);
        return Results.Ok(new SendMailResponse(providerMessageId));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Send failed for message {MessageId}", request.MessageId);
        return Results.Problem("Failed to send email.", statusCode: StatusCodes.Status502BadGateway);
    }
});

app.Run();

static bool IsAuthorized(HttpRequest request, string? configuredApiKey)
{
    if (string.IsNullOrWhiteSpace(configuredApiKey))
        return false;

    if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header))
        return false;

    if (!string.Equals(header.Scheme, "ApiKey", StringComparison.OrdinalIgnoreCase) || header.Parameter is null)
        return false;

    var providedBytes = Encoding.UTF8.GetBytes(header.Parameter);
    var expectedBytes = Encoding.UTF8.GetBytes(configuredApiKey);
    return providedBytes.Length == expectedBytes.Length &&
           CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
}
