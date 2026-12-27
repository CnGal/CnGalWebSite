using System.Security.Cryptography;
using System.Text.Json;
using CnGalWebSite.APIServer.Application.Examines;
using CnGalWebSite.APIServer.Application.Helper;
using CnGalWebSite.DataModel.Helper;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Base;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.APIServer.Controllers;

/// <summary>授权、回放、判等及并发控制。各领域只定义查询、投影、输入转换和差异算法。</summary>
[Authorize]
public abstract class SectionEditController<TEntity, TForm>(EditRecordUnitOfWork work, IAppHelper helper,
    IEditRecordService records, EditLayout layout) : ControllerBase
    where TEntity : class where TForm : BaseEditModel, new()
{
    protected virtual Task PopulateRelatedAsync(EditFormResponse<TForm> response, Examine root) => Task.CompletedTask;
    protected virtual bool EditingWithGame => false;
    protected sealed record Target(string Name, string Creator);
    protected abstract Task<Target> FindTargetAsync(long id);
    protected abstract IQueryable<TEntity> EditQuery(long id, Operation? part);
    protected abstract Task ReplayAsync(TEntity value, Examine record);
    protected abstract Task<BaseEditModel> ProjectAsync(TEntity value, Operation part);
    protected abstract Task<Result> PrepareAsync(TEntity value, BaseEditModel input);
    protected abstract List<KeyValuePair<object, Operation>> Differences(TEntity before, TEntity after, bool creating);
    protected virtual Task<bool> CanEditAsync(ApplicationUser user, long id) => Task.FromResult(true);

    private IQueryable<Examine> History(long id) => SectionQuery.For(work.Db.Examines.AsNoTracking(), id, layout.Main);
    private sealed record Access(SectionQuery States, bool Creating, string GroupRevision);
    private async Task<Access> AuthorizeAsync(long id, ApplicationUser user, bool statesOnly, bool recover)
    {
        if (id <= 0 || await FindTargetAsync(id) is not { } target) return null;
        var creating = string.IsNullOrWhiteSpace(target.Name);
        var states = await SectionQuery.ReadAsync(work.Db.Examines, layout, id, user.Id, statesOnly);
        if (!creating)
            return await CanEditAsync(user, id) ? new(states, false, null) : null;

        var pending = states.Pending(layout.Main);
        if ((!recover && pending == null) || (typeof(TEntity) == typeof(Article) || typeof(TEntity) == typeof(Video))
            && target.Creator != user.Id) return null;

        var mains = History(id).Where(e => e.Operation == layout.Main);
        var first = await SectionQuery.Headers(mains.OrderBy(e => e.Id)).FirstOrDefaultAsync();
        if (first == null || !SectionQuery.SingleTarget(first) || first.ApplicationUserId != user.Id || first.PrepositionExamineId != null &&
            (layout != EditLayout.Entry || !await GameRoleReviews.ValidParentAsync(work.Db, first, false)) ||
            await History(id).AnyAsync(e => e.Id < first.Id || e.IsPassed == true) ||
            pending?.PrepositionExamineId != null && (layout != EditLayout.Entry || !await GameRoleReviews.ValidParentAsync(work.Db, pending, false)) ||
            states.Duplicate || states.Own.Any(e => !SectionQuery.SingleTarget(e)) ||
            states.Own.Any(e => e.Operation != layout.Main && (pending == null || e.PrepositionExamineId != pending.Id)))
            return null;
        var latest = await mains.OrderByDescending(e => e.Id).Select(e => new { e.Id, e.IsPassed }).FirstAsync();
        return new(states, true, Hash(new { layout.Domain, id, user.Id, Main = pending?.Id, latest }));
    }

    private async Task<List<Examine>> RecoveryAsync(long id, string userId, Examine selected, bool creating)
    {
        var main = selected;
        if (selected.Operation != layout.Main && selected.PrepositionExamineId is long parent)
        {
            main = await History(id).SingleOrDefaultAsync(e => e.Id == parent && e.ApplicationUserId == userId
                && e.Operation == layout.Main);
            if (main == null || !SectionQuery.SingleTarget(main) || selected.Operation == layout.Main) return null;
            if (!creating) return main.IsPassed == true && await GameRoleReviews.ValidParentAsync(work.Db, main, true) ? [selected] : null;
        }
        if (main.IsPassed != false || !creating && main.PrepositionExamineId != null) return null;
        if (!creating)
        {
            if (selected.Operation == layout.Main &&
                (await work.Db.Examines.AnyAsync(e => e.PrepositionExamineId == selected.Id) ||
                 await History(id).AnyAsync(e => e.Operation == layout.Main && e.IsPassed == true && e.Id > selected.Id)
                 && !await History(id).AnyAsync(e => e.Operation == layout.Main && e.Id < selected.Id)))
                return null;
            return [selected];
        }
        if (main.Operation != layout.Main || main.PrepositionExamineId != null &&
            (layout != EditLayout.Entry || !await GameRoleReviews.ValidParentAsync(work.Db, main, false))) return null;
        var children = work.Db.Examines.AsNoTracking().Where(e => e.PrepositionExamineId == main.Id);
        var group = await History(id).Where(e => e.PrepositionExamineId == main.Id && e.ApplicationUserId == userId
            && e.IsPassed == false).ToListAsync();
        var count = await children.CountAsync();
        if (group.Count != count)
        {
            if (layout != EditLayout.Entry) return null;
            var linked = await children.Where(e => e.EntryId != id).ToListAsync();
            if (group.Count + linked.Count != count || linked.Any(e => e.IsPassed != false || !GameRoleReviews.IsChild(main, e))) return null;
        }
        group.Insert(0, main);
        if (group.Any(e => !SectionQuery.SingleTarget(e) || !layout.Sections.Any(s => s.Operation == e.Operation)) ||
            group.Select(e => e.Operation).Distinct().Count() != group.Count) return null;
        return group;
    }

    [HttpGet("{id:long}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<EditFormResponse<TForm>>> GetEditFormAsync(long id, [FromQuery] long? reEditId = null,
        [FromQuery] bool statesOnly = false)
    {
        using var scope = new RecordReadScope(work.Db);
        var user = await helper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
        if (user == null) return Unauthorized();
        await using var snapshot = work.Db.Database.CurrentTransaction == null ? await work.Db.Database.BeginTransactionAsync() : null;
        var access = await AuthorizeAsync(id, user, statesOnly, reEditId.HasValue);
        if (access == null) return NotFound();
        var response = new EditFormResponse<TForm>
        {
            Mode = access.Creating ? EditMode.ResumeCreation : EditMode.Existing, GroupRevision = access.GroupRevision
        };
        var states = access.States;
        List<Examine> group = null;
        if (reEditId.HasValue)
        {
            var selectedQuery = History(id).Where(e => e.Id == reEditId && e.ApplicationUserId == user.Id);
            var selected = statesOnly
                ? await SectionQuery.Headers(selectedQuery).SingleOrDefaultAsync()
                : await selectedQuery.SingleOrDefaultAsync();
            if (selected == null || !layout.Sections.Any(s => s.Operation == selected.Operation) ||
                !SectionQuery.SingleTarget(selected)) return NotFound();
            if (selected.IsPassed != false) return Conflict(Fail("RECORD_CHANGED", "这条记录已不处于驳回状态。"));
            if (!statesOnly)
            {
                group = await RecoveryAsync(id, user.Id, selected, access.Creating);
                if (group == null) return Conflict(Fail("INVALID_GROUP", "创建记录已失效或前置关系异常，请进入普通编辑。"));
                response.Recovery = new()
                {
                    RecordId = selected.Id, MainRecordId = access.Creating ? group[0].Id : null,
                    Comments = group[0].Comments, Note = selected.Note, Targets = group.Select(e => e.Operation).ToList()
                };
            }
        }
        if (statesOnly)
        {
            response.Sections = layout.Sections.Select(s => new EditSectionState(s.Operation, states[s.Operation])).ToList();
            return response;
        }

        var official = await EditQuery(id, null).AsSplitQuery().SingleAsync();
        var current = official;
        if (states.Editable.Any())
        {
            current = await EditQuery(id, null).AsSplitQuery().SingleAsync();
            foreach (var part in layout.Sections)
                if (states[part.Operation] == EditState.Preview)
                    await ReplayAsync(current, states.Pending(part.Operation));
        }
        var form = response.Data = new() { Id = id };
        foreach (var part in layout.Sections)
        {
            var op = part.Operation;
            var published = await ProjectAsync(official, op);
            var value = states[op] == EditState.Locked || current == official ? published : await ProjectAsync(current, op);
            part.Set(form, value);
            response.Sections.Add(new(op, states[op], Revision(part, official, published, states.Pending(op))));
            if (states[op] == EditState.Locked && states.Pending(op) != null)
                response.Warnings.Add($"{part.Label}存在多人待审记录，暂时只读。");
        }
        form.Name = layout[layout.Main].Get(form).Name;
        if (form is EstablishEntryViewModel entry) entry.Type = entry.Main.Type;
        if (group != null)
        {
            await RecoverPartsAsync(response, group, states);
            if (access.Creating && current is Entry template && response.Recovery.Parts.EstablishMain is { } restored &&
                template.Type != restored.Type)
            {
                template.Type = restored.Type;
                foreach (var dependent in new[] { Operation.EstablishAddInfor, Operation.EstablishRelevances, Operation.EstablishTags })
                    if (states[dependent] == EditState.Normal && !response.Recovery.Targets.Contains(dependent))
                        layout[dependent].Set(form, await ProjectAsync(current, dependent));
            }
        }
        await PopulateRelatedAsync(response, states.Pending(layout.Main) ?? group?.FirstOrDefault());
        return response;
    }

    private async Task RecoverPartsAsync(EditFormResponse<TForm> response, List<Examine> group, SectionQuery states)
    {
        var id = response.Data.Id;
        var candidate = await EditQuery(id, null).AsSplitQuery().SingleAsync();
        var earliest = group.Min(e => e.ApplyTime);
        var updates = await History(id).Where(e => e.IsPassed == true && e.PassedTime >= earliest)
            .Select(e => e.Operation).Distinct().ToListAsync();
        foreach (var record in group)
        {
            var part = layout[record.Operation];
            if (states[record.Operation] == EditState.Locked)
            {
                response.Warnings.Add($"{part.Label}已锁定，本次未恢复该部分。");
                continue;
            }
            try
            {
                var restored = await RecoveryRecord.ReadAsync(work.Db, part, record);
                await ReplayAsync(candidate, restored);
                var value = await ProjectAsync(candidate, record.Operation);
                if (record.Operation == layout.Main && string.IsNullOrWhiteSpace(value.Name)) throw new InvalidDataException();
                part.Write(response.Recovery.Parts, value);
                if (updates.Contains(record.Operation))
                    response.Warnings.Add($"{part.Label}在提交后已有更新，请与当前版本对照。");
            }
            catch (Exception ex) when (ex is InvalidDataException or Newtonsoft.Json.JsonException or FormatException
                or OverflowException or InvalidCastException or ArgumentException or NullReferenceException)
            {
                response.Warnings.Add($"{part.Label}记录格式或关联已失效，未恢复，保留当前版本。");
            }
        }
    }

    protected async Task<ActionResult<T>> ReadPartAsync<T>(long id, Operation operation) where T : BaseEditModel
    {
        using var scope = new RecordReadScope(work.Db);
        var user = await helper.GetAPICurrentUserAsync(HttpContext, createIfMissing: false);
        if (user == null) return Unauthorized();
        var access = await AuthorizeAsync(id, user, false, false);
        if (access == null) return NotFound();
        if (access.States[operation] == EditState.Locked)
        {
            if (layout != EditLayout.Entry) return NotFound();
            return Conflict(Fail("SECTION_LOCKED", layout[operation].Label + "有其他用户的修改正在审核，请审核完成后重试"));
        }
        var entity = await EditQuery(id, operation).AsSplitQuery().SingleAsync();
        if (operation is Operation.EstablishAddInfor or Operation.EstablishRelevances or Operation.EstablishTags &&
            access.States[layout.Main] == EditState.Preview)
            await ReplayAsync(entity, access.States.Pending(layout.Main));
        if (access.States.Pending(operation) is { } pending) await ReplayAsync(entity, pending);
        return (T)await ProjectAsync(entity, operation);
    }

    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private string Revision(EditSection part, TEntity original, BaseEditModel published, Examine pending)
    {
        var fields = RevisionFields(part, original, published);
        return Hash(new { part.Operation, fields, pending?.Id, pending?.Context, pending?.Version });
    }

    protected virtual object RevisionFields(EditSection part, TEntity original, BaseEditModel published)
    {
        var fields = JsonSerializer.SerializeToNode(published, part.ModelType).AsObject();
        fields.Remove(nameof(BaseEditModel.Note));
        if (part.Operation != layout.Main)
        {
            fields.Remove(nameof(BaseEditModel.Name));
            fields.Remove("Type");
        }
        return fields;
    }

    private static Result Fail(string code, string error) => new() { Code = code, Error = error };
    private Result PendingUnchanged() => Fail("PENDING_UNCHANGED",
        "提交值与正式版本相同，原待审稿仍有效。如需移除请使用撤销入口。" +
        (layout == EditLayout.Article ? "撤销会影响整篇文章的待审内容。" : ""));
    private static Result Changed() => Fail("SECTION_CHANGED", "内容已经变化，请加载最新版本后核对草稿。");
    private static Result Locked() => Fail("SECTION_LOCKED", "其他用户的修改正在审核，暂时无法提交此分区。");

    protected async Task<ActionResult<Result>> SavePartAsync(BaseEditModel model, Operation operation)
    {
        var user = await helper.GetAPICurrentUserAsync(HttpContext);
        if (user == null) return Unauthorized();
        var version = HttpContext?.Request.Headers.IfMatch.FirstOrDefault()?.Trim('"');
        return await WriteAsync(model.Id, user, async access =>
        {
            if (access.Creating && access.States.Pending(layout.Main) == null) return Changed();
            return await SaveCoreAsync(user, access, layout[operation], model, version);
        }, false);
    }

    [HttpPost("{id:long}")]
    public async Task<ActionResult<Result>> ResumeCreationAsync(long id, ResumeCreationRequest request)
    {
        var user = await helper.GetAPICurrentUserAsync(HttpContext);
        if (user == null) return Unauthorized();
        if (request?.Parts == null || request.Revisions == null ||
            EditLayout.All.Where(l => l != layout).SelectMany(l => l.Sections).Any(s => s.Read(request.Parts) != null) ||
            request.Parts.EditUserMain != null || request.Parts.UserMainPage != null ||
            request.Parts.EditFavoriteFolderMain != null || request.Parts.EditPlayedGameMain != null)
            return BadRequest();
        return await WriteAsync(id, user, async access =>
        {
            if (!access.Creating || request.GroupRevision != access.GroupRevision) return Changed();
            if (access.States.Pending(layout.Main) == null && layout[layout.Main].Read(request.Parts) == null)
                return Fail("MAIN_REQUIRED", "请等待主要信息解锁后再提交创建申请。");
            var outcomes = new Dictionary<Operation, string>();
            // 应用制作人员或 CV 可能自动建立双向关联。先保存显式关联，再补上自动关联。
            foreach (var part in layout.Sections.OrderBy(p => p.Operation == Operation.EstablishAddInfor))
            {
                var value = part.Read(request.Parts);
                if (value == null) continue;
                if (value.Id != id || !request.Revisions.TryGetValue(part.Operation, out var version) ||
                    string.IsNullOrWhiteSpace(version)) return Changed();
                value.Note = request.Note ?? value.Note;
                var result = await SaveCoreAsync(user, access, part, value, version, request.Parts.EstablishMain?.Type);
                if (!result.Successful) return result;
                outcomes.Add(part.Operation, result.Outcome);
            }
            return outcomes.Count == 0 ? Fail("EMPTY", "没有可提交的分区。") : new Result { Successful = true, Outcomes = outcomes };
        }, true);
    }

    // Reuse per-section validation and optimistic concurrency inside the outer game transaction.
    protected Task<Result> SaveBatchPartsAsync(ApplicationUser user, GameEntryChange change, EntryType type,
        Action<Operation> submitting) =>
        WriteAsync(change.Data.Id, user, async access =>
        {
            if (change.GroupRevision != access.GroupRevision || access.Creating != (change.GroupRevision != null))
                return Changed();
            if (!access.Creating && !await work.Db.Entries.AsNoTracking().AnyAsync(e => e.Id == change.Data.Id && e.Type == type))
                return Changed();
            if (access.Creating && access.States.Pending(layout.Main) == null && !change.Revisions.ContainsKey(layout.Main))
                return Changed();
            if (change.Revisions.Keys.Any(op => !layout.Sections.Any(part => part.Operation == op))) return Changed();
            foreach (var part in layout.Sections.OrderBy(p => p.Operation == Operation.EstablishAddInfor))
            {
                if (!change.Revisions.TryGetValue(part.Operation, out var version)) continue;
                submitting(part.Operation);
                var value = part.Get(change.Data);
                if (string.IsNullOrWhiteSpace(version) || value?.Id != change.Data.Id) return Changed();
                value.Note = change.Data.Note;
                var result = await SaveCoreAsync(user, access, part, value, version, type);
                if (!result.Successful) return result;
            }
            return new Result { Successful = true };
        }, change.GroupRevision != null);

    private async Task<Result> WriteAsync(long id, ApplicationUser user, Func<Access, Task<Result>> action, bool resume)
    {
        try
        {
            long? parentGameId = typeof(TEntity) == typeof(Entry) && !EditingWithGame
                ? await GameRoleReviews.ParentGameEntryIdAsync(work.Db, id)
                : null;
            return await work.RunAsync(async () =>
            {
                if (parentGameId is long gameId && gameId != id)
                {
                    foreach (var lockId in new[] { id, gameId }.Order())
                        await work.LockAsync<TEntity>(lockId);
                }
                else
                {
                    await work.LockAsync<TEntity>(id);
                }
                var access = await AuthorizeAsync(id, user, false, resume);
                if (access?.Creating == true && layout == EditLayout.Entry && access.States.Pending(layout.Main) == null)
                {
                    var creation = await History(id)
                        .Where(e => e.Operation == layout.Main).OrderByDescending(e => e.Id).FirstOrDefaultAsync();
                    if (creation?.PrepositionExamineId != null && !await GameRoleReviews.ValidParentAsync(work.Db, creation, true)
                        && !EditingWithGame)
                        return Fail("GAME_PENDING", "所属游戏创建申请已驳回，请在所属游戏的驳回重编页一并重新提交角色。");
                }
                return access == null ? Fail("EDIT_FORBIDDEN", "对象不可用或没有编辑权限。") : await action(access);
            }, r => r.Successful);
        }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (InvalidOperationException ex) when (ex.Data.Contains("SECTION_CHANGED")) { return Changed(); }
    }

    private static bool SameMainFields(BaseEditModel submitted, BaseEditModel current)
    {
        if (submitted.GetType() != current.GetType() || submitted.Name?.Trim() != current.Name?.Trim()) return false;
        foreach (var field in current.GetType().GetProperties())
        {
            if (!field.CanWrite || field.DeclaringType == typeof(BaseEditModel)) continue;
            var left = field.GetValue(submitted);
            var right = field.GetValue(current);
            if (field.PropertyType == typeof(string))
            {
                if (((string)left ?? "") != ((string)right ?? "")) return false;
            }
            else if (!Equals(left, right)) return false;
        }
        return true;
    }

    private async Task<Result> SaveCoreAsync(ApplicationUser user, Access access, EditSection part, BaseEditModel input,
        string version, EntryType? resumedType = null)
    {
        var op = part.Operation;
        if (access.States[op] == EditState.Locked) return Locked();
        var pending = access.States.Pending(op);
        if (access.Creating && op == Operation.EstablishMain && input is EditMainViewModel main && pending != null)
        {
            if (main.Type != EntryType.Game &&
                await work.Db.Examines.AnyAsync(e => e.PrepositionExamineId == pending.Id &&
                    e.Operation == Operation.EstablishMain && e.EntryId != input.Id && e.IsPassed == null))
                return Fail("GAME_REQUIRED", "已有新角色等待此游戏审核，不能更改游戏类型。");
            if (main.Type != EntryType.Role && pending.PrepositionExamineId != null)
                return Fail("ROLE_REQUIRED", "随新游戏创建的角色在创建完成前不能更改词条类型。");
        }
        var query = EditQuery(input.Id, op).AsSplitQuery();
        var original = await query.AsTracking().SingleAsync();
        var current = original;
        if (pending != null)
        {
            using var scope = new RecordReadScope(work.Db);
            current = await query.AsNoTracking().SingleAsync();
            await ReplayAsync(current, pending);
        }
        async Task<bool> HasConflictAsync() =>
            version != null && version != Revision(part, original, await ProjectAsync(original, op), pending);
        Result Unchanged() => new() { Successful = true, Outcome = "Unchanged", Error = input.Id.ToString() };
        // 主要信息是标量表单。先按可编辑字段判等，避免原样回传的旧数据被新增的必填规则阻断。
        if (op == layout.Main && SameMainFields(input, await ProjectAsync(current, op)))
        {
            if (access.Creating && pending == null) return Fail("MAIN_REQUIRED", "请填写主要信息后再提交创建申请。");
            return Unchanged();
        }
        if (pending != null && op == layout.Main && SameMainFields(input, await ProjectAsync(original, op)))
            return await HasConflictAsync() ? Changed() : PendingUnchanged();
        var proposed = await query.AsNoTracking().SingleAsync();
        if (op == Operation.EstablishTags && proposed is Entry tagged && current is Entry baseline)
        {
            // 仅校验新增标签。类型取自已处理的创建主分区、自己的待审主分区或正式词条。
            if (pending != null) tagged.Tags = [.. baseline.Tags];
            if (resumedType.HasValue) tagged.Type = resumedType.Value;
            else if (access.States[layout.Main] == EditState.Preview)
            {
                using var scope = new RecordReadScope(work.Db);
                await ReplayAsync(proposed, access.States.Pending(layout.Main));
            }
        }
        var validation = await PrepareAsync(proposed, input);
        if (validation != null)
            return await HasConflictAsync() ? Changed() : validation;
        if (op == Operation.EstablishMain && current is Entry entry && proposed is Entry next && entry.Type != next.Type &&
            (access.States[Operation.EstablishAddInfor] == EditState.Locked ||
             access.States[Operation.EstablishRelevances] == EditState.Locked ||
             access.States[Operation.EstablishTags] == EditState.Locked)) return Locked();

        var changes = Differences(current, proposed, false);
        if (!changes.Any(e => e.Value == op))
        {
            if (op == layout.Main && access.Creating && pending == null)
                return Fail("MAIN_REQUIRED", "请填写主要信息后再提交创建申请。");
            return Unchanged();
        }
        if (await HasConflictAsync()) return Changed();
        if (pending != null || access.Creating && op == layout.Main)
            changes = Differences(original, proposed, access.Creating && op == layout.Main);
        if (!changes.Any(e => e.Value == op))
            return PendingUnchanged();
        if (input.Validate() is { Successful: false } invalid) return invalid;
        var applied = await records.CheckUserExaminePermission(original, user);
        if (applied && access.Creating && layout == EditLayout.Entry &&
            access.States.Pending(layout.Main) is { PrepositionExamineId: not null } pendingMain &&
            !await GameRoleReviews.ValidParentAsync(work.Db, pendingMain, true))
            return Fail("GAME_PENDING", "请先通过所属游戏的主要信息审核，再直接发布该角色。");
        if (applied && access.Creating && layout == EditLayout.Entry && op != layout.Main &&
            original is Entry { Name: null })
            return Fail("MAIN_REQUIRED", "请先通过主要信息审核，再直接发布其他分区。");
        if (!applied && pending == null && await work.Db.Examines.CountAsync(e => e.ApplicationUserId == user.Id &&
            e.IsPassed == null) > ToolHelper.MaxEditorCount)
            return Fail("EDIT_LIMIT", "当前已超过最大待审核编辑数目，请等待审核通过后继续编辑。");
        var data = changes.First(e => e.Value == op).Key;
        await records.SaveAndApplyEditRecord(original, user, data, op, input.Note, access.Creating && pending == null);
        return new Result { Successful = true, Outcome = applied ? "Applied" : "Pending", Error = input.Id.ToString() };
    }
}
