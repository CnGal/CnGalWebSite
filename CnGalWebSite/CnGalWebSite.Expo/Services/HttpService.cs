using CnGalWebSite.Core.Services;
using CnGalWebSite.Expo.Extensions;
using Duende.AccessTokenManagement.OpenIdConnect;
using CnGalWebSite.Components.Services;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.Expo.Services
{
    public sealed class HttpService : IHttpService, IDisposable
    {
        public const string HttpClientName = "ExpoApi";

        private readonly HttpClient _client;
        private readonly IConfiguration _configuration;
        private int _disposed;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public HttpService(
            IHttpMessageHandlerFactory handlerFactory,
            IOptionsMonitor<HttpClientFactoryOptions> factoryOptions,
            CircuitAuthenticationState authenticationState,
            IUserTokenManager tokenManager,
            IConfiguration configuration)
        {
            _configuration = configuration;

            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
            _jsonOptions.Converters.Add(new JsonStringEnumConverter());

            var authHandler = new CircuitBearerTokenHandler(authenticationState, tokenManager)
            {
                InnerHandler = new BorrowedTransportHandler(handlerFactory.CreateHandler(HttpClientName))
            };
            _client = new HttpClient(authHandler, disposeHandler: true);
            foreach (var configure in factoryOptions.Get(HttpClientName).HttpClientActions)
            {
                configure(_client);
            }
        }

        public async Task<TValue> GetAsync<TValue>(string url)
        {
            var client = await GetClientAsync();
            return await client.GetFromJsonAsync<TValue>(url.Contains("://") ? url : _configuration["WebApiPath"] + url, _jsonOptions);
        }

        public async Task<TValue> PostAsync<TModel, TValue>(string url, TModel model)
        {
            var client = await GetClientAsync();
            return await client.PostAndReadJsonAsync<TModel, TValue>(url.Contains("://") ? url : _configuration["WebApiPath"] + url, model, _jsonOptions);
        }

        public Task<HttpClient> GetClientAsync()
        {
            return Task.FromResult(GetClient());
        }

        public HttpClient GetClient()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return _client;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _client.Dispose();
        }

        private sealed class CircuitBearerTokenHandler(
            CircuitAuthenticationState authenticationState,
            IUserTokenManager tokenManager) : DelegatingHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                // 匿名页面直接放行；已认证会话在 Circuit 生命周期内自动按需刷新并按请求附带 Bearer 令牌
                if (request.Headers.Authorization == null)
                {
                    request.Headers.Authorization = await authenticationState.GetAuthorizationAsync(async user =>
                    {
                        var tokenResult = await tokenManager.GetAccessTokenAsync(user, ct: cancellationToken);
                        return tokenResult.WasSuccessful(out var userToken)
                            ? new AuthenticationHeaderValue(userToken.AccessTokenType?.ToString() ?? "Bearer", userToken.AccessToken.ToString())
                            : null;
                    });
                }

                return await base.SendAsync(request, cancellationToken);
            }
        }

        private sealed class BorrowedTransportHandler(HttpMessageHandler inner) : HttpMessageHandler
        {
            private readonly HttpMessageInvoker _invoker = new(inner, disposeHandler: false);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => _invoker.SendAsync(request, cancellationToken);

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _invoker.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}
