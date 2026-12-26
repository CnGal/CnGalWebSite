using CnGalWebSite.APIServer.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CnGalWebSite.UnitTest;

public class ApiMigrationTests
{
    [Test]
    public void MySqlModelMatchesMigrationSnapshot()
    {
        // 指定版本即可离线比较模型，测试不需要连接数据库。
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql("Server=127.0.0.1;Database=offline_model_check", new MySqlServerVersion(new Version(8, 3, 0)))
            .Options;
        using var db = new AppDbContext(options);
        Assert.That(db.Database.HasPendingModelChanges(), Is.False);
    }
}
