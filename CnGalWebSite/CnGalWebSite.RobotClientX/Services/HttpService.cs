using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CnGalWebSite.Core.Services;
using System.Text.Json.Serialization;
using CnGalWebSite.RobotClientX.Extentions;

namespace CnGalWebSite.RobotClientX.Services
{
    public class HttpService : IHttpService
    {
        private readonly HttpClient _client;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public bool IsAuth { get; set; }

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

        public HttpClient GetClient() => _client;
    }
}
