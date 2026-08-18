namespace LumenMail.Api.Contracts;

/// <summary>At least one of <see cref="TextBody"/> / <see cref="HtmlBody"/> must be set — validated in Program.cs.</summary>
public record SendMailRequest(
    Guid MessageId,
    string To,
    string Subject,
    string? TextBody,
    string? HtmlBody,
    string? FromName,
    string? FromAddress,
    IReadOnlyList<MailAttachment>? Attachments = null);
