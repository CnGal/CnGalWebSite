using CnGalWebSite.Core.Configuration;
using CnGalWebSite.Core.Services;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;

namespace CnGalWebSite.APIServer.Configuration;

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly IOptions<MailOptions> _options;

    public SmtpEmailSender(IOptions<MailOptions> options)
    {
        _options = options;
    }

    public async Task SendAsync(
        string toEmail,
        string subject,
        string body,
        bool isHtml = true,
        CancellationToken cancellationToken = default)
    {
        var settings = _options.GetOptional(MailOptions.SectionName);

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.SenderName, settings.SenderEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart(isHtml ? TextFormat.Html : TextFormat.Plain)
        {
            Text = body
        };

        using var client = new SmtpClient();
        var socketOptions = settings.Port == 465
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.Auto;
        await client.ConnectAsync(settings.Server, settings.Port, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.Account))
        {
            await client.AuthenticateAsync(settings.Account, settings.Password, cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
