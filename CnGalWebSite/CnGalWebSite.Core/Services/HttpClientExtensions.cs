#nullable enable
using System.Net.Http.Json;
using System.Text.Json;

namespace CnGalWebSite.Core.Services;

public static class HttpClientExtensions
{
    public static async Task<TValue?> PostAndReadJsonAsync<TModel, TValue>(
        this HttpClient client, string url, TModel model, JsonSerializerOptions responseOptions)
    {
        // 请求沿用 Web 默认序列化规则。非 2xx 响应也可能包含调用方需要的业务错误。
        using var response = await client.PostAsJsonAsync(url, model);
        return await response.Content.ReadFromJsonAsync<TValue>(responseOptions);
    }
}
