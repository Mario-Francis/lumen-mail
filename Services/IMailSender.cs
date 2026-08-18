using LumenMail.Api.Contracts;

namespace LumenMail.Api.Services;

public interface IMailSender
{
    Task<string> SendAsync(SendMailRequest request, CancellationToken cancellationToken);
}
