namespace CnGalWebSite.MainSite.Shared.Services;

/// <summary>在当前 Blazor 会话内同步消息中心和导航栏的未读数。</summary>
public sealed class MessageUnreadState
{
    public int? Count { get; private set; }
    public event Action? Changed;

    public void SetCount(int count)
    {
        Count = count;
        Changed?.Invoke();
    }

    public void Reset() => Count = null;
}
