# CnGal 开发文档

第一次参与主站开发，从[本地运行与验证](development/HowToRun.md)开始。只接入公开数据的客户端可直接读[内容 API](api/content.md)；需要用户身份时再读[账号与认证](api/authentication.md)。

## 主站代码入口

| 要修改的行为 | 从哪里开始 |
| --- | --- |
| 页面如何展示、哪些区域可交互 | [MainSite](../CnGalWebSite/CnGalWebSite.MainSite/Program.cs) 注册 Blazor 渲染与服务；页面、布局和 `Cg` 组件在 [MainSite.Shared](../CnGalWebSite/CnGalWebSite.MainSite.Shared)。默认静态 SSR，需要交互的页面或组件才使用 InteractiveServer。见[前端编码规范](development/frontend-standards.md)。 |
| 页面读取或提交哪些数据 | [SDK.MainSite](../CnGalWebSite/CnGalWebSite.SDK.MainSite) 的 `Queries`、`Commands` 封装 API 请求；[SDK.MainSite.AspNet](../CnGalWebSite/CnGalWebSite.SDK.MainSite.AspNet) 将当前用户的身份接入宿主。 |
| 词条如何保存、何时对外可见 | [APIServer](../CnGalWebSite/CnGalWebSite.APIServer) 的 `Controllers` 接收请求，`Application` 处理业务，`Infrastructure/AppDbContext.cs` 映射主站数据。见[词条编辑与审核](development/entry-editing.md)。 |

主站业务库与鉴权中心是两个独立数据库。开发时先确定改动属于页面、主站 API 还是鉴权服务，再选择需要启动的项目。旧版 Blazor 客户端仍保留在仓库中，其 `Shared` 与新版的 `MainSite.Shared` 不是同一个项目。

## 看板娘

[旧版看板娘的自我介绍](integrations/kanban.md)记录了早期关键词问答与技能；使用 AstrBot 接入 QQ 时，请看[插件部署说明](../integrations/astrbot/deployment/README.md)。
