using System.IO;
using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace PTPMQL_MVC.Services;

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    private readonly EmailOptions _options = options.Value;

    public async Task SendEmailAsync(
        string recipient,
        string subject,
        string htmlBody,
        string textBody,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) ||
            _options.Port is < 1 or > 65535 ||
            !MailboxAddress.TryParse(_options.FromEmail, out var from) ||
            !MailboxAddress.TryParse(recipient, out var to))
        {
            throw new EmailConfigurationException(
                "Email SMTP chưa được cấu hình đầy đủ hoặc địa chỉ email không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(_options.UserName) !=
            string.IsNullOrWhiteSpace(_options.Password))
        {
            throw new EmailConfigurationException(
                "SMTP UserName và Password phải được cấu hình đồng thời.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, from.Address));
        message.To.Add(to);
        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            HtmlBody = htmlBody,
            TextBody = textBody
        }.ToMessageBody();

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(
                _options.Host,
                _options.Port,
                _options.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(_options.UserName))
            {
                await client.AuthenticateAsync(
                    _options.UserName,
                    _options.Password,
                    cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception) when (
            exception is SmtpCommandException or
                SmtpProtocolException or
                SocketException or
            System.Security.Authentication.AuthenticationException or
            MailKit.Security.AuthenticationException or
                IOException)
        {
            throw new EmailDeliveryException(
                "Không thể gửi email qua SMTP. Hãy kiểm tra cấu hình máy chủ email.",
                exception);
        }
    }
}
