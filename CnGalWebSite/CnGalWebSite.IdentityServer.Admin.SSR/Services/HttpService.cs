using CnGalWebSite.Core.Services;
using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CnGalWebSite.IdentityServer.Admin.SSR.Services
{
    public sealed class HttpService : IHttpService, IDisposable
    {
        public const string HttpClientName = "IdsApi";

        private readonly HttpClient _client;
        private int _disposed;

        public bool IsAuth { get; set; }

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public HttpService(
            IHttpMessageHandlerFactory handlerFactory,
            IOptionsMonitor<HttpClientFactoryOptions> factoryOptions,
            AuthenticationStateProvider authenticationStateProvider,
            IUserTokenManager tokenManager)
        {
            var authHandler = new CircuitBearerTokenHandler(authenticationStateProvider, tokenManager)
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
            return await client.GetFromJsonAsync<TValue>(url, _jsonOptions);
        }

        public async Task<TValue> PostAsync<TModel, TValue>(string url, TModel model)
        {
            var client = await GetClientAsync();
            using var result = await client.PostAsJsonAsync(url, model);
            string jsonContent = await result.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<TValue>(jsonContent, _jsonOptions);
        }

        public Task<HttpClient> GetClientAsync()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return Task.FromResult(_client);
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
            AuthenticationStateProvider authenticationStateProvider,
            IUserTokenManager tokenManager) : DelegatingHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (request.Headers.Authorization == null)
                {
                    var state = await authenticationStateProvider.GetAuthenticationStateAsync();
                    if (state.User?.Identity?.IsAuthenticated == true)
                    {
                        var tokenResult = await tokenManager.GetAccessTokenAsync(state.User, ct: cancellationToken);
                        if (tokenResult.WasSuccessful(out var userToken))
                        {
                            request.Headers.Authorization = new AuthenticationHeaderValue(
                                userToken.AccessTokenType?.ToString() ?? "Bearer",
                                userToken.AccessToken.ToString());
                        }
                    }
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
