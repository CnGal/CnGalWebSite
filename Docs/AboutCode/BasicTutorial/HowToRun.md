# 主站本地开发：从哪一步开始？

以下命令以仓库根目录为工作目录，使用 PowerShell 和 .NET 10 SDK。开发编辑历史或审核页面可以直接使用仓库里的样例；只有需要验证真实 MySQL 或登录流程时才需要搭建后端。

## 用现成样例验证编辑历史（不需要登录或 MySQL）

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter 'FullyQualifiedName~RecordHistoryServiceTests'
```

这组测试在 SQLite 内存库中构造编辑记录，验证历史版本回放，退出后不留下业务数据。

如果要看前端页面，可以先启动审核用的本地模拟 API：

```powershell
uv run --no-project python CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/examine_api.py
```

另开终端执行 `(Invoke-RestMethod http://127.0.0.1:5361/api/entries/getentryview/42).name`，应返回 `图片注释测试`。接下来按[编辑记录与审核详情验收](../../../CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md#浏览器验收)的第二、第三个终端步骤启动 MainSite、运行浏览器测试。该服务只模拟指定的词条和审核接口，不实现真实的用户登录，也不是 MySQL 种子。结束时用 Ctrl+C 停止本地服务。

## 验证真实 MySQL 和登录

主站 API 和鉴权中心是两个独立的服务。准备两个独立的本地 MySQL 8 数据库，为每个服务指定它自己的库。不要把两个项目的用户表迁到同一个库。无需修改 `Program.cs` 或把地址写死在源码中：

| 启动项目 | 本地配置键（环境变量写法） | 用途 |
| --- | --- | --- |
| `CnGalWebSite.APIServer` | `ConnectionStrings__Default`、`JwtBearer__Authority` | 主站业务库、校验令牌的本地鉴权中心地址 |
| `CnGalWebSite.IdentityServer` | `DefaultDBConnection` | 鉴权中心的用户、客户端、授权记录共用此库 |
| `CnGalWebSite.MainSite` | `MainSiteApi__BaseAddress`、`Oidc__Authority`、`Oidc__ClientId`、`Oidc__ClientSecret` | 指向本地 API，并匹配本地注册的登录客户端 |

[各服务的 Compose 示例](../../../examples/compose)列出了其他配置；它们是分服务的部署模板，不是包含数据库和测试数据的一键开发环境。请把会使用的服务地址改为本地地址。API 项目还会加载本机 user-secrets；如连接了错误的库，检查是否已设置同名键。

### 推荐：初始化可重复使用的本地样例库

在仅供开发的本地 MySQL 8 中创建两个库 `cngal_demo_site`、`cngal_demo_identity`，为本地开发账号授予这两个库的建表、迁移及读写权限。不要复用业务库。从仓库根目录运行（以下示例使用 PowerShell 7）：

```powershell
$env:CNGAL_DEMO_DB_USER = 'cngal_demo'
$env:CNGAL_DEMO_DB_PORT = '3306'
$env:CNGAL_DEMO_DB_PASSWORD = Read-Host '本地 MySQL 开发账号密码' -MaskInput
# 仅首次运行时生成；请在本机保存这一值，之后启动 MainSite 或重跑时复用。
$env:Oidc__ClientSecret = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:Oidc__ClientId = 'cngal-local-demo'
dotnet run --file examples/local-demo/Seed.cs
```

工具只连接 `127.0.0.1` 的上述固定库，执行四个上下文的迁移，再添加授权码客户端、主站使用的身份资源与 API scopes，以及一条「本地示例游戏」。控制台输出样例词条 ID；在本地 API 的 `/api/entries/GetEntryView/{id}` 检查。对同一库重跑不会增加同名样例或轮换已有客户端密钥。它不导入生产数据，也不创建用于登录的用户。

联调时将表格里的连接字符串指向对应的样例库，`Oidc__Authority` 和 `JwtBearer__Authority` 指向自己的本地 HTTPS 鉴权中心。用受本机信任的开发证书，在 `https://localhost:5167` 启动 MainSite（`ASPNETCORE_URLS` 加 `--no-launch-profile`）；种子的登录和登出回调分别是该地址下的 `/signin-oidc` 和 `/signout-callback-oidc`。真实登录仍需要可用的本地账户及鉴权中心的人机验证配置；只测审核页面用前述模拟 API。

### 不使用样例时：手动迁移建表

配置好上述本地连接和服务配置后，在 Visual Studio 的 **NuGet 程序包管理器控制台**执行（不是普通 PowerShell）。显式指定项目与上下文，避免把鉴权表迁到主站业务库：

```powershell
Update-Database -Project CnGalWebSite.APIServer -StartupProject CnGalWebSite.APIServer -Context AppDbContext
Update-Database -Project CnGalWebSite.IdentityServer -StartupProject CnGalWebSite.IdentityServer -Context ApplicationDbContext
Update-Database -Project CnGalWebSite.IdentityServer -StartupProject CnGalWebSite.IdentityServer -Context ConfigurationDbContext
Update-Database -Project CnGalWebSite.IdentityServer -StartupProject CnGalWebSite.IdentityServer -Context PersistedGrantDbContext
```

### 为什么 `Clients` 还是空的？

- `AppDbContext` 管主站词条等业务数据，`ApplicationDbContext` 管鉴权账户；少量内置记录不等于可供浏览的游戏和编辑历史。
- `ConfigurationDbContext` 建立 `Clients`、允许的回调地址、授权范围等配置表；`PersistedGrantDbContext` 存运行时的授权记录。鉴权中心使用 EF 配置存储，启动时**不会**把 `CnGalWebSite.IdentityServer/Config.cs` 中的示例客户端写入数据库。`Clients` 表存在但没有行时，反复迁移也不会注册客户端。
- 前端只设置 `Oidc__ClientId` 不会在服务端创建客户端。使用上面的开发种子，或者为自定义主站地址注册匹配的客户端；无需复制线上数据库。
