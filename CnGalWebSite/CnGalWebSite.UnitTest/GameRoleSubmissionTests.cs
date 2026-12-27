using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.MainSite.Shared.Services.Editing;
using CnGalWebSite.APIServer.Configuration;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.UnitTest;

public partial class SectionEditTests
{
    private static GameEntryChange NewEntry(string name, EntryType type = EntryType.Role) =>
        new() { Data = new() { Type = type, Main = { Name = name, DisplayName = name, Type = type },
            AddInfor = { Type = type }, Relevances = { Type = type } } };

    [Test]
    public async Task GameRoleTransactionRollsBackAndRetries()
    {
        var api = services.Get<EntriesAPIController>();
        var request = new GameRoleSubmission { Game = NewEntry("Novel", EntryType.Game),
            Roles = [NewEntry("Alice"), NewEntry("Alice")] };
        var before = await db.Entries.CountAsync();
        var failed = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(failed.RoleIndex, Is.EqualTo(1), failed.Error);
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(before));
        Assert.That(await db.Examines.CountAsync(), Is.EqualTo(1));
        request.Roles.RemoveAt(1);
        var result = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(result.Successful, Is.True, result.Error);
        var records = await db.Examines.AsNoTracking().Where(x => x.IsPassed == null).ToListAsync();
        var game = records.Single(x => x.EntryId == result.GameId && x.Operation == Operation.EstablishMain);
        var role = records.Single(x => x.EntryId == result.RoleIds.Single() && x.Operation == Operation.EstablishMain);
        Assert.That(role.PrepositionExamineId, Is.EqualTo(game.Id));
        Assert.That(records.Single(x => x.EntryId == role.EntryId && x.Operation == Operation.EstablishRelevances).PrepositionExamineId, Is.EqualTo(role.Id));
        Assert.That((await api.GetEditFormAsync(result.GameId)).Value!.LinkedRoles.Single().Id, Is.EqualTo(role.EntryId));
        Assert.That((await api.GetEditFormAsync(role.EntryId!.Value)).Value!.Data.Main.Name, Is.EqualTo("Alice"));
        Assert.That((await api.SubmitGameWithRolesAsync(request)).Value!.Successful, Is.False);
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(before + 2));
        var revoked = await api.RevokeExamine(new() { Id = result.GameId, ExamineType = Operation.EstablishMain });
        Assert.That(revoked.Value!.Successful, Is.True);
        Assert.That(await db.Examines.CountAsync(), Is.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GameRoleReviewTreeKeepsExistingRoleIndependent(bool approve)
    {
        db.Add(new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" });
        db.Entries.Add(new() { Id = 120, Type = EntryType.Role, Name = "Existing", DisplayName = "Existing" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var existing = (await api.GetEditFormAsync(120)).Value!;
        existing.Data.Main.BriefIntroduction = "Changed";
        var request = new GameRoleSubmission { Game = NewEntry("Novel", EntryType.Game),
            Roles = [NewEntry("Alice"), new() { Data = existing.Data, Revisions = existing.Sections
                .Where(s => s.Operation == Operation.EstablishMain).ToDictionary(s => s.Operation, s => s.Revision) }] };
        request.Game.Data.Relevances.Roles.Add(new() { DisplayName = "Existing" });
        var result = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(result.Successful, Is.True, result.Error);
        var roleId = result.RoleIds[0];
        var records = await db.Examines.AsNoTracking().Where(e => e.IsPassed == null).ToListAsync();
        var game = records.Single(e => e.EntryId == result.GameId && e.Operation == Operation.EstablishMain);
        var role = records.Single(e => e.EntryId == roleId && e.Operation == Operation.EstablishMain);
        var link = records.Single(e => e.EntryId == roleId && e.Operation == Operation.EstablishRelevances);
        Assert.That(records.Single(e => e.EntryId == 120).PrepositionExamineId, Is.Null);
        db.ChangeTracker.Clear();
        var reviewer = RecordReviewRegressionTests.ApprovalServices(db, user).Get<ExaminesAPIController>();
        async Task Review(long id, bool pass, bool success = true)
        {
            db.ChangeTracker.Clear();
            var outcome = (await reviewer.ProcAsync(new() { Id = id, IsPassed = pass, Comments = "Review" })).Value!;
            Assert.That(outcome.Successful, Is.EqualTo(success), outcome.Error);
            db.ChangeTracker.Clear();
        }
        await Review(role.Id, true, false);
        await Review(game.Id, approve);
        Assert.That((await db.Examines.AsNoTracking().SingleAsync(x => x.EntryId == 120)).IsPassed, Is.Null);
        if (approve)
        {
            await Review(link.Id, true, false);
            await Review(role.Id, true);
            await Review(link.Id, true);
            Assert.That(await db.EntryRelations.AnyAsync(r => r.FromEntry == roleId && r.ToEntry == result.GameId), Is.True);
            Assert.That(await db.EntryRelations.AnyAsync(r => r.ToEntry == roleId && r.FromEntry == result.GameId), Is.True);
        }
        else
        {
            Assert.That(await db.Examines.Where(e => e.EntryId == roleId).AllAsync(e => e.IsPassed == false), Is.True);
            var gameRecovery = (await api.GetEditFormAsync(result.GameId, game.Id)).Value!;
            Assert.That(gameRecovery.LinkedRoles.Single().MainRecordId, Is.EqualTo(role.Id));
            var roleRecovery = (await api.GetEditFormAsync(roleId, role.Id)).Value!;
            Assert.That(roleRecovery.Recovery.Parts.EstablishMain.Name, Is.EqualTo("Alice"));
            var draft = GameRoleDraft.From(new() { Data = roleRecovery.Data, Form = roleRecovery }, null);
            var retry = new GameRoleSubmission { Game = new()
            {
                Data = gameRecovery.Data, GroupRevision = gameRecovery.GroupRevision, RecoveryId = game.Id,
                Revisions = gameRecovery.Sections.Where(s => gameRecovery.Recovery.Targets.Contains(s.Operation))
                    .ToDictionary(s => s.Operation, s => s.Revision)
            }, Roles = [draft.Change()] };
            foreach (var part in EditLayout.Entry.Sections)
                if (part.Read(gameRecovery.Recovery.Parts) is { } restored) part.Set(retry.Game.Data, restored);
            retry.Game.Data.Main.BriefIntroduction = "Fixed";
            var saved = (await api.SubmitGameWithRolesAsync(retry)).Value!;
            Assert.That(saved.Successful, Is.True, saved.Error);
            var restoredGame = (await api.GetEditFormAsync(result.GameId)).Value!;
            Assert.That(restoredGame.LinkedRoles.Single().Id, Is.EqualTo(roleId));
            Assert.That(restoredGame.LinkedRoles.Single().MainRecordId, Is.GreaterThan(role.Id));
            Assert.That(await db.Examines.AnyAsync(e => e.EntryId == roleId && e.IsPassed == null &&
                e.Operation == Operation.EstablishRelevances && e.PrepositionExamineId == restoredGame.LinkedRoles.Single().MainRecordId), Is.True);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GameRoleOnPublishedGameDoesNotWaitForGameEdits(bool editor)
    {
        db.Add(new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, editor).Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(42)).Value!;
        form.Data.Main.BriefIntroduction = "Edited";
        var request = new GameRoleSubmission { Game = new() { Data = form.Data, Revisions = form.Sections
            .Where(s => s.Operation == Operation.EstablishMain).ToDictionary(s => s.Operation, s => s.Revision) },
            Roles = [NewEntry("Bob")] };
        var saved = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(saved.Successful, Is.True, saved.Error);
        var id = saved.RoleIds.Single();
        var main = await db.Examines.AsNoTracking().SingleAsync(e => e.EntryId == id && e.Operation == Operation.EstablishMain);
        Assert.That(main.PrepositionExamineId, Is.Null);
        Assert.That(main.IsPassed, Is.EqualTo(editor ? true : (bool?)null));
        if (editor)
            Assert.That(await db.EntryRelations.AnyAsync(r => r.FromEntry == 42 && r.ToEntry == id), Is.True);
    }

    [Test]
    public async Task GameRoleVersionConflictRollsBackNewEntries()
    {
        db.Entries.Add(new() { Id = 120, Type = EntryType.Role, Name = "Existing", DisplayName = "Existing" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var form = (await api.GetEditFormAsync(120)).Value!;
        form.Data.Main.BriefIntroduction = "Edited";
        var request = new GameRoleSubmission { Game = NewEntry("Novel", EntryType.Game),
            Roles = [NewEntry("Bob"), new() { Data = form.Data, Revisions = { [Operation.EstablishMain] = "stale" } }] };
        request.Game.Data.Relevances.Roles.Add(new() { DisplayName = "Existing" });
        var saved = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(saved.Successful, Is.False);
        Assert.That(saved.RoleIndex, Is.EqualTo(1));
        Assert.That(await db.Examines.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task GameRolePendingEditPreservesDependenciesAndCannotMoveToAnotherGame()
    {
        var api = services.Get<EntriesAPIController>();
        var first = (await api.SubmitGameWithRolesAsync(new()
            { Game = NewEntry("Novel", EntryType.Game), Roles = [NewEntry("Alice")] })).Value!;
        var role = (await api.GetEditFormAsync(first.RoleIds.Single())).Value!;
        var draft = GameRoleDraft.From(new() { Data = role.Data, Form = role }, null);
        draft.Data.Main.BriefIntroduction = "Updated";
        var game = (await api.GetEditFormAsync(first.GameId)).Value!;
        game.Data.Main.BriefIntroduction = "Updated";
        var request = new GameRoleSubmission { Game = new() { Data = game.Data, GroupRevision = game.GroupRevision,
            Revisions = game.Sections.Where(s => s.Operation == Operation.EstablishMain)
                .ToDictionary(s => s.Operation, s => s.Revision) }, Roles = [draft.Change()] };
        var saved = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(saved.Successful, Is.True, saved.Error);
        Assert.That((await api.GetEditFormAsync(first.GameId)).Value!.LinkedRoles.Single().Id, Is.EqualTo(draft.Data.Id));
        Assert.That((await api.GetEditFormAsync(draft.Data.Id)).Value!.Data.Main.BriefIntroduction, Is.EqualTo("Updated"));
        var unrelated = (await api.GetEditFormAsync(42)).Value!;
        request.Game = new() { Data = unrelated.Data, RecoveryId = await db.Examines.Where(e =>
            e.EntryId == first.GameId && e.Operation == Operation.EstablishMain).Select(e => e.Id).SingleAsync() };
        Assert.That((await api.SubmitGameWithRolesAsync(request)).Value!.Successful, Is.False);
        request.Game.RecoveryId = null;
        Assert.That((await api.SubmitGameWithRolesAsync(request)).Value!.Successful, Is.False);
    }

    [Test]
    public async Task GameRoleLinkOnlyAndUnlinkKeepSharedProfile()
    {
        db.AddRange(new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" },
            new Entry { Id = 120, Name = "Alice", DisplayName = "Alice", Type = EntryType.Role });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, true).Get<EntriesAPIController>();
        async Task Link(int id, bool add)
        {
            var form = (await api.GetEditFormAsync(id)).Value!;
            if (add) form.Data.Relevances.Roles.Add(new() { DisplayName = "Alice" });
            else form.Data.Relevances.Roles.Clear();
            var saved = (await api.SubmitGameWithRolesAsync(new()
            {
                Game = new() { Data = form.Data, Revisions = form.Sections.Where(s => s.Operation == Operation.EstablishRelevances)
                    .ToDictionary(s => s.Operation, s => s.Revision) }
            })).Value!;
            Assert.That(saved.Successful, Is.True, saved.Error);
            db.ChangeTracker.Clear();
        }
        await Link(42, true);
        await Link(43, true);
        Assert.That((await api.GetEditFormAsync(42)).Value!.RoleSummaries.Single().Id, Is.EqualTo(120));
        Assert.That((await api.GetEditFormAsync(120)).Value!.RelatedGames.Select(g => g.Id), Is.EquivalentTo(new[] { 42, 43 }));
        await Link(42, false);
        var role = (await api.GetEditFormAsync(120)).Value!;
        Assert.That(role.Data.Main.Name, Is.EqualTo("Alice"));
        Assert.That(role.RelatedGames.Single().Id, Is.EqualTo(43));
    }

    [Test]
    public async Task GameRoleCannotBypassLockedGameRelation()
    {
        db.Add(Record(EditLayout.Entry, Operation.EstablishRelevances, false));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var game = (await api.GetEditFormAsync(42)).Value!;
        var saved = (await api.SubmitGameWithRolesAsync(new()
            { Game = new() { Data = game.Data }, Roles = [NewEntry("Bob")] })).Value!;
        Assert.That(saved.Successful, Is.False);
        Assert.That(saved.Part, Is.EqualTo(Operation.EstablishRelevances));
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task GameRoleDirectPublicationRollsBackOnLastInvalidRole()
    {
        db.Add(new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = Services(db, user, true).Get<EntriesAPIController>();
        var request = new GameRoleSubmission { Game = NewEntry("Novel", EntryType.Game),
            Roles = [NewEntry("Alice"), NewEntry("Game")] };
        var failed = (await api.SubmitGameWithRolesAsync(request)).Value!;
        Assert.That(failed.RoleIndex, Is.EqualTo(1), failed.Error);
        Assert.That(await db.Entries.CountAsync(), Is.EqualTo(2));
        Assert.That(await db.Examines.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.EntryRelations.AnyAsync(), Is.False);
    }

    [Test]
    public async Task GameRoleRejectionAfterGameApprovalOnlyRejectsThatRole()
    {
        var api = services.Get<EntriesAPIController>();
        var result = (await api.SubmitGameWithRolesAsync(new()
            { Game = NewEntry("Novel", EntryType.Game), Roles = [NewEntry("Alice"), NewEntry("Bob")] })).Value!;
        Assert.That(result.Successful, Is.True, result.Error);
        var reviewer = RecordReviewRegressionTests.ApprovalServices(db, user).Get<ExaminesAPIController>();
        async Task Review(int entryId, bool pass)
        {
            db.ChangeTracker.Clear();
            var main = await db.Examines.SingleAsync(e => e.EntryId == entryId && e.Operation == Operation.EstablishMain);
            var outcome = (await reviewer.ProcAsync(new() { Id = main.Id, IsPassed = pass, Comments = "Review" })).Value!;
            Assert.That(outcome.Successful, Is.True, outcome.Error);
        }
        await Review(result.GameId, true);
        await Review(result.RoleIds[0], false);
        Assert.That(await db.Examines.Where(e => e.EntryId == result.RoleIds[0]).AllAsync(e => e.IsPassed == false), Is.True);
        Assert.That(await db.Examines.Where(e => e.EntryId == result.RoleIds[1]).AllAsync(e => e.IsPassed == null), Is.True);
        await Review(result.RoleIds[1], true);
        Assert.That(await db.Entries.AnyAsync(e => e.Id == result.RoleIds[1] && e.Name == "Bob"), Is.True);
    }

    [Test]
    public async Task GameRoleStandalonePendingEditPreservesParentLinkAndDependency()
    {
        db.Add(new ApplicationUser { Id = new AutomationUsersOptions().ExamineAdminId, UserName = "Automation" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var api = services.Get<EntriesAPIController>();
        var created = (await api.SubmitGameWithRolesAsync(new()
            { Game = NewEntry("Novel", EntryType.Game), Roles = [NewEntry("Alice")] })).Value!;
        Assert.That(created.Successful, Is.True, created.Error);
        var roleId = created.RoleIds.Single();

        // 1. 独立编辑待审角色：修改头像、新增关联外链与相册，同时不应出现空白游戏关联项
        var form = (await api.GetEditFormAsync(roleId)).Value!;
        Assert.That(form.Data.Relevances.Games, Is.Empty);
        form.Data.Main.Thumbnail = "https://image.cngal.org/avatar.png";
        form.Data.Relevances.others.Add(new() { DisplayName = "官网", Link = "https://example.com" });
        form.Data.Images.Images.Add(new() { Image = "https://image.cngal.org/cg.png", Note = "立绘" });
        var resume = new ResumeCreationRequest
        {
            GroupRevision = form.GroupRevision,
            Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision),
            Parts = new()
            {
                EstablishMain = form.Data.Main,
                EstablishAddInfor = form.Data.AddInfor,
                EstablishMainPage = form.Data.MainPage,
                EstablishImages = form.Data.Images,
                EstablishRelevances = form.Data.Relevances,
                EstablishTags = form.Data.Tags,
                EstablishAudio = form.Data.Audio,
                EstablishWebsite = form.Data.Website
            }
        };
        var saved = (await api.ResumeCreationAsync(roleId, resume)).Value!;
        Assert.That(saved.Successful, Is.True, saved.Error);
        Assert.That(saved.Outcomes[Operation.EstablishMain], Is.EqualTo("Pending"));
        Assert.That(saved.Outcomes[Operation.EstablishRelevances], Is.EqualTo("Pending"));
        Assert.That(saved.Outcomes[Operation.EstablishImages], Is.EqualTo("Pending"));
        Assert.That(saved.Outcomes[Operation.EstablishAudio], Is.EqualTo("Unchanged"));

        var gameMain = await db.Examines.AsNoTracking().SingleAsync(e =>
            e.EntryId == created.GameId && e.Operation == Operation.EstablishMain && e.IsPassed == null);
        var roleMain = await db.Examines.AsNoTracking().SingleAsync(e =>
            e.EntryId == roleId && e.Operation == Operation.EstablishMain && e.IsPassed == null);
        var roleRel = await db.Examines.AsNoTracking().SingleAsync(e =>
            e.EntryId == roleId && e.Operation == Operation.EstablishRelevances && e.IsPassed == null);
        var roleImg = await db.Examines.AsNoTracking().SingleAsync(e =>
            e.EntryId == roleId && e.Operation == Operation.EstablishImages && e.IsPassed == null);
        Assert.That(roleMain.PrepositionExamineId, Is.EqualTo(gameMain.Id));
        Assert.That(roleRel.PrepositionExamineId, Is.EqualTo(roleMain.Id));
        Assert.That(roleImg.PrepositionExamineId, Is.EqualTo(roleMain.Id));

        // 2. 游戏过审前禁止把随游戏创建的角色改类型
        var reloaded = (await api.GetEditFormAsync(roleId)).Value!;
        Assert.That(reloaded.Data.Main.Thumbnail, Is.EqualTo("https://image.cngal.org/avatar.png"));
        reloaded.Data.Main.Type = EntryType.Staff;
        var badType = (await api.ResumeCreationAsync(roleId, new()
        {
            GroupRevision = reloaded.GroupRevision,
            Revisions = { [Operation.EstablishMain] = reloaded.Sections.Single(s => s.Operation == Operation.EstablishMain).Revision },
            Parts = new() { EstablishMain = reloaded.Data.Main }
        })).Value!;
        Assert.That(badType.Successful, Is.False);
        Assert.That(badType.Code, Is.EqualTo("ROLE_REQUIRED"));

        // 3. 依次通过游戏与角色审核后，头像、外链与所属游戏双向关联全部完整生效
        var reviewer = RecordReviewRegressionTests.ApprovalServices(db, user).Get<ExaminesAPIController>();
        foreach (var id in new[] { gameMain.Id, roleMain.Id, roleRel.Id, roleImg.Id })
        {
            db.ChangeTracker.Clear();
            var outcome = (await reviewer.ProcAsync(new() { Id = id, IsPassed = true, Comments = "ok" })).Value!;
            Assert.That(outcome.Successful, Is.True, outcome.Error);
        }
        db.ChangeTracker.Clear();
        var published = await db.Entries.AsNoTracking().Include(e => e.Outlinks).SingleAsync(e => e.Id == roleId);
        Assert.That(published.Thumbnail, Is.EqualTo("https://image.cngal.org/avatar.png"));
        Assert.That(published.Outlinks.Single().Name, Is.EqualTo("官网"));
        Assert.That(await db.EntryRelations.AnyAsync(r => r.FromEntry == roleId && r.ToEntry == created.GameId), Is.True);
        Assert.That(await db.EntryRelations.AnyAsync(r => r.FromEntry == created.GameId && r.ToEntry == roleId), Is.True);
    }
}
