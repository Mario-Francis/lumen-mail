namespace LumenMail.Api.Settings;

/// <summary>
/// SMTP configuration lumen-mail relays through. Bound from <c>Smtp</c> in appsettings
/// (or env / user-secrets) — this service is deployed independently of the main
/// LumenCharge backends, so it carries its own SMTP credentials.
/// </summary>
public class SmtpSettings
{
    public const string SectionName = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }

    /// <summary>Whether to call AuthenticateAsync with Username/Password — disable for unauthenticated relays.</summary>
    public bool AuthenticateMail { get; set; } = true;

    public string? FromAddress { get; set; }
    public string? FromName { get; set; }

    /// <summary>True iff the settings are complete enough to attempt SMTP send.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        Port > 0 &&
        !string.IsNullOrWhiteSpace(FromAddress) &&
        (!AuthenticateMail || (!string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password)));
}
