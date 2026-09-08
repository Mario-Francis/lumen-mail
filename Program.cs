using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LumenMail.Api.Contracts;
using LumenMail.Api.Services;
using LumenMail.Api.Settings;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Formatting.Compact;

// Bootstrap logger: captures anything that fails before the host is built (e.g. the
// fail-fast config checks below). Replaced by the fully-configured logger in AddSerilog.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File(new CompactJsonFormatter(), "logs/lumen-mail-.clef", rollingInterval: RollingInterval.Day)
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // File sink writes CLEF (Compact Log Event Format) — one JSON object per line,
    // read by Seq / clef-tool / any JSON log viewer. Levels come from the "Serilog"
    // section in appsettings so they stay configurable without a rebuild.
    builder.Services.AddSerilog((services, config) => config
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console()
        .WriteTo.File(
            new CompactJsonFormatter(),
            "logs/lumen-mail-.clef",
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14));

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

    app.UseSerilogRequestLogging();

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
}
catch (Exception ex)
{
    // Keep fail-fast semantics (non-zero exit) but record why the process died.
    Log.Fatal(ex, "lumen-mail terminated unexpectedly during startup");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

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
