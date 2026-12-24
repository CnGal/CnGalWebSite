using System.Security.Claims;
using CnGalWebSite.IdentityServer;
using IdentityServer4;
using IdentityServer4.EntityFramework;
using IdentityServer4.EntityFramework.DbContexts;
using IdentityServer4.EntityFramework.Entities;
using IdentityServer4.EntityFramework.Interfaces;
using IdentityServer4.EntityFramework.Mappers;
using IdentityServer4.EntityFramework.Options;
using IdentityServer4.EntityFramework.Services;
using IdentityServer4.EntityFramework.Stores;
using IdentityServer4.Models;
using IdentityServer4.Services;
using IdentityServer4.Stores;
using IdentityServer4.Stores.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ApiResourceModel = IdentityServer4.Models.ApiResource;
using ApiScopeModel = IdentityServer4.Models.ApiScope;
using ClientClaimModel = IdentityServer4.Models.ClientClaim;
using ClientModel = IdentityServer4.Models.Client;
using IdentityResourceModel = IdentityServer4.Models.IdentityResource;
using PersistedGrantModel = IdentityServer4.Models.PersistedGrant;
using SecretModel = IdentityServer4.Models.Secret;

namespace CnGalWebSite.UnitTest;

[TestFixture]
public class IdentityServerEntityFrameworkTests
{
    [Test]
    public void ConfigurationDbContextModelMatchesExistingMigrationSnapshot()
    {
        var migrationsAssembly = typeof(Startup).Assembly.GetName().Name!;
        var serverVersion = new MySqlServerVersion(new Version(8, 0, 32));
        var options = new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseMySql("Server=localhost;Database=ids4_test;", serverVersion, o => o.MigrationsAssembly(migrationsAssembly))
            .Options;

        using var context = new ConfigurationDbContext(options, new ConfigurationStoreOptions());
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.That(snapshot, Is.Not.Null);
        var modelInitializer = context.GetService<IModelRuntimeInitializer>();
        var snapshotModel = modelInitializer.Initialize(snapshot!.Model);

        var differ = context.GetService<IMigrationsModelDiffer>();
        var differences = differ.GetDifferences(
            snapshotModel.GetRelationalModel(),
            context.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        var nonStrategyDiffs = differences.Where(d => d is not AlterColumnOperation ac ||
            ac.ClrType != ac.OldColumn.ClrType ||
            ac.ColumnType != ac.OldColumn.ColumnType ||
            ac.MaxLength != ac.OldColumn.MaxLength ||
            ac.IsNullable != ac.OldColumn.IsNullable).ToList();

        Assert.That(nonStrategyDiffs, Is.Empty, () =>
            "ConfigurationDbContext 模型与既有迁移快照存在结构差异:\n" +
            string.Join("\n", nonStrategyDiffs.Select(d => d is AlterColumnOperation ac
                ? $"AlterColumn {ac.Table}.{ac.Name}: {ac.OldColumn.ColumnType}(len={ac.OldColumn.MaxLength},null={ac.OldColumn.IsNullable}) -> {ac.ColumnType}(len={ac.MaxLength},null={ac.IsNullable})"
                : d.GetType().Name)));

        // 同时确认所有剩余差异仅为 MySql:ValueGenerationStrategy（EF7 快照 -> EF10 Pomelo 注解差异，非实体模型差异）
        foreach (var op in differences.OfType<AlterColumnOperation>())
        {
            Assert.That(op.Name, Is.EqualTo("Id"), $"非主键列 {op.Table}.{op.Name} 出现变更");
        }
    }

    [Test]
    public void PersistedGrantDbContextModelMatchesExistingMigrationSnapshot()
    {
        var migrationsAssembly = typeof(Startup).Assembly.GetName().Name!;
        var serverVersion = new MySqlServerVersion(new Version(8, 0, 32));
        var options = new DbContextOptionsBuilder<PersistedGrantDbContext>()
            .UseMySql("Server=localhost;Database=ids4_test;", serverVersion, o => o.MigrationsAssembly(migrationsAssembly))
            .Options;

        using var context = new PersistedGrantDbContext(options, new OperationalStoreOptions());
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.That(snapshot, Is.Not.Null);
        var modelInitializer = context.GetService<IModelRuntimeInitializer>();
        var snapshotModel = modelInitializer.Initialize(snapshot!.Model);

        var differ = context.GetService<IMigrationsModelDiffer>();
        var differences = differ.GetDifferences(
            snapshotModel.GetRelationalModel(),
            context.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.That(differences, Is.Empty, () =>
            "PersistedGrantDbContext 模型与既有迁移快照存在差异:\n" +
            string.Join("\n", differences.Select(d => d.GetType().Name)));
    }

    [Test]
    public void ClientMappersRoundTripAllFieldsAndNulls()
    {
        Assert.That(((IdentityServer4.EntityFramework.Entities.Client?)null)!.ToModel(), Is.Null);
        Assert.That(((ClientModel?)null)!.ToEntity(), Is.Null);

        var expiration = new DateTime(2030, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        var model = new ClientModel
        {
            Enabled = false,
            ClientId = "cngal-test-client",
            ProtocolType = "oidc",
            ClientSecrets = { new SecretModel("secret-hash", "desc", expiration) { Type = "SharedSecret" } },
            RequireClientSecret = false,
            ClientName = "CnGal Client",
            Description = "Client Description",
            ClientUri = "https://www.cngal.org",
            LogoUri = "https://image.cngal.org/logo.png",
            RequireConsent = true,
            AllowRememberConsent = false,
            AlwaysIncludeUserClaimsInIdToken = true,
            AllowedGrantTypes = GrantTypes.CodeAndClientCredentials,
            RequirePkce = true,
            AllowPlainTextPkce = true,
            RequireRequestObject = true,
            AllowAccessTokensViaBrowser = true,
            RedirectUris = { "https://www.cngal.org/signin-oidc" },
            PostLogoutRedirectUris = { "https://www.cngal.org/signout-callback-oidc" },
            FrontChannelLogoutUri = "https://www.cngal.org/front-logout",
            FrontChannelLogoutSessionRequired = false,
            BackChannelLogoutUri = "https://www.cngal.org/back-logout",
            BackChannelLogoutSessionRequired = false,
            AllowOfflineAccess = true,
            AllowedScopes = { "openid", "profile", "CnGalAPI" },
            IdentityTokenLifetime = 600,
            AllowedIdentityTokenSigningAlgorithms = { "RS256", "PS256", "RS256" },
            AccessTokenLifetime = 7200,
            AuthorizationCodeLifetime = 120,
            ConsentLifetime = 900,
            AbsoluteRefreshTokenLifetime = 86400,
            SlidingRefreshTokenLifetime = 43200,
            RefreshTokenUsage = TokenUsage.ReUse,
            UpdateAccessTokenClaimsOnRefresh = true,
            RefreshTokenExpiration = TokenExpiration.Sliding,
            AccessTokenType = AccessTokenType.Reference,
            EnableLocalLogin = false,
            IdentityProviderRestrictions = { "GitHub", "QQ" },
            IncludeJwtId = true,
            Claims = { new ClientClaimModel("role", "Admin") },
            AlwaysSendClientClaims = true,
            ClientClaimsPrefix = "cngal_",
            PairWiseSubjectSalt = "salt-123",
            AllowedCorsOrigins = { "https://www.cngal.org" },
            Properties = { ["env"] = "prod", ["owner"] = "cngal" },
            UserSsoLifetime = 1800,
            UserCodeType = "Numeric",
            DeviceCodeLifetime = 450
        };

        var entity = model.ToEntity();
        Assert.That(entity.AllowedIdentityTokenSigningAlgorithms, Is.EqualTo("RS256,PS256"));

        var roundTrip = entity.ToModel();
        Assert.Multiple(() =>
        {
            Assert.That(roundTrip.Enabled, Is.EqualTo(model.Enabled));
            Assert.That(roundTrip.ClientId, Is.EqualTo(model.ClientId));
            Assert.That(roundTrip.ProtocolType, Is.EqualTo(model.ProtocolType));
            Assert.That(roundTrip.ClientSecrets, Has.Count.EqualTo(1));
            Assert.That(roundTrip.ClientSecrets.First().Value, Is.EqualTo("secret-hash"));
            Assert.That(roundTrip.ClientSecrets.First().Expiration, Is.EqualTo(expiration));
            Assert.That(roundTrip.ClientSecrets.First().Expiration!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(roundTrip.RequireClientSecret, Is.EqualTo(model.RequireClientSecret));
            Assert.That(roundTrip.ClientName, Is.EqualTo(model.ClientName));
            Assert.That(roundTrip.Description, Is.EqualTo(model.Description));
            Assert.That(roundTrip.ClientUri, Is.EqualTo(model.ClientUri));
            Assert.That(roundTrip.LogoUri, Is.EqualTo(model.LogoUri));
            Assert.That(roundTrip.RequireConsent, Is.EqualTo(model.RequireConsent));
            Assert.That(roundTrip.AllowRememberConsent, Is.EqualTo(model.AllowRememberConsent));
            Assert.That(roundTrip.AlwaysIncludeUserClaimsInIdToken, Is.EqualTo(model.AlwaysIncludeUserClaimsInIdToken));
            Assert.That(roundTrip.AllowedGrantTypes, Is.EquivalentTo(model.AllowedGrantTypes));
            Assert.That(roundTrip.RequirePkce, Is.EqualTo(model.RequirePkce));
            Assert.That(roundTrip.AllowPlainTextPkce, Is.EqualTo(model.AllowPlainTextPkce));
            Assert.That(roundTrip.RequireRequestObject, Is.EqualTo(model.RequireRequestObject));
            Assert.That(roundTrip.AllowAccessTokensViaBrowser, Is.EqualTo(model.AllowAccessTokensViaBrowser));
            Assert.That(roundTrip.RedirectUris, Is.EquivalentTo(model.RedirectUris));
            Assert.That(roundTrip.PostLogoutRedirectUris, Is.EquivalentTo(model.PostLogoutRedirectUris));
            Assert.That(roundTrip.FrontChannelLogoutUri, Is.EqualTo(model.FrontChannelLogoutUri));
            Assert.That(roundTrip.FrontChannelLogoutSessionRequired, Is.EqualTo(model.FrontChannelLogoutSessionRequired));
            Assert.That(roundTrip.BackChannelLogoutUri, Is.EqualTo(model.BackChannelLogoutUri));
            Assert.That(roundTrip.BackChannelLogoutSessionRequired, Is.EqualTo(model.BackChannelLogoutSessionRequired));
            Assert.That(roundTrip.AllowOfflineAccess, Is.EqualTo(model.AllowOfflineAccess));
            Assert.That(roundTrip.AllowedScopes, Is.EquivalentTo(model.AllowedScopes));
            Assert.That(roundTrip.IdentityTokenLifetime, Is.EqualTo(model.IdentityTokenLifetime));
            Assert.That(roundTrip.AllowedIdentityTokenSigningAlgorithms, Is.EquivalentTo(new[] { "RS256", "PS256" }));
            Assert.That(roundTrip.AccessTokenLifetime, Is.EqualTo(model.AccessTokenLifetime));
            Assert.That(roundTrip.AuthorizationCodeLifetime, Is.EqualTo(model.AuthorizationCodeLifetime));
            Assert.That(roundTrip.ConsentLifetime, Is.EqualTo(model.ConsentLifetime));
            Assert.That(roundTrip.AbsoluteRefreshTokenLifetime, Is.EqualTo(model.AbsoluteRefreshTokenLifetime));
            Assert.That(roundTrip.SlidingRefreshTokenLifetime, Is.EqualTo(model.SlidingRefreshTokenLifetime));
            Assert.That(roundTrip.RefreshTokenUsage, Is.EqualTo(model.RefreshTokenUsage));
            Assert.That(roundTrip.UpdateAccessTokenClaimsOnRefresh, Is.EqualTo(model.UpdateAccessTokenClaimsOnRefresh));
            Assert.That(roundTrip.RefreshTokenExpiration, Is.EqualTo(model.RefreshTokenExpiration));
            Assert.That(roundTrip.AccessTokenType, Is.EqualTo(model.AccessTokenType));
            Assert.That(roundTrip.EnableLocalLogin, Is.EqualTo(model.EnableLocalLogin));
            Assert.That(roundTrip.IdentityProviderRestrictions, Is.EquivalentTo(model.IdentityProviderRestrictions));
            Assert.That(roundTrip.IncludeJwtId, Is.EqualTo(model.IncludeJwtId));
            Assert.That(roundTrip.Claims.Single().Type, Is.EqualTo("role"));
            Assert.That(roundTrip.Claims.Single().Value, Is.EqualTo("Admin"));
            Assert.That(roundTrip.AlwaysSendClientClaims, Is.EqualTo(model.AlwaysSendClientClaims));
            Assert.That(roundTrip.ClientClaimsPrefix, Is.EqualTo(model.ClientClaimsPrefix));
            Assert.That(roundTrip.PairWiseSubjectSalt, Is.EqualTo(model.PairWiseSubjectSalt));
            Assert.That(roundTrip.AllowedCorsOrigins, Is.EquivalentTo(model.AllowedCorsOrigins));
            Assert.That(roundTrip.Properties, Is.EquivalentTo(model.Properties));
            Assert.That(roundTrip.UserSsoLifetime, Is.EqualTo(model.UserSsoLifetime));
            Assert.That(roundTrip.UserCodeType, Is.EqualTo(model.UserCodeType));
            Assert.That(roundTrip.DeviceCodeLifetime, Is.EqualTo(model.DeviceCodeLifetime));
        });
    }

    [Test]
    public void ResourceScopeAndGrantMappersRoundTrip()
    {
        var api = new ApiResourceModel("CnGalAPI", "CnGal API")
        {
            Description = "Main API",
            Enabled = true,
            ShowInDiscoveryDocument = false,
            ApiSecrets = { new SecretModel("api-secret") },
            Scopes = { "CnGalAPI", "TaskAPI" },
            UserClaims = { "role", "name" },
            AllowedAccessTokenSigningAlgorithms = { "RS256", "ES256" },
            Properties = { ["tier"] = "core" }
        };
        var apiBack = api.ToEntity().ToModel();
        Assert.Multiple(() =>
        {
            Assert.That(apiBack.Name, Is.EqualTo("CnGalAPI"));
            Assert.That(apiBack.ShowInDiscoveryDocument, Is.False);
            Assert.That(apiBack.ApiSecrets.Single().Value, Is.EqualTo("api-secret"));
            Assert.That(apiBack.Scopes, Is.EquivalentTo(new[] { "CnGalAPI", "TaskAPI" }));
            Assert.That(apiBack.UserClaims, Is.EquivalentTo(new[] { "role", "name" }));
            Assert.That(apiBack.AllowedAccessTokenSigningAlgorithms, Is.EquivalentTo(new[] { "RS256", "ES256" }));
            Assert.That(apiBack.Properties["tier"], Is.EqualTo("core"));
        });

        var idRes = new IdentityResourceModel("openid", "OpenID", ["sub"])
        {
            Required = true,
            Emphasize = true,
            Properties = { ["k"] = "v" }
        };
        var idBack = idRes.ToEntity().ToModel();
        Assert.Multiple(() =>
        {
            Assert.That(idBack.Name, Is.EqualTo("openid"));
            Assert.That(idBack.Required, Is.True);
            Assert.That(idBack.Emphasize, Is.True);
            Assert.That(idBack.UserClaims, Is.EquivalentTo(new[] { "sub" }));
            Assert.That(idBack.Properties["k"], Is.EqualTo("v"));
        });

        var scope = new ApiScopeModel("FileAPI", "File API", ["role"])
        {
            Description = "Upload files",
            Required = true,
            Emphasize = true,
            Properties = { ["max"] = "20mb" }
        };
        var scopeBack = scope.ToEntity().ToModel();
        Assert.Multiple(() =>
        {
            Assert.That(scopeBack.Name, Is.EqualTo("FileAPI"));
            Assert.That(scopeBack.Required, Is.True);
            Assert.That(scopeBack.UserClaims, Is.EquivalentTo(new[] { "role" }));
            Assert.That(scopeBack.Properties["max"], Is.EqualTo("20mb"));
        });

        var created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var grant = new PersistedGrantModel
        {
            Key = "grant-key-1",
            Type = "refresh_token",
            SubjectId = "user-1",
            SessionId = "sess-1",
            ClientId = "client-1",
            Description = "initial",
            CreationTime = created,
            Expiration = created.AddHours(1),
            Data = "{\"token\":1}"
        };
        var grantEntity = grant.ToEntity();
        grant.Description = "updated";
        grant.ConsumedTime = created.AddMinutes(10);
        grant.UpdateEntity(grantEntity);

        var grantBack = grantEntity.ToModel();
        Assert.Multiple(() =>
        {
            Assert.That(grantBack.Description, Is.EqualTo("updated"));
            Assert.That(grantBack.CreationTime.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(grantBack.Expiration!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(grantBack.ConsumedTime!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
        });
    }

    [Test]
    public async Task ConfigurationAndOperationalStoresWorkEndToEndWithSqlite()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddIdentityServer()
            .AddConfigurationStore(opt => opt.ConfigureDbContext = b => b.UseSqlite(connection))
            .AddOperationalStore(opt =>
            {
                opt.ConfigureDbContext = b => b.UseSqlite(connection);
                opt.TokenCleanupBatchSize = 2;
            })
            .AddOperationalStoreNotification<RecordingOperationalStoreNotification>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var configDb = scope.ServiceProvider.GetRequiredService<ConfigurationDbContext>();
        var grantDb = scope.ServiceProvider.GetRequiredService<PersistedGrantDbContext>();
        await configDb.Database.EnsureCreatedAsync();
        await grantDb.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>().CreateTablesAsync();

        // Seed configuration entities via ToEntity()
        configDb.Clients.Add(new ClientModel
        {
            ClientId = "demo",
            ClientName = "Demo App",
            ClientSecrets = { new SecretModel("demo-secret".Sha256()) },
            AllowedGrantTypes = GrantTypes.Code,
            AllowedScopes = { "openid", "CnGalAPI" },
            RedirectUris = { "https://demo.cngal.org/cb" },
            AllowedCorsOrigins = { "https://demo.cngal.org" },
            Claims = { new ClientClaimModel("tier", "gold") },
            Properties = { ["k"] = "v" }
        }.ToEntity());
        configDb.IdentityResources.Add(new IdentityResources.OpenId().ToEntity());
        configDb.ApiScopes.Add(new ApiScopeModel("CnGalAPI", "CnGal API", ["role"]).ToEntity());
        configDb.ApiResources.Add(new ApiResourceModel("CnGalResource", "CnGal Resource")
        {
            Scopes = { "CnGalAPI" },
            UserClaims = { "role" }
        }.ToEntity());
        await configDb.SaveChangesAsync();

        // ClientStore
        var clientStore = scope.ServiceProvider.GetRequiredService<IClientStore>();
        var loadedClient = await clientStore.FindClientByIdAsync("demo");
        Assert.That(loadedClient, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(loadedClient!.ClientName, Is.EqualTo("Demo App"));
            Assert.That(loadedClient.AllowedScopes, Is.EquivalentTo(new[] { "openid", "CnGalAPI" }));
            Assert.That(loadedClient.AllowedCorsOrigins, Is.EquivalentTo(new[] { "https://demo.cngal.org" }));
            Assert.That(loadedClient.Claims.Single().Value, Is.EqualTo("gold"));
            Assert.That(loadedClient.Properties["k"], Is.EqualTo("v"));
        });

        // ResourceStore
        var resourceStore = scope.ServiceProvider.GetRequiredService<IResourceStore>();
        var byName = (await resourceStore.FindApiResourcesByNameAsync(["CnGalResource"])).ToList();
        var byScope = (await resourceStore.FindApiResourcesByScopeNameAsync(["CnGalAPI"])).ToList();
        var idResources = (await resourceStore.FindIdentityResourcesByScopeNameAsync(["openid"])).ToList();
        var apiScopes = (await resourceStore.FindApiScopesByNameAsync(["CnGalAPI"])).ToList();
        var allResources = await resourceStore.GetAllResourcesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(byName, Has.Count.EqualTo(1));
            Assert.That(byScope, Has.Count.EqualTo(1));
            Assert.That(idResources, Has.Count.EqualTo(1));
            Assert.That(apiScopes, Has.Count.EqualTo(1));
            Assert.That(allResources.IdentityResources, Has.Count.EqualTo(1));
            Assert.That(allResources.ApiResources, Has.Count.EqualTo(1));
            Assert.That(allResources.ApiScopes, Has.Count.EqualTo(1));
        });

        // CorsPolicyService
        var httpContextAccessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        httpContextAccessor.HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var cors = scope.ServiceProvider.GetRequiredService<ICorsPolicyService>();
        Assert.That(await cors.IsOriginAllowedAsync("https://DEMO.cngal.org"), Is.True);
        Assert.That(await cors.IsOriginAllowedAsync("https://evil.example"), Is.False);

        // PersistedGrantStore
        var grantStore = scope.ServiceProvider.GetRequiredService<IPersistedGrantStore>();
        await grantStore.StoreAsync(new PersistedGrantModel
        {
            Key = "k-active",
            Type = "refresh_token",
            SubjectId = "u1",
            SessionId = "s1",
            ClientId = "demo",
            CreationTime = DateTime.UtcNow,
            Expiration = DateTime.UtcNow.AddHours(1),
            Data = "payload-1"
        });
        await grantStore.StoreAsync(new PersistedGrantModel
        {
            Key = "k-expired",
            Type = "refresh_token",
            SubjectId = "u1",
            SessionId = "s1",
            ClientId = "demo",
            CreationTime = DateTime.UtcNow.AddHours(-2),
            Expiration = DateTime.UtcNow.AddHours(-1),
            Data = "payload-expired"
        });

        var loadedGrant = await grantStore.GetAsync("k-active");
        Assert.That(loadedGrant?.Data, Is.EqualTo("payload-1"));
        var filtered = (await grantStore.GetAllAsync(new PersistedGrantFilter { SubjectId = "u1", ClientId = "demo" })).ToList();
        Assert.That(filtered, Has.Count.EqualTo(2));
        Assert.ThrowsAsync<ArgumentException>(() => grantStore.GetAllAsync(new PersistedGrantFilter()));

        // DeviceFlowStore
        var deviceStore = scope.ServiceProvider.GetRequiredService<IDeviceFlowStore>();
        var deviceData = new DeviceCode
        {
            ClientId = "demo",
            CreationTime = DateTime.UtcNow.AddMinutes(-10),
            Lifetime = 60,
            RequestedScopes = ["openid"],
            SessionId = "dev-sess",
            Description = "cli",
            Subject = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "u1")]))
        };
        await deviceStore.StoreDeviceAuthorizationAsync("dev-code-1", "USER-1234", deviceData);
        var byUserCode = await deviceStore.FindByUserCodeAsync("USER-1234");
        var byDeviceCode = await deviceStore.FindByDeviceCodeAsync("dev-code-1");
        Assert.Multiple(() =>
        {
            Assert.That(byUserCode?.ClientId, Is.EqualTo("demo"));
            Assert.That(byDeviceCode?.SessionId, Is.EqualTo("dev-sess"));
        });

        deviceData.IsAuthorized = true;
        await deviceStore.UpdateByUserCodeAsync("USER-1234", deviceData);
        Assert.That((await deviceStore.FindByUserCodeAsync("USER-1234"))?.IsAuthorized, Is.True);

        // TokenCleanupService removes expired grant + expired device code
        var notification = new RecordingOperationalStoreNotification();
        var cleanup = new TokenCleanupService(
            scope.ServiceProvider.GetRequiredService<OperationalStoreOptions>(),
            grantDb,
            NullLogger<TokenCleanupService>.Instance,
            notification);
        await cleanup.RemoveExpiredGrantsAsync();

        Assert.Multiple(() =>
        {
            Assert.That(notification.RemovedGrantKeys, Is.EquivalentTo(new[] { "k-expired" }));
            Assert.That(notification.RemovedDeviceCodes, Is.EquivalentTo(new[] { "dev-code-1" }));
        });
        Assert.That(await grantStore.GetAsync("k-expired"), Is.Null);
        Assert.That(await grantStore.GetAsync("k-active"), Is.Not.Null);
        Assert.That(await deviceStore.FindByDeviceCodeAsync("dev-code-1"), Is.Null);
    }

    private sealed class RecordingOperationalStoreNotification : IOperationalStoreNotification
    {
        public List<string> RemovedGrantKeys { get; } = [];
        public List<string> RemovedDeviceCodes { get; } = [];

        public Task PersistedGrantsRemovedAsync(IEnumerable<IdentityServer4.EntityFramework.Entities.PersistedGrant> persistedGrants)
        {
            RemovedGrantKeys.AddRange(persistedGrants.Select(x => x.Key));
            return Task.CompletedTask;
        }

        public Task DeviceCodesRemovedAsync(IEnumerable<DeviceFlowCodes> deviceCodes)
        {
            RemovedDeviceCodes.AddRange(deviceCodes.Select(x => x.DeviceCode));
            return Task.CompletedTask;
        }
    }
}
