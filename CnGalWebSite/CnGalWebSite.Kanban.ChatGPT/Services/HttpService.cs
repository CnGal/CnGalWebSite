using CnGalWebSite.Core.Services;
using CnGalWebSite.Kanban.ChatGPT.Configuration;
using CnGalWebSite.Kanban.ChatGPT.Extensions;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace CnGalWebSite.Kanban.ChatGPT.Services
{
    /// <summary>
    /// 普通 HTTP 服务（使用 IHttpClientFactory，不附加第三方 LLM API 密钥，避免向 CnGal API 泄漏凭据）。
    /// </summary>
    public class HttpService : IHttpService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        public bool IsAuth { get; set; }

        public HttpService(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;

            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeParse());
            _jsonOptions.Converters.Add(new DateTimeConverterUsingDateTimeNullableParse());
            _jsonOptions.Converters.Add(new JsonStringEnumConverter());
        }

        public async Task<TValue?> GetAsync<TValue>(string url)
        {
            var client = await GetClientAsync();
            return await client.GetFromJsonAsync<TValue>(url, _jsonOptions);
        }

        public async Task<TValue?> PostAsync<TModel, TValue>(string url, TModel model)
        {
            var client = await GetClientAsync();
            using var result = await client.PostAsJsonAsync(url, model);
            var jsonContent = await result.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<TValue>(jsonContent, _jsonOptions);
        }

        public Task<HttpClient> GetClientAsync()
        {
            return Task.FromResult(GetClient());
        }

        public HttpClient GetClient()
        {
            return _httpClientFactory.CreateClient(KanbanHttpClients.CnGalApi);
        }
    }
}
