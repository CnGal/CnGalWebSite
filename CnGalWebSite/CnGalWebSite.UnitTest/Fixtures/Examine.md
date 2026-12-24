# 编辑记录与审核详情验收

自动测试使用本地模拟 API，不读取生产数据，也不向真实审核接口提交操作。浏览器测试标记为 Explicit，不会随常规单元测试启动。

## 回归测试

在仓库根目录执行：

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter "FullyQualifiedName~ExaminePresentationTests|FullyQualifiedName~ExamineComparisonSdkTests|FullyQualifiedName~ExaminePreviewMapperTests|FullyQualifiedName~MainSiteSdkRegressionTests|FullyQualifiedName~MainSiteEditorStateTests|FullyQualifiedName~RecordPersistenceRegressionTests|FullyQualifiedName~RecordReviewRegressionTests|FullyQualifiedName~RecordWriteBoundaryTests|FullyQualifiedName~RecordHistoryServiceTests|FullyQualifiedName~EditRecordUnitOfWorkTests|FullyQualifiedName~RecordRawDiffTests|FullyQualifiedName~RecordTextDiffTests"
```

覆盖六类内容的全部 64 种有无组合及左右空侧、重复字段、媒体链接、单份提交、审核状态与权限矩阵、前置审核、重复提交、批注保留、记录切换与过期响应，以及五类历史重建接口和词条专属分组映射。

后端回归使用独立 SQLite 内存数据库和真实领域服务、仓储。通过同步屏障控制 8 个分块的双向两两保存及全部分块提交，并拦截 SQL 校验更新列；覆盖显式字段覆盖写入、嵌套字段与归属限制、普通更新拒绝 detached 实体、商店和积分刷新兼容性，以及 162737/162738/162739 历史夹具在概览与详情中的一致性。测试不连接生产数据库或调用外部商店接口；MySQL 特有的锁竞争需在隔离的 MySQL 环境中另行验证。

`RecordReviewRegressionTests` 覆盖周边关联直接编辑与实际审核接口的双向新增、重复提交和删除，并验证无关关系不能通过任一端转入当前分块；已发行游戏的预约配置（含通知、关联抽奖、关闭/清空配置及目标）在历史回放中完整保留。源码测试覆盖待审核、驳回与通过的词条/文章/视频正文，以及 HTML 标签、实体、换行的保留和文本安全渲染。

## 浏览器验收

需要本机安装 Microsoft Edge。以下命令分别在三个 PowerShell 终端中执行；环境变量只对第二个终端有效，不需修改配置文件。

```powershell
python CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/examine_api.py
```

```powershell
$env:MainSiteApi__BaseAddress='http://127.0.0.1:5361/'
$env:MainSiteApi__TaskApiPath='http://127.0.0.1:5361/'
$env:ImageApi__BaseAddress='http://127.0.0.1:5361/'
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ASPNETCORE_URLS='http://127.0.0.1:5167'
$env:NO_PROXY='localhost,127.0.0.1'
dotnet run --project CnGalWebSite/CnGalWebSite.MainSite --no-launch-profile
```

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter "FullyQualifiedName~ExamineBrowserTests"
```

浏览器测试启动无头 Edge，阻止访问外部站点，并在每个用例前重置本地 API 状态。覆盖 375/768/1024/1440px、浅色/深色主题、手机记录导航折叠、桌面记录导航常驻、浏览器前进后退与刷新、公开版本选择、同版本与非法范围、无效参数、零条和单条记录、前置审核与只读权限、图片失效、提交失败重试、成功返回内容中心及并发处理。

截图输出到仓库 `.cache/examine-screenshots/`。测试结束后可用 Ctrl+C 停止两个本地服务。

## 驳回重编与分区锁定

在仓库根目录运行 SQLite、SDK 和草稿回归测试。

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter "FullyQualifiedName~SectionEditTests|FullyQualifiedName~EntryEditFailureTests|FullyQualifiedName~SpaceEditNoChangeTests"
```

[SectionEditTests](../SectionEditTests.cs) 按 22 个操作验证目标分区回放、读写鉴权、锁定、本人待审稿原样提交和历史保留，并覆盖创建组重提及个人操作。[EntryEditFailureTests](../EntryEditFailureTests.cs) 检查真实 HTTP 请求体、分区版本、0/6/7/8 个请求、超时和草稿恢复。

编辑器浏览器测试复用上文的本地模拟 API。保持 5361 端口上的夹具运行，在单独的终端启动 [EditorHost](EditorHost/Program.cs)，再在另一终端运行测试。两组浏览器测试共享模拟 API，请依次运行。

```powershell
$env:NO_PROXY='localhost,127.0.0.1'
dotnet run --project CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/EditorHost --no-launch-profile
```

```powershell
$env:NO_PROXY='localhost,127.0.0.1'
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter "FullyQualifiedName~SectionEditBrowserTests"
```

测试宿主使用本机 5168 端口和测试账号，按主站页头高度和内容区留白渲染真实词条编辑页。浏览器屏蔽外网，Markdown 使用原文输入框。375px 和 1440px 用例检查选稿、锁定、原文输入、仅填写说明时的草稿恢复、多行提交说明、请求数量、版本头和请求体。320、768、1024、1025、1366px 用例覆盖浅色与深色主题、侧栏与正文对齐、触控尺寸、图片排列、提交按钮可见性、Steam 弹窗和只读分区定位。完成后停止两个本机服务。

MySQL 行锁验收使用单独的本机测试实例。通过环境变量 `CNGAL_TEST_MYSQL` 提供连接字符串，服务器须为 `127.0.0.1`，账号需具备创建及删除测试库的权限。测试创建随机名称的独立数据库，在结束时删除该测试库。

```powershell
dotnet test CnGalWebSite/CnGalWebSite.UnitTest --filter "FullyQualifiedName~SectionEditMySqlTests"
```

竞争测试分别让两名用户写入同一分区，以及让同一用户在两个窗口同时恢复创建。验证只有一个写入成功，另一个收到锁定或组版本冲突。

## 数据语义

审核详情的 `RawContent` 是作者提交的原始文本，`RawBeforeContent` 为正文修改前的原始文本；后者为 null 时只展示提交内容，为空字符串时表示空基准。前端按纯文本计算差异并转义输出，不能把这两个字段作为 HTML 渲染。`EditOverview` 仍提供旧客户端使用的安全 HTML；新前端仅在旧接口未返回 `RawContent` 时解析兼容格式。

历史对比模型的 `BookingHistory` 包含完整预约配置，不含实时人数，也不受当前日期和发行状态的公开展示条件影响；普通词条查询不填充该字段。

`GetExamineDetailAsync` 返回记录相关内容和查询时内容，不能用来组合完整的历史版本。新 SDK 方法 `GetEditRecordComparisonAsync` 调用五类对象已有的 `GetContrastEditRecordViews` 接口；能力映射统一由 `ExamineRecordTypeMetadata` 提供，后端按通过时间与 ID 的稳定顺序回放已通过记录，使用前应校验版本方向和对象一致性。

历史页面保留 `ContrastId`、`CurrentId`、`SelectedId`，新增可选 `Mode=record|compare`；显式模式优先，否则携带 `CurrentId` 的旧链接进入对比模式。`CurrentId=0` 解析为最新已通过记录。页面对非数字、越界、反向和跨对象选择显示局部错误，不将缺失内容推断为删除。

新增 `Operation` 时，必须同步更新 `RecordPreviewProjector.SupportedOperations`，`RecordPreviewProjectorTests` 会逐一校验所有非 `None` 操作都有显式预览契约。新增审核对象类型时，除补充 `ExamineRecordTypeMetadata` 的描述表外，还必须同步维护该类型的 `ResolveType`、`ResolveObjectId`、`ScopeHistory` 显式分支，以及对应的控制器历史对比路由和 SDK 路由；描述表中的 `ApiSegment`、`ObjectPathPrefix` 仅负责能力查询和对象链接，不能替代这些映射。
