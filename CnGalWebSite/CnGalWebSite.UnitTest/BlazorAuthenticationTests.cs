using CnGalWebSite.Components.Services;
using Microsoft.AspNetCore.Components.Authorization;
using NUnit.Framework;
using System.Net.Http.Headers;
using System.Security.Claims;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class BlazorAuthenticationTests
{
    [Test]
    public async Task RequestsFollowLoginLogoutAndAccountChanges()
    {
        var provider = new ChangingProvider();
        using var circuit = new CircuitAuthenticationState(provider);
        var calls = new List<string>();
        Task<AuthenticationHeaderValue?> GetToken(ClaimsPrincipal user)
        {
            var name = user.Identity!.Name!;
            calls.Add(name);
            return Task.FromResult<AuthenticationHeaderValue?>(new("Bearer", name));
        }

        Assert.That(await circuit.GetAuthorizationAsync(GetToken), Is.Null);
        provider.ChangeUser("first");
        Assert.That((await circuit.GetAuthorizationAsync(GetToken))?.Parameter, Is.EqualTo("first"));
        provider.ChangeUser("second");
        Assert.That((await circuit.GetAuthorizationAsync(GetToken))?.Parameter, Is.EqualTo("second"));
        provider.ChangeUser(null);
        Assert.That(await circuit.GetAuthorizationAsync(GetToken), Is.Null);
        Assert.That(calls, Is.EqualTo(new[] { "first", "second" }));
    }

    [Test]
    public async Task TokenObtainedAfterAnAccountSwitchCannotLeaveTheCircuit()
    {
        var provider = new ChangingProvider();
        provider.ChangeUser("first");
        using var circuit = new CircuitAuthenticationState(provider);
        var pending = new TaskCompletionSource<AuthenticationHeaderValue?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = circuit.GetAuthorizationAsync(_ => pending.Task);
        provider.ChangeUser("second");
        pending.SetResult(new("Bearer", "first"));
        Assert.ThrowsAsync<OperationCanceledException>(() => request);
        var header = await circuit.GetAuthorizationAsync(user =>
            Task.FromResult<AuthenticationHeaderValue?>(new("Bearer", user.Identity!.Name)));
        Assert.That(header?.Parameter, Is.EqualTo("second"));
    }

    private sealed class ChangingProvider : AuthenticationStateProvider
    {
        private Task<AuthenticationState> _state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => _state;

        public void ChangeUser(string? name)
        {
            var identity = name is null ? new ClaimsIdentity() : new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "test");
            _state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
            NotifyAuthenticationStateChanged(_state);
        }
    }
}
