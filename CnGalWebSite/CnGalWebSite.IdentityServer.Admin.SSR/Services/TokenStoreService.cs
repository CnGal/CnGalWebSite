using CnGalWebSite.Core.Models;
using CnGalWebSite.IdentityServer.Admin.SSR.Models;
using CnGalWebSite.IdentityServer.Models.ViewModels.Tokens;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Services
{
    public class TokenStoreService : ITokenStoreService
    {
        public const string HttpClientName = "tokenStore";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TokenStoreService> _logger;

        private readonly AppUserAccessTokenType _type = AppUserAccessTokenType.IdsAdmin;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public TokenStoreService(IHttpClientFactory httpClientFactory, ILogger<TokenStoreService> logger, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
            _configuration = configuration;
        }

        public async Task<AppUserAccessToken> GetAsync(string id, CancellationToken cancellationToken = default)
        {
            try
            {
                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var result = await client.PostAsJsonAsync($"{_configuration["TokenAPI"]}get", new GetTokenModel
                {
                    Secret = _configuration["TokenAPISecret"],
                    UserId = id,
                    Type = _type
                }, cancellationToken);

                if (!result.IsSuccessStatusCode)
                {
                    return null;
                }

                var jsonContent = await result.Content.ReadAsStringAsync(cancellationToken);
                var token = JsonSerializer.Deserialize<AppUserAccessToken>(jsonContent, _jsonOptions);
                return string.IsNullOrWhiteSpace(token?.AccessToken) ? null : token;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取用户令牌失败");
                return null;
            }
        }

        public async Task SetAsync(AppUserAccessToken model, CancellationToken cancellationToken = default)
        {
            try
            {
                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var result = await client.PostAsJsonAsync($"{_configuration["TokenAPI"]}set", new SetTokenModel
                {
                    Secret = _configuration["TokenAPISecret"],
                    AccessToken = model.AccessToken,
                    Expiration = model.Expiration,
                    RefreshToken = model.RefreshToken,
                    Type = _type,
                    UserId = model.UserId
                }, cancellationToken);

                if (!result.IsSuccessStatusCode)
                {
                    _logger.LogError("保存用户令牌失败，状态码：{StatusCode}", (int)result.StatusCode);
                    return;
                }

                var jsonContent = await result.Content.ReadAsStringAsync(cancellationToken);
                var re = JsonSerializer.Deserialize<Result>(jsonContent, _jsonOptions);
                if (re == null || !re.Success)
                {
                    _logger.LogError("保存用户令牌失败，错误信息：{Message}", re?.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "保存用户令牌失败");
            }
        }

        public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
        {
            try
            {
                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var result = await client.PostAsJsonAsync($"{_configuration["TokenAPI"]}delete", new DeleteTokenModel
                {
                    UserId = id,
                    Type = _type,
                    Secret = _configuration["TokenAPISecret"],
                }, cancellationToken);

                if (!result.IsSuccessStatusCode)
                {
                    _logger.LogError("删除用户令牌失败，状态码：{StatusCode}", (int)result.StatusCode);
                    return;
                }

                var jsonContent = await result.Content.ReadAsStringAsync(cancellationToken);
                var re = JsonSerializer.Deserialize<Result>(jsonContent, _jsonOptions);
                if (re == null || !re.Success)
                {
                    _logger.LogError("删除用户令牌失败，错误信息：{Message}", re?.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "删除用户令牌失败");
            }
        }
    }
}
