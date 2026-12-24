using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Controllers
{
    public class AccountController : Controller
    {
        private readonly ILogger _logger;

        public AccountController(ILogger<AccountController> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// 跳转到Identity Server 4统一登录
        /// </summary>
        /// <param name="returnUrl">登录成功后，返回之前的网页路由</param>
        /// <returns></returns>
        [HttpGet]
        public IActionResult Login(string returnUrl = "")
        {
            var safeReturnUrl = ResolveSafeReturnUrl(returnUrl);

            var properties = new AuthenticationProperties
            {
                // 记住登录状态
                IsPersistent = true,
                RedirectUri = safeReturnUrl
            };

            _logger.LogInformation("id4跳转登录, returnUrl={ReturnUrl}", safeReturnUrl);

            // 跳转到Identity Server 4统一登录
            return Challenge(properties, "cngal");
        }

        /// <summary>
        /// 退出登录
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            var userName = HttpContext.User.Identity?.Name;

            _logger.LogInformation("{UserName}退出登录。", userName);

            // 删除登录状态cookies（CookieEvents.SigningOut 会同步清理服务端令牌）
            await HttpContext.SignOutAsync("cookies");

            var properties = new AuthenticationProperties
            {
                RedirectUri = "/"
            };

            // 跳转到Identity Server 4统一退出登录
            return SignOut(properties, "cngal");
        }

        internal static string ResolveSafeReturnUrl(string returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl))
            {
                return "/";
            }

            var value = returnUrl.Trim();
            if (value.Contains('\\') || value.Any(char.IsControl))
            {
                return "/";
            }

            if (value.StartsWith('/'))
            {
                return IsSafeLocalPath(value) ? value : "/";
            }

            // 客户端按钮可能传入完整页面地址；仅提取路径和查询参数，强制留在当前站点
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                if (uri.Scheme is not ("http" or "https"))
                {
                    return "/";
                }

                return IsSafeLocalPath(uri.PathAndQuery) ? uri.PathAndQuery : "/";
            }

            // RedirectToLogin 可能传入无前导斜杠的相对路径（如 "users"）
            if (value.Contains(':'))
            {
                return "/";
            }

            var normalized = "/" + value;
            return IsSafeLocalPath(normalized) ? normalized : "/";
        }

        private static bool IsSafeLocalPath(string path) =>
            path.StartsWith('/')
            && !path.StartsWith("//", StringComparison.Ordinal)
            && !path.StartsWith("/\\", StringComparison.Ordinal);
    }
}
