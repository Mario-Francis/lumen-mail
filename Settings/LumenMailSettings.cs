namespace LumenMail.Api.Settings;

/// <summary>
/// Service-level configuration for lumen-mail itself (distinct from the SMTP relay it
/// sends through — see <see cref="SmtpSettings"/>).
/// </summary>
public class LumenMailSettings
{
    public const string SectionName = "LumenMail";

    /// <summary>
    /// Shared secret callers must present as <c>Authorization: ApiKey {ApiKey}</c>.
    /// Matches LumenCharge.Infrastructure's EmailLumenMailSettings.ApiKey on the caller side.
    /// </summary>
    public string? ApiKey { get; set; }
}
