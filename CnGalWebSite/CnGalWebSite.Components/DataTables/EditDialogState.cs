namespace CnGalWebSite.Components.DataTables;

/// <summary>
/// Masa 会缓存关闭的弹窗内容。每次打开都更新编辑器的键，
/// 重开同一条记录或再次新增时重新初始化，普通重绘时保留正在编辑的内容。
/// </summary>
public sealed class EditDialogState<TId> where TId : struct
{
    public TId Id { get; private set; }
    public int Version { get; private set; }
    public bool IsOpen { get; set; }

    public void Open(TId id)
    {
        Id = id;
        Version++;
        IsOpen = true;
    }
}
