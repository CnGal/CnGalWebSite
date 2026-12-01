# CnGalWebSite 开发交接

## ANTA-6：开放议题核对（基线 `4a753ef2`）

| GitHub issue | 源码判断与本次决策 |
| --- | --- |
| [#852](https://github.com/CnGal/CnGalWebSite/issues/852) 缺少开发数据 | `IdentityServer/Startup.cs` 用 EF 配置存储，`ConfigurationDbContext` 迁移不会导入 `Config.Clients`。选用显式运行的 `examples/local-demo/Seed.cs`，而不是分发真实库或把默认客户端写进服务启动流程。按中文运行教程可在两个独立本地库中得到四组迁移、一个 HTTPS 授权码客户端和一个游戏词条。没有「QQ群」字段定义也不再阻断游戏详情映射。真实登录仍需开发账户及鉴权服务配置。 |
| [#262](https://github.com/CnGal/CnGalWebSite/issues/262) 名称边界空白 | `EntriesAPIController` 的创建和分块编辑都要先处理输入再查重、解析关联、生成审核差异；`EntryService` 对制作组、发行商、CV 的多值字段分隔后逐项处理。只清理名称两端的 Unicode 空白，不改中间空格、标点、说明、正文及历史审核记录。只改 UI 会遗漏其他 API 客户端；全库批量重命名则需另行处理已有冲突。 |
| [#176](https://github.com/CnGal/CnGalWebSite/issues/176) 站内消息耦合 | `CommentService` 已把视频和空间归属复制到回复，但旧通知构造分支没有生成其链接。已将三类评论通知的收件人、文案和主题链接集中到 `Application/Messages/CommentNotification.cs`，继续在原审核操作内写入；不为这次修复引入队列。抽奖通知与审核驳回仍有各自的业务规则，不能据此关闭整个重构议题。 |
| [#260](https://github.com/CnGal/CnGalWebSite/issues/260) 编辑前预览并选择副作用 | `ExamineService` 在实际应用词条关联编辑时会写反向关系及审核记录；现有审核历史对比发生在提交之后。静态提示不能列出真实影响。建议让预览与生效共用同一套计算，但先确定：哪些反向关系允许不同步？用户确认后、审核前关联发生变化时，以哪一次为准？未改现有审核语义。 |
| [#12](https://github.com/CnGal/CnGalWebSite/issues/12) 用标签取代角色字段 | `Entry.Information` 和 `Entry.Tags` 共存；`TableService` 从字段读取生日、身高、发色等，`EntryService` 也用生日字段生成列表。直接替换会丢失已有表格和查询结果。建议先选定适合枚举的特征、标签词表和旧字段映射，保留日期与数值，再做兼容迁移。本次未改角色数据。 |

## 复验与环境注意

- 从仓库根目录用 .NET 10 SDK；构建、单测过滤器见 `CLAUDE.md`，MySQL 种子和模拟 API 的操作步骤见 `Docs/AboutCode/BasicTutorial/HowToRun.md`。浏览器测试与普通 NUnit 测试分开。
- 在隔离的 MySQL 8 上，从两个空库运行种子两次：同一游戏 ID，只存在一个样例客户端；已核对授权类型、回调和六个显式 scope（`offline_access` 通过客户端开关允许，不作为 API scope 创建）。没有做真实浏览器登录或迁移线上数据。
- Windows 深层任务目录可能让 Git 在两个 IdentityServer 迁移文件上报 `Filename too long`，看似下载完成但工作树不完整。可用短路径，或在独立克隆时传 `git clone -c core.longpaths=true`，不用改机器级 Git 配置。
- .NET 10 单文件应用默认的 AOT 设置不适用于这里的 EF 动态模型；开发种子显式使用 `PublishAot=false`。NuGet 在现有依赖上报告 NU1608 和安全公告；未把依赖升级混入本次修改。
