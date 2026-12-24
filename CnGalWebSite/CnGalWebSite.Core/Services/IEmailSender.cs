using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Core.Services
{
    /// <summary>
    /// 轻量级异步邮件发送抽象，替代停更的 NETCore.MailKit 包装层。
    /// </summary>
    public interface IEmailSender
    {
        Task SendAsync(string toEmail, string subject, string body, bool isHtml = true, CancellationToken cancellationToken = default);
    }
}
