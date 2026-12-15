#:property PublishAot=false
#:project ../../CnGalWebSite/CnGalWebSite.IdentityServer/CnGalWebSite.IdentityServer.csproj
#:project ../../CnGalWebSite/CnGalWebSite.APIServer/CnGalWebSite.APIServer.csproj

using CnGalWebSite.APIServer.Infrastructure;
using CnGalWebSite.DataModel.Model;
using CnGalWebSite.IdentityServer;
using CnGalWebSite.IdentityServer.Data;
using IdentityServer4.EntityFramework.DbContexts;
using IdentityServer4.EntityFramework.Mappers;
using IdentityServer4.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

// Only the two local demo schemas are targets; never read a host's appsettings or user-secrets.
var password = Environment.GetEnvironmentVariable("CNGAL_DEMO_DB_PASSWORD");
var secret = Environment.GetEnvironmentVariable("Oidc__ClientSecret");
if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(secret))
{
    Console.Error.WriteLine("请先设置 CNGAL_DEMO_DB_PASSWORD 和 Oidc__ClientSecret（见 HowToRun.md）。");
    return 1;
}
var connection = new MySqlConnectionStringBuilder
{
    Server = "127.0.0.1",
    Port = uint.Parse(Environment.GetEnvironmentVariable("CNGAL_DEMO_DB_PORT") ?? "3306"),
    UserID = Environment.GetEnvironmentVariable("CNGAL_DEMO_DB_USER") ?? "cngal_demo",
    Password = password,
    Database = "cngal_demo_identity"
};
var identityConnection = connection.ConnectionString;
connection.Database = "cngal_demo_site";
var siteConnection = connection.ConnectionString;
var mysql = ServerVersion.AutoDetect(identityConnection);
var services = new ServiceCollection();
services.AddLogging();
void ConfigureIdentity(DbContextOptionsBuilder b) => b.UseMySql(identityConnection, mysql,
    options => options.MigrationsAssembly(typeof(Config).Assembly.GetName().Name));
services.AddDbContext<ApplicationDbContext>(ConfigureIdentity);
services.AddIdentityServer()
    .AddConfigurationStore(options => options.ConfigureDbContext = ConfigureIdentity)
    .AddOperationalStore(options => options.ConfigureDbContext = ConfigureIdentity);
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var config = scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>();
await using var site = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySql(siteConnection, mysql).Options);

await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
await config.Database.MigrateAsync();
await scope.ServiceProvider.GetRequiredService<PersistedGrantDbContext>().Database.MigrateAsync();
await site.Database.MigrateAsync();

const string clientId = "cngal-local-demo";
const string name = "本地示例游戏";
var hasEntry = await site.Entries.AnyAsync(entry => entry.Name == name);
foreach (var resource in Config.IdentityResources)
{
    if (!await config.IdentityResources.AnyAsync(row => row.Name == resource.Name))
        config.IdentityResources.Add(resource.ToEntity());
}
var mainApi = Config.ApiScopes.Single(s => s.Name == "CnGalAPI");
foreach (var api in new[] { mainApi, new ApiScope("TaskAPI"), new ApiScope("FileAPI") })
{
    if (!await config.ApiScopes.AnyAsync(row => row.Name == api.Name))
        config.ApiScopes.Add(api.ToEntity());
}
if (!await config.Clients.AnyAsync(row => row.ClientId == clientId))
{
    config.Clients.Add(new Client
    {
        ClientId = clientId, ClientName = "CnGal 本地开发", AllowedGrantTypes = GrantTypes.Code,
        RequirePkce = true, ClientSecrets = { new Secret(secret.Sha256()) },
        RedirectUris = { "https://localhost:5167/signin-oidc" },
        PostLogoutRedirectUris = { "https://localhost:5167/signout-callback-oidc" },
        AllowedScopes = { "openid", "profile", "role", "CnGalAPI", "TaskAPI", "FileAPI" }, AllowOfflineAccess = true
    }.ToEntity());
}
await config.SaveChangesAsync();
if (!hasEntry)
{
    site.Entries.Add(new Entry { Type = EntryType.Game, Name = name, DisplayName = name, BriefIntroduction = "仅用于本地开发验证。", LastEditTime = DateTime.UtcNow });
    await site.SaveChangesAsync();
}
Console.WriteLine($"开发客户端 {clientId}；样例词条 ID：{await site.Entries.Where(e => e.Name == name).Select(e => e.Id).SingleAsync()}。已有记录和密钥不会被覆盖。");
return 0;
