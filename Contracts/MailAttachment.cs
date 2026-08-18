namespace LumenMail.Api.Contracts;

/// <summary>An email attachment, content inlined as base64 in the request body.</summary>
public record MailAttachment(
    string FileName,
    string ContentType,
    string ContentBase64);
