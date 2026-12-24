using CnGalWebSite.Core.Services;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using MimeKit.Text;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Services.Messages
{
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;

        public SmtpEmailSender(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendAsync(
            string toEmail,
            string subject,
            string body,
            bool isHtml = true,
            CancellationToken cancellationToken = default)
        {
            var server = _configuration["Server"];
            var port = int.Parse(_configuration["Port"]);
            var senderName = _configuration["SenderName"];
            var senderEmail = _configuration["SenderEmail"];
            var account = _configuration["Account"];
            var password = _configuration["Password"];

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = subject;
            message.Body = new TextPart(isHtml ? TextFormat.Html : TextFormat.Plain)
            {
                Text = body
            };

            using var client = new SmtpClient();
            var socketOptions = port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.Auto;
            await client.ConnectAsync(server, port, socketOptions, cancellationToken);

            if (!string.IsNullOrWhiteSpace(account))
            {
                await client.AuthenticateAsync(account, password, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
    }
}
