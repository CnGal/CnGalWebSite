using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CnGalWebSite.Core.Services;
using CnGalWebSite.Shared.Extentions;
using System.Text.Json.Serialization;

namespace CnGalWebSite.BlazorWebAuto.Client.Services
{
    public class HttpService : IHttpService
    {
        private readonly HttpClient _client;

        public bool IsAuth { get; set; }

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public HttpService(HttpClient client)
        {
            _client = client;

            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
            _jsonOptions.Converters.Add(new JsonStringEnumConverter());
        }

        public Task<TValue> GetAsync<TValue>(string url) =>
            _client.GetFromJsonAsync<TValue>(url, _jsonOptions);

        public Task<TValue> PostAsync<TModel, TValue>(string url, TModel model) =>
            _client.PostAndReadJsonAsync<TModel, TValue>(url, model, _jsonOptions);

        public Task<HttpClient> GetClientAsync() => Task.FromResult(_client);
    }
}
