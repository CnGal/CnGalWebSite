#nullable enable
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace CnGalWebSite.Components.Services;

/// <summary>同一 Blazor 会话中的 HTTP 客户端共享登录状态，令牌仍按请求获取。</summary>
public sealed class CircuitAuthenticationState : IDisposable
{
    private readonly AuthenticationStateProvider _provider;
    private Task<AuthenticationState>? _current;

    public CircuitAuthenticationState(AuthenticationStateProvider provider)
    {
        _provider = provider;
        _provider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> state)
        => Volatile.Write(ref _current, state);

    public async Task<AuthenticationHeaderValue?> GetAuthorizationAsync(
        Func<ClaimsPrincipal, Task<AuthenticationHeaderValue?>> getToken)
    {
        // 服务可能先于服务器端认证初始化，等到首次请求再读取。
        var state = Volatile.Read(ref _current);
        if (state is null)
        {
            var initial = _provider.GetAuthenticationStateAsync();
            state = Interlocked.CompareExchange(ref _current, initial, null) ?? initial;
        }

        var user = (await state).User;
        var header = user.Identity?.IsAuthenticated == true ? await getToken(user) : null;
        if (state != Volatile.Read(ref _current))
        {
            // 获取令牌期间已切换账户，不能以旧身份继续或把请求重发给新账户。
            throw new OperationCanceledException("登录状态已变化，请重新操作。");
        }

        return header;
    }

    public void Dispose() => _provider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
}
