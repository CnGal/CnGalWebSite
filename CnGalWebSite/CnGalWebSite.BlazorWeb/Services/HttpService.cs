using System;
using System.Net.Http.Headers;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CnGalWebSite.Components.Services;
using IdentityModel.AspNetCore.AccessTokenManagement;

using CnGalWebSite.Shared.Service;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Shared.Extentions;
using System.Text.Json.Serialization;

namespace CnGalWebSite.BlazorWeb.Services
{
    public class HttpService : IHttpService
    {
        private readonly IHttpClientFactory _clientFactory;
        private readonly CircuitAuthenticationState _authenticationState;
        private readonly IUserAccessTokenManagementService _tokenManagementService;

        public bool IsAuth { get; set; }

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public HttpService(
               IHttpClientFactory clientFactory,
               CircuitAuthenticationState authenticationState,
               IUserAccessTokenManagementService tokenManagementService)
        {
            _clientFactory = clientFactory;
            _authenticationState = authenticationState;
            _tokenManagementService = tokenManagementService;

            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
            _jsonOptions.Converters.Add(new JsonStringEnumConverter());

        }
        public async Task<TValue> GetAsync<TValue>(string url)
        {
            using var client = await GetClientAsync();
            return await client.GetFromJsonAsync<TValue>(url, _jsonOptions);
        }

        public async Task<TValue> PostAsync<TModel, TValue>(string url, TModel model)
        {
            using var client = await GetClientAsync();
            return await client.PostAndReadJsonAsync<TModel, TValue>(url, model, _jsonOptions);
        }

        public async Task<HttpClient> GetClientAsync()
        {
            var authorization = await _authenticationState.GetAuthorizationAsync(async user =>
            {
                var token = await _tokenManagementService.GetUserAccessTokenAsync(user);
                return string.IsNullOrWhiteSpace(token) ? null : new AuthenticationHeaderValue("Bearer", token);
            });
            // 工厂复用底层连接。每次单独设置请求身份，避免并发请求修改同一组默认头。
            var client = _clientFactory.CreateClient(nameof(IHttpService));
            client.DefaultRequestHeaders.Authorization = authorization;
            return client;
        }
    }
}
