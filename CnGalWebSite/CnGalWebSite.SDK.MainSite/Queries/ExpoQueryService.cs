using System.Net;
using System.Text.Json;
using CnGalWebSite.DataModel.ViewModel.Expo;
using CnGalWebSite.SDK.MainSite.Abstractions;
using CnGalWebSite.SDK.MainSite.Infrastructure;
using CnGalWebSite.SDK.MainSite.Models;
using Microsoft.Extensions.Logging;

namespace CnGalWebSite.SDK.MainSite.Queries;

public sealed class ExpoQueryService(
    HttpClient httpClient,
    ILogger<ExpoQueryService> logger) : QueryServiceBase(httpClient), IExpoQueryService
{
    protected override ILogger Logger => logger;

    private const string GetUserTaskPath = "api/expo/GetUserTask";
    private const string GetAllAwardsPath = "api/expo/GetAllAwards";
    private const string GetUserPrizesPath = "api/expo/GetUserPrizes";
    private const string CheckUserGameRatingPath = "api/expo/CheckUserGameRating";
    private const string CheckUserBindQQPath = "api/expo/CheckUserBindQQ";
    private const string CheckUserChangeAvatarPath = "api/expo/CheckUserChangeAvatar";
    private const string CheckUserChangeSignaturePath = "api/expo/CheckUserChangeSignature";
    private const string GetTicketByEncryptedIdPath = "api/expo/GetTicketByEncryptedId";

    public Task<SdkResult<ExpoUserTaskModel>> GetUserTaskAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<ExpoUserTaskModel>(GetUserTaskPath, "EXPO_USER_TASK", "用户任务状态", cancellationToken);
    }

    public Task<SdkResult<List<ExpoAwardOverviewModel>>> GetAllAwardsAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<List<ExpoAwardOverviewModel>>(GetAllAwardsPath, "EXPO_AWARDS", "奖项列表", cancellationToken);
    }

    public Task<SdkResult<List<ExpoPrizeOverviewModel>>> GetUserPrizesAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<List<ExpoPrizeOverviewModel>>(GetUserPrizesPath, "EXPO_USER_PRIZES", "用户奖品", cancellationToken);
    }

    public Task<SdkResult<bool>> CheckUserGameRatingAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<bool>(CheckUserGameRatingPath, "EXPO_CHECK_RATING", "游戏评分检查", cancellationToken);
    }

    public Task<SdkResult<bool>> CheckUserBindQQAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<bool>(CheckUserBindQQPath, "EXPO_CHECK_QQ", "QQ绑定检查", cancellationToken);
    }

    public Task<SdkResult<bool>> CheckUserChangeAvatarAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<bool>(CheckUserChangeAvatarPath, "EXPO_CHECK_AVATAR", "头像更换检查", cancellationToken);
    }

    public Task<SdkResult<bool>> CheckUserChangeSignatureAsync(CancellationToken cancellationToken = default)
    {
        return GetAsync<bool>(CheckUserChangeSignaturePath, "EXPO_CHECK_SIGNATURE", "签名更换检查", cancellationToken);
    }

    public async Task<SdkResult<ExpoTicketViewModel>> GetTicketByEncryptedIdAsync(
        string encryptedId,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(encryptedId))
        {
            return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_INVALID_ID", "无效的票根链接", (int)HttpStatusCode.BadRequest);
        }

        var hasToken = !string.IsNullOrWhiteSpace(token);
        var path = $"{GetTicketByEncryptedIdPath}?encryptedId={Uri.EscapeDataString(encryptedId.Trim())}";
        if (hasToken)
        {
            path += $"&token={Uri.EscapeDataString(token!.Trim())}";
        }

        try
        {
            var (response, responseBody) = await GetAsyncWithBody(HttpClient, path, cancellationToken);
            using var responseLifetime = response;

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                Logger.LogWarning(
                    "电子票根ID无效。Path={Path}; HasToken={HasToken}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    GetTicketByEncryptedIdPath,
                    hasToken,
                    (int)response.StatusCode,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));
                return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_INVALID_ID", "无效的票根链接", (int)response.StatusCode);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Logger.LogWarning(
                    "电子票根不存在或无访问权限。Path={Path}; HasToken={HasToken}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    GetTicketByEncryptedIdPath,
                    hasToken,
                    (int)response.StatusCode,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));
                return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_NOT_FOUND", "票根不存在、已隐藏或访问令牌已失效", (int)response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError(
                    "电子票根接口请求失败。Path={Path}; HasToken={HasToken}; StatusCode={StatusCode}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    GetTicketByEncryptedIdPath,
                    hasToken,
                    (int)response.StatusCode,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));
                return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_QUERY_FAILED", "获取电子票根失败", (int)response.StatusCode);
            }

            ExpoTicketViewModel? dto;
            try
            {
                dto = Deserialize<ExpoTicketViewModel>(responseBody);
            }
            catch (JsonException ex)
            {
                Logger.LogError(
                    ex,
                    "电子票根接口反序列化失败。Path={Path}; HasToken={HasToken}; BaseAddress={BaseAddress}; ResponseBody={ResponseBody}",
                    GetTicketByEncryptedIdPath,
                    hasToken,
                    HttpClient.BaseAddress,
                    TrimForLog(responseBody));
                return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_INVALID_RESPONSE", "电子票根数据格式不兼容", 200);
            }

            if (dto is null)
            {
                return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_EMPTY_RESPONSE", "电子票根数据为空");
            }

            return SdkResult<ExpoTicketViewModel>.Ok(dto);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return SdkResult<ExpoTicketViewModel>.Fail("EXPO_TICKET_CANCELED", "请求已取消");
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "获取电子票根异常。Path={Path}; HasToken={HasToken}; BaseAddress={BaseAddress}",
                GetTicketByEncryptedIdPath,
                hasToken,
                HttpClient.BaseAddress);
            return SdkFailure.FromException<ExpoTicketViewModel>(ex, "EXPO_TICKET_QUERY_EXCEPTION", "请求电子票根时发生异常");
        }
    }
}
