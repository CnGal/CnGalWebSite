using CnGalWebSite.APIServer.Controllers;
using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.DataModel.ViewModel;
using CnGalWebSite.DataModel.ViewModel.Editing;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace CnGalWebSite.UnitTest;

[TestFixture, Explicit("Set CNGAL_TEST_MYSQL to a disposable loopback MySQL instance.")]
public class SectionEditMySqlTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ConcurrentWritersObserveTheSameObjectLockAcrossContexts(bool resume)
    {
        var connection = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CNGAL_TEST_MYSQL")
            ?? throw new InvalidOperationException("请设置独立的本机 MySQL 测试实例。"));
        Assert.That(connection.Server, Is.EqualTo("127.0.0.1"));
        connection.Database = $"section_test_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseMySql(connection.ConnectionString,
            new MySqlServerVersion(new Version(8, 3, 0)), o => o.UseParameterizedCollectionMode(ParameterTranslationMode.Constant)).Options;
        await using var setup = new AppDbContext(options);
        await setup.Database.EnsureCreatedAsync();
        try
        {
            setup.AddRange(new ApplicationUser { Id = "one", UserName = "One" },
                new ApplicationUser { Id = "two", UserName = "Two" },
                new Entry { Id = 42, Name = "Original", DisplayName = "Original", MainPage = "old" });
            if (resume)
            {
                setup.AddRange(new Entry { Id = 50 }, new Examine
                {
                    Id = 77, EntryId = 50, ApplicationUserId = "one", IsPassed = false,
                    Operation = Operation.EstablishMain, ApplyTime = DateTime.UtcNow,
                    Context = """{"Items":[{"Key":"Name","Value":"First"},{"Key":"DisplayName","Value":"Title"}]}"""
                });
            }
            await setup.SaveChangesAsync();
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var started = 0;
            async Task<Result> Save(string name)
            {
                await using var db = new AppDbContext(options);
                var user = await db.Users.SingleAsync(u => u.Id == name);
                var controller = SectionEditTests.Services(db, user).Get<EntriesAPIController>();
                var form = resume ? (await controller.GetEditFormAsync(50, 77)).Value! : null;
                if (Interlocked.Increment(ref started) == 2) ready.SetResult();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
                if (form != null)
                {
                    form.Recovery.Parts.EstablishMainPage = new() { Id = 50, Context = "content" };
                    return (await controller.ResumeCreationAsync(50, new ResumeCreationRequest
                    {
                        GroupRevision = form.GroupRevision, Parts = form.Recovery.Parts,
                        Revisions = form.Sections.ToDictionary(s => s.Operation, s => s.Revision)
                    })).Value!;
                }
                return (await controller.EditMainPageAsync(new EditMainPageViewModel { Id = 42, Context = name })).Value!;
            }
            var results = await Task.WhenAll(Save("one"), Save(resume ? "one" : "two"));
            if (resume)
            {
                Assert.That(results.Count(r => r.Successful), Is.EqualTo(1));
                Assert.That(results.Count(r => r.Code == "SECTION_CHANGED"), Is.EqualTo(1));
                var group = await setup.Examines.AsNoTracking().Where(e => e.IsPassed == null).ToListAsync();
                Assert.That(group, Has.Count.EqualTo(2));
                Assert.That(group.Single(e => e.Operation == Operation.EstablishMainPage).PrepositionExamineId,
                    Is.EqualTo(group.Single(e => e.Operation == Operation.EstablishMain).Id));
                Assert.That(await setup.Entries.CountAsync(), Is.EqualTo(2));
                return;
            }
            Assert.That(results.Count(r => r.Outcome == "Pending"), Is.EqualTo(1));
            Assert.That(results.Count(r => r.Code == "SECTION_LOCKED"), Is.EqualTo(1));
            var pending = await setup.Examines.AsNoTracking().SingleAsync();

            // 当获胜者随后获得直接编辑权限，保存应复用待审记录并释放该分区的锁。
            await using var direct = new AppDbContext(options);
            var owner = await direct.Users.SingleAsync(u => u.Id == pending.ApplicationUserId);
            var editor = SectionEditTests.Services(direct, owner, true).Get<EntriesAPIController>();
            var applied = await editor.EditMainPageAsync(new EditMainPageViewModel { Id = 42, Context = "applied" });
            Assert.That(applied.Value?.Outcome, Is.EqualTo("Applied"));
            var approved = await setup.Examines.AsNoTracking().SingleAsync();
            Assert.That(approved.Id, Is.EqualTo(pending.Id));
            Assert.That(approved.IsPassed, Is.True);
            Assert.That(approved.Context, Is.EqualTo("applied"));
            Assert.That((await Save(owner.Id == "one" ? "two" : "one")).Outcome, Is.EqualTo("Pending"));
        }
        finally { await setup.Database.EnsureDeletedAsync(); }
    }
}
