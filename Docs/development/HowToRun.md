# 主站本地运行与验证

从自己的 fork 建立工作分支，在包含 `CnGalWebSite.sln` 的仓库根目录执行下面的命令（PowerShell 7、.NET 11 SDK）。先按[代码入口](../README.md)定位要改的项目，再选择最小的运行环境：编辑历史或审核页面用本地夹具；需要验证 MySQL、 API 与鉴权交互时才启动真实服务。

```powershell
dotnet build CnGalWebSite/CnGalWebSite.MainSite
dotnet build CnGalWebSite/CnGalWebSite.APIServer
```

完整构建使用 `dotnet build CnGalWebSite.sln -c Release`。仓库根目录的 `global.json` 选择已安装的 .NET 11 稳定版 SDK。需要管理数据库迁移时，在根目录运行 `dotnet tool restore`，再用 `dotnet ef --version` 确认本地工具与 EF Core 11 版本一致。

Windows 深层工作目录可能在检出 IdentityServer 迁移文件时报 `Filename too long`。优先缩短克隆路径，或在新克隆时用 `git clone -c core.longpaths=true <你的 fork URL>`，不必更改全局 Git 配置。

## 用现成样例验证编辑历史（不需要登录或 MySQL）

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter 'FullyQualifiedName~RecordHistoryServiceTests'
```

这组测试在 SQLite 内存库中构造编辑记录，验证历史版本回放，退出后不留下业务数据。

如果要看前端页面，安装 Python 3，然后启动审核用的本地模拟 API：

```powershell
python CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/examine_api.py
```

另开终端执行 `(Invoke-RestMethod http://127.0.0.1:5361/api/entries/getentryview/42).name`，应返回 `图片注释测试`。接下来按[编辑记录与审核详情验收](../../CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md#浏览器验收)的第二、第三个终端步骤启动 MainSite、运行浏览器测试。该服务只模拟指定的词条和审核接口，不实现真实的用户登录，也不是 MySQL 种子。结束时用 Ctrl+C 停止本地服务。

## 验证真实 MySQL 和登录

主站 API 和鉴权中心是两个独立的服务。准备两个独立的本地 MySQL 8 数据库，为每个服务指定它自己的库。不要把两个项目的用户表迁到同一个库。无需修改 `Program.cs` 或把地址写死在源码中：

| 启动项目 | 本地配置（`__` 为环境变量，`--` 为应用参数） | 用途 |
| --- | --- | --- |
| `CnGalWebSite.APIServer` | `ConnectionStrings__Default`、`JwtBearer__Authority`；查看样例时加 `--Mail:Account= --Mail:Password=` | 主站业务库、本地令牌颁发方；即使只读词条，也会校验邮件服务配置 |
| `CnGalWebSite.IdentityServer` | `DefaultDBConnection`、`Port` | 鉴权库连接；`Port` 是邮件服务的数字端口，不是鉴权中心的 HTTP 监听端口 |
| `CnGalWebSite.MainSite` | `MainSiteApi__BaseAddress`、`Oidc__Authority`、`Oidc__ClientId`、`Oidc__ClientSecret` | 指向本地 API，并匹配本地注册的登录客户端 |

[各服务的 Compose 示例](../../examples/compose)列出了其他配置；它们是分服务的部署模板，不是包含数据库和测试数据的一键开发环境。请把会使用的服务地址改为本地地址。API 项目还会加载本机 user-secrets；如连接了错误的库，检查是否已设置同名键。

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

### 查看样例词条

将 `ConnectionStrings__Default` 指向 `cngal_demo_site`，`JwtBearer__Authority` 和 `Oidc__Authority` 设为 `https://localhost:5001`，`MainSiteApi__BaseAddress` 设为 `http://127.0.0.1:5002/`。使用图床或定时任务时也要配置相应的本地服务地址。各服务在不同终端中运行，环境变量要在启动对应服务的终端中设置。

匿名查看词条不需要收发邮件，但 API 解析词条服务时仍会校验 `Mail`。默认邮件账号不为空；没有密码时会导致详情请求返回 500。只读联调时使用下面的命令显式清空**账号和密码**，并将 SMTP 指向回环地址。不要通过给 PowerShell 环境变量赋空串来表示这个配置：未设置和显式为空并不等价。需要测试发信时，应改用自己的测试 SMTP 配置。

以下命令统一用 `-- --urls` 指定地址。`--no-launch-profile` 不加载 `launchSettings.json`；未另设 `DOTNET_ENVIRONMENT` 或 `ASPNETCORE_ENVIRONMENT` 时默认为 `Production`。主站的 HTTPS 端口需要本机开发证书。

```powershell
# 终端 1：主站 API
dotnet run --project CnGalWebSite/CnGalWebSite.APIServer --no-launch-profile -- --urls http://127.0.0.1:5002 --Mail:Server=127.0.0.1 --Mail:Account= --Mail:Password=

# 终端 2：主站网页
dotnet run --project CnGalWebSite/CnGalWebSite.MainSite --no-launch-profile -- --urls https://localhost:5167
```

用种子输出的 ID 请求 `http://127.0.0.1:5002/api/entries/GetEntryView/{id}`，应得到 `name` 为「本地示例游戏」、`type` 为 `Game` 的 JSON。再打开 `https://localhost:5167/entries/index/{id}`，应能看到同名词条。确认这两步不需要登录，也不需要启动鉴权中心。

要继续验证真实登录，再在第三个终端为 `DefaultDBConnection` 指定 `cngal_demo_identity`，按上表设置邮件端口，并准备本地账号、人机验证和受信任的 HTTPS 开发证书。用同一份客户端密钥启动主站；种子注册的登录和登出回调分别是 `https://localhost:5167/signin-oidc` 和 `https://localhost:5167/signout-callback-oidc`。

```powershell
dotnet run --project CnGalWebSite/CnGalWebSite.IdentityServer --no-launch-profile -- --urls https://localhost:5001
```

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

## 改动完成后

用改动前的同一条路径复验：例如先用相同的词条 ID 检查详情，再用对应的编辑分块提交修改、核对审核记录，而不是仅确认页面能打开。前端改动参照[编码规范](frontend-standards.md)；历史或审核改动参照[编辑流程](entry-editing.md)。

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter 'TestCategory!=Browser&FullyQualifiedName!~ExamineBrowserTests'
```

涉及界面交互时再运行对应的浏览器用例。停止本地服务，将代码和必要文档提交到 fork 的工作分支，向上游发起 PR，写明复现步骤、通过的检查和未验证的流程。
