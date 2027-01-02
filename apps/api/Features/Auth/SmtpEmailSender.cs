using System.Net;
using System.Net.Mail;
using System.Text;
using Api.Common;
using Microsoft.Extensions.Options;

namespace Api.Features.Auth;

public sealed class SmtpEmailSender(
    IOptions<EmailOptions> emailOptions) : IEmailSender
{
    private readonly EmailOptions _options = emailOptions.Value;

    public async Task SendAsync(
        string toEmail,
        string displayName,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(
                _options.FromAddress,
                _options.FromName),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = htmlBody,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true
        };

        message.To.Add(new MailAddress(toEmail, displayName));

        using var client = new SmtpClient(
            _options.SmtpHost,
            _options.SmtpPort)
        {
            EnableSsl = _options.UseSsl
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            client.Credentials = new NetworkCredential(
                _options.Username,
                _options.Password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
