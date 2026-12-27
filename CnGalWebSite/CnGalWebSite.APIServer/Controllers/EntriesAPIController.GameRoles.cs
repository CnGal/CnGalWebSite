using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ExamineModel.Entries;
using Newtonsoft.Json;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Editing;
using CnGalWebSite.DataModel.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Controllers;

public partial class EntriesAPIController
{
    private readonly EditRecordUnitOfWork _work;
    // Only populated for a verified child of this particular game creation.
    private Entry _parentGame;
    protected override bool EditingWithGame => _parentGame != null;

    private EditRelevancesViewModel ProjectRelevances(Entry entry)
    {
        var model = _entryService.GetEditRelevancesViewModel(entry);
        // 随待审新游戏创建的角色其关联目标尚无正式名称，避免独立编辑页出现空白关联项；保存时由服务端按前置审核保留关联。
        model.Games.RemoveAll(g => string.IsNullOrWhiteSpace(g.DisplayName));
        return model;
    }

    private async Task<Entry> ResolvePendingParentGameAsync(Entry entry)
    {
        if (entry.Id <= 0 || !string.IsNullOrWhiteSpace(entry.Name)) return null;
        var db = _work.Db;
        var main = await db.Examines.AsNoTracking()
            .Where(e => e.EntryId == entry.Id && e.Operation == Operation.EstablishMain && e.IsPassed == null)
            .OrderByDescending(e => e.Id).FirstOrDefaultAsync();
        if (main?.PrepositionExamineId is not long parentId || !await GameRoleReviews.ValidParentAsync(db, main, false))
            return null;
        var game = await db.Examines.AsNoTracking()
            .Where(e => e.Id == parentId && e.IsPassed == null && e.EntryId != null)
            .Select(e => new { Id = e.EntryId.Value, e.Entry.Name })
            .SingleOrDefaultAsync();
        // 仅在所属游戏仍待审（尚未写入正式名称）时按 ID 保留关联；游戏过审后允许自由增删。
        return game != null && string.IsNullOrWhiteSpace(game.Name)
            ? new Entry { Id = game.Id, Type = EntryType.Game }
            : null;
    }

    // 新角色的关联审核从角色指向游戏，通过后才生成反向关联。按 ID 合并两个方向。
    private async Task PreviewGameRolesAsync(Entry game, HashSet<int> originalLinks, string userId)
    {
        var db = _work.Db;
        using var scope = new RecordReadScope(db);
        var links = game.EntryRelationFromEntryNavigation;
        var linked = links.Where(r => r.ToEntryNavigation is { Type: EntryType.Role, IsHidden: false })
            .Select(r => r.ToEntryNavigation.Id).ToHashSet();
        var added = linked.Except(originalLinks).ToHashSet();
        var pending = db.Examines.AsNoTracking().Where(e => e.IsPassed == null && e.EntryId != null);
        // 与单词条预览一致。只取本人当前可预览的最新分区，不读取其他投稿人的内容。
        var mine = pending.Where(e => e.ApplicationUserId == userId && e.EntryId != game.Id &&
            !e.Entry.IsHidden && !pending.Any(other => other.EntryId == e.EntryId &&
                other.Operation == e.Operation && other.ApplicationUserId != userId));
        var relations = await mine.Where(e => e.Operation == Operation.EstablishRelevances &&
                (e.Entry.Type == EntryType.Role || e.Entry.Name == null))
            .OrderByDescending(e => e.ApplyTime).ThenByDescending(e => e.Id).ToListAsync();
        var gameId = game.Id.ToString();
        var reverseLinks = new Dictionary<int, Examine>();
        foreach (var record in relations.DistinctBy(e => e.EntryId))
        {
            var id = record.EntryId.Value;
            if (originalLinks.Contains(id) || linked.Contains(id) || !SectionQuery.SingleTarget(record)) continue;
            try
            {
                var changes = JsonConvert.DeserializeObject<EntryRelevances>(record.Context ?? "");
                if (changes?.Relevances?.Any(r => r is { Type: RelevancesType.Entry, IsDelete: false } &&
                    r.DisplayName == gameId) == true)
                {
                    reverseLinks.Add(id, record);
                    added.Add(id);
                }
            }
            catch (JsonException)
            {
                _logger.LogWarning("无法读取角色关联审核 {ReviewId}，已跳过预览。", record.Id);
            }
        }

        if (linked.Count == 0 && added.Count == 0) return;
        // 待审游戏关联只带有基础词条，批量补齐新加入角色的声优、资料和音频。
        if (added.Count > 0)
        {
            var roles = await db.Entries.AsNoTracking().AsSplitQuery()
                .Where(e => added.Contains(e.Id) && !e.IsHidden && (e.Type == EntryType.Role || e.Name == null))
                .Include(e => e.EntryStaffFromEntryNavigation).ThenInclude(s => s.ToEntryNavigation)
                .Include(e => e.Information).Include(e => e.Audio).OrderBy(e => e.Id).ToListAsync();
            foreach (var role in roles)
            {
                var existing = links.FirstOrDefault(r => r.ToEntry == role.Id);
                if (existing != null) existing.ToEntryNavigation = role;
                else links.Add(new EntryRelation { FromEntry = game.Id, FromEntryNavigation = game,
                    ToEntry = role.Id, ToEntryNavigation = role });
                linked.Add(role.Id);
            }
        }
        var edits = await mine.Where(e => linked.Contains(e.EntryId.Value) &&
                (e.Operation == Operation.EstablishMain || e.Operation == Operation.EstablishAddInfor ||
                 e.Operation == Operation.EstablishAudio))
            .OrderByDescending(e => e.ApplyTime).ThenByDescending(e => e.Id).ToListAsync();
        var changesByRole = edits.Where(SectionQuery.SingleTarget).DistinctBy(e => (e.EntryId, e.Operation))
            .ToLookup(e => e.EntryId.Value);
        foreach (var link in links.Where(r => linked.Contains(r.ToEntryNavigation.Id)).ToList())
        {
            var role = link.ToEntryNavigation;
            var changes = changesByRole[role.Id];
            if (string.IsNullOrWhiteSpace(role.Name))
            {
                var main = changes.FirstOrDefault(e => e.Operation == Operation.EstablishMain);
                if (!GameRoleReviews.IsCreation(main, EntryType.Role) ||
                    !reverseLinks.TryGetValue(role.Id, out var relation) || relation.PrepositionExamineId != main.Id)
                {
                    links.Remove(link);
                    continue;
                }
            }
            foreach (var edit in changes.OrderBy(e => e.Operation))
                await _entryService.UpdateEntryDataAsync(role, edit);
        }
    }

    // 新建角色指向尚未过审的新游戏时，回放投稿人自己的待审游戏主要信息，避免角色详情页出现无名关联卡片。
    private async Task PreviewRoleGamesAsync(Entry role, string userId)
    {
        var db = _work.Db;
        using var scope = new RecordReadScope(db);
        var links = role.EntryRelationFromEntryNavigation;
        var targets = links.Where(r => r.ToEntryNavigation is { IsHidden: false } target &&
            (target.Type == EntryType.Game || string.IsNullOrWhiteSpace(target.Name))).ToList();
        if (targets.Count == 0) return;

        var ids = targets.Select(r => r.ToEntryNavigation.Id).Distinct().ToHashSet();
        var pending = db.Examines.AsNoTracking().Where(e => e.IsPassed == null && e.EntryId != null);
        var edits = await pending.Where(e => e.ApplicationUserId == userId && ids.Contains(e.EntryId.Value) &&
                e.Operation == Operation.EstablishMain && !e.Entry.IsHidden &&
                !pending.Any(other => other.EntryId == e.EntryId &&
                    other.Operation == e.Operation && other.ApplicationUserId != userId))
            .OrderByDescending(e => e.ApplyTime).ThenByDescending(e => e.Id).ToListAsync();
        var mains = edits.Where(SectionQuery.SingleTarget).DistinctBy(e => e.EntryId)
            .ToDictionary(e => e.EntryId.Value);

        foreach (var link in targets)
        {
            var game = link.ToEntryNavigation;
            var hadName = !string.IsNullOrWhiteSpace(game.Name);
            if (mains.TryGetValue(game.Id, out var main) &&
                (hadName || GameRoleReviews.IsCreation(main, EntryType.Game)))
            {
                await _entryService.UpdateEntryDataAsync(game, main);
            }
            else if (!hadName)
            {
                links.Remove(link);
            }
        }
    }

    protected override async Task PopulateRelatedAsync(EditFormResponse<EstablishEntryViewModel> response, Examine root)
    {
        var db = _work.Db;
        var data = response.Data;
        var type = response.Recovery?.Parts.EstablishMain?.Type ?? data.Main.Type;
        if (type == EntryType.Role)
        {
            response.RelatedGames = await db.Entries.AsNoTracking()
                .Where(e => e.Type == EntryType.Game && !e.IsHidden && e.Name != null &&
                    (e.EntryRelationFromEntryNavigation.Any(r => r.ToEntry == data.Id) ||
                     e.EntryRelationToEntryNavigation.Any(r => r.FromEntry == data.Id)))
                .OrderBy(e => e.Id).Select(e => new RelatedGame(e.Id, e.Name)).ToListAsync();
            return;
        }
        if (type != EntryType.Game) return;
        var names = (response.Recovery?.Parts.EstablishRelevances ?? data.Relevances).Roles
            .Select(r => r.DisplayName).ToList();
        if (names.Count != 0)
        {
            var roles = await db.Entries.AsNoTracking().Where(e => !e.IsHidden && e.Type == EntryType.Role && names.Contains(e.Name))
                .Select(e => new { e.Id, e.Name, e.DisplayName, e.Thumbnail,
                    Voices = e.EntryStaffFromEntryNavigation.Where(s => s.PositionGeneral == PositionGeneralType.CV)
                        .Select(s => s.CustomName != null && s.CustomName != "" ? s.CustomName :
                            s.ToEntryNavigation.DisplayName ?? s.Name).ToList() }).ToListAsync();
            response.RoleSummaries = roles.Select(r => new RoleSummary(r.Id, r.Name, r.DisplayName,
                r.Thumbnail, string.Join("、", r.Voices))).ToList();
        }
        if (response.Mode == EditMode.ResumeCreation &&
            GameRoleReviews.IsCreation(root, EntryType.Game))
        {
            var children = await db.Examines.AsNoTracking().Where(e => e.PrepositionExamineId == root.Id &&
                e.Operation == Operation.EstablishMain && e.IsPassed == root.IsPassed).ToListAsync();
            response.LinkedRoles = children.Where(c => GameRoleReviews.IsChild(root, c))
                .Select(c => new LinkedRole(c.EntryId.Value, c.Id, c.IsPassed == false)).ToList();
        }
    }

    [HttpPost]
    public async Task<ActionResult<GameRoleResult>> SubmitGameWithRolesAsync(GameRoleSubmission request)
    {
        var user = await _appHelper.GetAPICurrentUserAsync(HttpContext);
        if (user == null) return Unauthorized();
        if (request?.Game?.Data?.Main?.Type != EntryType.Game || request.Roles == null ||
            request.Roles.Any(x => x?.Data?.Main?.Type != EntryType.Role))
            return new GameRoleResult(false, "请检查游戏和角色的词条类型。");
        try
        {
            return await _work.RunAsync(async () =>
            {
                await _work.LockAsync<ApplicationUser>(user.Id);
                var changes = request.Roles.Prepend(request.Game).ToList();
                var ids = changes.Where(c => c.Data.Id > 0).Select(c => c.Data.Id).Order().ToList();
                if (ids.Distinct().Count() != ids.Count) return new GameRoleResult(false, "同一词条不能重复提交。");
                foreach (var id in ids) await _work.LockAsync<Entry>(id);
                return await SubmitEntriesAsync(request, user);
            }, result => result.Successful);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "游戏与角色联合提交失败。");
            return new GameRoleResult(false, "提交未完成，请核对待审记录和草稿后再试。");
        }
        finally { _parentGame = null; }
    }

    private async Task<GameRoleResult> SubmitEntriesAsync(GameRoleSubmission request, ApplicationUser user)
    {
        var db = _work.Db;
        var myApplications = db.Examines.AsNoTracking().Where(e => e.ApplicationUserId == user.Id &&
            e.Operation == Operation.EstablishMain && e.EntryId != null && e.Entry.Name == null);
        var pending = await myApplications.Where(e => e.IsPassed == null).ToListAsync();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? index = null;
        GameRoleResult Failure(string message, Operation? part = null) => new(false, message, index, part);
        var gameData = request.Game.Data;
        var gameId = checked((int)gameData.Id);
        var roleIds = new List<int>();
        Examine gameMain = null;
        Entry game = null;
        Examine previousGame = null;
        var links = gameData.Relevances?.Roles;
        if (links == null || links.Any(r => string.IsNullOrWhiteSpace(r?.DisplayName)))
            return Failure("请检查角色关联名称。", Operation.EstablishRelevances);
        var roleNames = db.Entries.AsNoTracking()
            .Where(e => e.Type == EntryType.Role && !e.IsHidden && e.Name != null)
            .Select(e => e.Name);
        await Application.Entries.EntryEditNames.PrepareReferencesAsync(roleNames, links);
        var linkedNames = links.Select(r => r.DisplayName).ToList();
        if (linkedNames.Count > 0)
        {
            var available = await db.Entries.AsNoTracking().Where(e => e.Type == EntryType.Role && !e.IsHidden &&
                linkedNames.Contains(e.Name)).Select(e => e.Name).ToListAsync();
            if (available.Count != linkedNames.Count || linkedNames.Except(available).Any())
                return Failure("关联角色有重复、已改名或不可用，请核对登场角色。", Operation.EstablishRelevances);
        }
        if (gameId > 0 && request.Roles.Any(r => r.Data.Id == 0) &&
            await SectionQuery.LockedAsync(db.Examines, gameId, user.Id, Operation.EstablishRelevances))
            return Failure("游戏关联分区正在审核，暂时无法新增角色。", Operation.EstablishRelevances);

        foreach (var change in request.Roles.Prepend(request.Game))
        {
            var model = change.Data;
            var isGame = change == request.Game;
            var id = checked((int)model.Id);
            var type = isGame ? EntryType.Game : EntryType.Role;
            if (change.Revisions == null || id < 0 || model.Main == null || model.Relevances == null ||
                model.AddInfor == null) return Failure("词条数据不完整。");
            model.Type = model.AddInfor.Type = model.Relevances.Type = type;
            var mainName = model.Main.Name?.Trim();
            if (string.IsNullOrEmpty(mainName) || !names.Add(mainName))
                return Failure("请填写不重复的唯一名称。", Operation.EstablishMain);

            if (id == 0 && (change.GroupRevision != null || change.Revisions.Count > 0) ||
                change.RecoveryId.HasValue && change.GroupRevision == null)
                return Failure("创建申请与词条状态不匹配。");
            var creating = id == 0 || change.GroupRevision != null;
            if ((creating || change.Revisions.ContainsKey(Operation.EstablishMain)) && pending.Any(e => e.EntryId != id && string.Equals(
                    GameRoleReviews.Field(e, nameof(Entry.Name))?.Trim(), mainName, StringComparison.OrdinalIgnoreCase)))
                return Failure($"已有名为「{mainName}」的待审创建申请，请查看原申请。", Operation.EstablishMain);

            _parentGame = !isGame && creating ? game : null;
            if (!isGame && !creating)
            {
                var original = await db.Entries.AsNoTracking().SingleOrDefaultAsync(e =>
                    e.Id == id && e.Type == EntryType.Role && !e.IsHidden && e.Name != null);
                if (original == null || !gameData.Relevances.Roles.Any(r => r.DisplayName == original.Name))
                    return Failure("角色关联已变化，请刷新后核对。");
            }
            if (id == 0)
            {
                foreach (var part in EditLayout.Entry.Sections)
                {
                    var validation = part.Get(model)?.Validate();
                    if (validation?.Successful != true) return Failure(validation?.Error ?? "分区内容不完整。", part.Operation);
                }
                var created = (await CreateEntryAsync(model, _parentGame, batch: true)).Value;
                if (created?.Successful != true || !int.TryParse(created.Error, out id))
                    return Failure(created?.Error ?? "创建词条失败。");
            }
            else
            {
                if (creating)
                {
                    var source = await myApplications.Where(e => e.EntryId == id).OrderByDescending(e => e.Id).FirstOrDefaultAsync();
                    if (!GameRoleReviews.IsCreation(source, type) ||
                        (change.RecoveryId.HasValue ? source.Id != change.RecoveryId || source.IsPassed != false ||
                            pending.Any(e => e.EntryId == id) : source.IsPassed != null) ||
                        (isGame ? source.PrepositionExamineId != null :
                            !GameRoleReviews.IsChild(previousGame, source) || previousGame.IsPassed != source.IsPassed))
                        return Failure("创建申请已变化，请重新加载。");
                    if (isGame)
                    {
                        previousGame = source;
                        var children = await db.Examines.AsNoTracking().Where(e => e.PrepositionExamineId == source.Id &&
                            e.Operation == Operation.EstablishMain && e.IsPassed == source.IsPassed).ToListAsync();
                        var editing = request.Roles.Where(r => r.GroupRevision != null).Select(r => r.Data.Id).ToHashSet();
                        if (children.Any(c => !GameRoleReviews.IsChild(source, c) || !editing.Contains(c.EntryId.Value)) ||
                            children.Count != editing.Count)
                            return Failure("本轮创建的角色列表已变化，请重新加载并核对草稿。");
                    }
                    else if (change.RecoveryId.HasValue && !change.Revisions.ContainsKey(Operation.EstablishRelevances))
                        return Failure("请一并恢复角色与游戏的关联。", Operation.EstablishRelevances);
                }
                Operation? failedPart = null;
                var result = await SaveBatchPartsAsync(user, change, type, part => failedPart = part);
                if (!result.Successful) return Failure(result.Error, failedPart);
            }

            if (isGame)
            {
                gameId = id;
                var published = await db.Entries.AsNoTracking().SingleAsync(e => e.Id == id);
                gameMain = await myApplications.SingleOrDefaultAsync(e => e.EntryId == id && e.IsPassed == null);
                if (gameMain == null && (string.IsNullOrWhiteSpace(published.Name) || published.Type != EntryType.Game))
                    return Failure("游戏创建状态已变化。");
                game = new Entry { Id = id, Type = EntryType.Game, Name = published.Name ?? mainName };
                index = 0;
            }
            else
            {
                if (creating && gameMain != null)
                {
                    var child = await db.Examines.SingleOrDefaultAsync(e => e.EntryId == id && e.IsPassed == null &&
                        e.ApplicationUserId == user.Id && e.Operation == Operation.EstablishMain);
                    if (child == null) return Failure("角色必须等待游戏主要信息审核。");
                    child.PrepositionExamineId = gameMain.Id;
                    if (!GameRoleReviews.IsChild(gameMain, child)) return Failure("角色审核依赖无效。");
                    await db.SaveChangesAsync();
                }
                roleIds.Add(id);
                index++;
            }
        }
        if (await db.Examines.CountAsync(e => e.ApplicationUserId == user.Id && e.IsPassed == null) > ToolHelper.MaxEditorCount)
            return new GameRoleResult(false, "超过待审核编辑数量上限，请等待审核后再提交。");
        if (gameData.Id == 0 || request.Roles.Any(r => r.Data.Id == 0))
            await _work.AfterCommitAsync(() => _userService.UpdateUserIntegral(user));
        return new GameRoleResult(true, GameId: gameId, RoleIds: roleIds);
    }
}
