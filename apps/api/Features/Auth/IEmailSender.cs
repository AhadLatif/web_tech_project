namespace Api.Features.Auth;

public interface IEmailSender
{
    Task SendAsync(
        string toEmail,
        string displayName,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken);
}
