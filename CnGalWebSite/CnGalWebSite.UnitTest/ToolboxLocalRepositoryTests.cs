using CnGalWebSite.SDK.MainSite.AspNet.Services.Toolbox;
using CnGalWebSite.SDK.MainSite.Services.Toolbox;
using Microsoft.JSInterop;
using NUnit.Framework;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class ToolboxLocalRepositoryTests
{
    [Test]
    public async Task FailedReadNeverOverwritesExistingBrowserData()
    {
        var js = new RecordingJsRuntime { BeforeInvoke = _ => throw new JSDisconnectedException("test") };
        var repository = new ToolboxLocalRepository<string>(js);

        Assert.ThrowsAsync<ToolboxStorageException>(() => repository.InsertAsync("new"));
        Assert.That(js.Calls, Is.EqualTo(new[] { "localStorage.getItem" }));

        js.BeforeInvoke = null;
        await repository.InsertAsync("retry");
        Assert.That(await repository.GetAllAsync(), Is.EqualTo(new[] { "retry" }));
        Assert.That(js.Calls.Count(call => call == "localStorage.getItem"), Is.EqualTo(2));
    }

    [Test]
    public async Task FailedWritesDoNotLeakIntoTheNextSave()
    {
        var js = new RecordingJsRuntime();
        var repository = new ToolboxLocalRepository<string>(js);
        await repository.InsertAsync("first");
        js.BeforeInvoke = _ => throw new JSException("quota");

        Assert.ThrowsAsync<ToolboxStorageException>(() => repository.InsertAsync("lost"));
        Assert.ThrowsAsync<ToolboxStorageException>(() => repository.DeleteAsync("first"));

        js.BeforeInvoke = null;
        await repository.InsertAsync("second");
        Assert.That(await repository.GetAllAsync(), Is.EqualTo(new[] { "first", "second" }));
    }
}
