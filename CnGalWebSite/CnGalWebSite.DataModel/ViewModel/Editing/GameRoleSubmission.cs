using CnGalWebSite.DataModel.Model;
using System.Collections.Generic;

namespace CnGalWebSite.DataModel.ViewModel.Editing;

// Id 为零时提交完整新词条，已有词条只提交实际变更分区及其原始版本。
public sealed class GameEntryChange
{
    public EstablishEntryViewModel Data { get; set; }
    public Dictionary<Operation, string> Revisions { get; set; } = [];
    public string GroupRevision { get; set; }
    public long? RecoveryId { get; set; }
}

public sealed class GameRoleSubmission
{
    public GameEntryChange Game { get; set; }
    public List<GameEntryChange> Roles { get; set; } = [];
}

public sealed record GameRoleResult(bool Successful, string Error = null, int? RoleIndex = null,
    Operation? Part = null, int GameId = 0, List<int> RoleIds = null);

public sealed record LinkedRole(int Id, long MainRecordId, bool Rejected);

public sealed record RoleSummary(int Id, string Name, string DisplayName, string Thumbnail, string CV);
public sealed record RelatedGame(int Id, string Name);
