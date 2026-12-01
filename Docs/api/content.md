# 主站内容 API

在本地 APIServer 地址下打开 `/swagger/index.html` 查看当前版本的路由、参数和返回模型。接口中的 `id` 是对应内容对象的 ID，不是审核记录 ID。需要身份的请求参阅[账号与认证](authentication.md)。

## 读取与编辑词条

公开详情使用 `GET /api/entries/GetEntryView/{id}`。若尚无本地数据，可按[本地运行](../development/HowToRun.md)创建样例游戏，使用种子输出的 ID。审核页面的模拟 API 只实现指定夹具，不能用于查看任意 ID。

编辑时先获取对应分块的编辑模型，再向该分块提交修改。例如 `GET /api/entries/EditMain/{id}` 获取主要信息，`POST /api/entries/EditMain` 提交。请检查返回模型中的 `Successful` 与 `Error`，不要只判断 HTTP 状态。打开编辑页不需要提交占位审核请求。创建与编辑如何形成记录见[词条编辑与审核](../development/entry-editing.md)。

## 其他内容模块

| 对象 | 如何选择编辑入口 |
| --- | --- |
| 文章 | 主要信息、Markdown 正文、关联信息分别由 `EditMain`、`EditMainPage`、`EditRelevances` 处理。 |
| 标签 | 主要信息、子标签、关联词条是不同分块；词条页面添加已有标签与创建新标签不是同一操作。 |
| 周边 | 主要信息、相册、关联词条、关联周边分别提交；不要把关联词条 ID 当作周边 ID。 |
| 视频、消歧义页、收藏夹 | 使用各自控制器的读写接口；不要根据词条的分块名称或公开范围推断其他对象的契约。 |

具体输入模型见 [DataModel](../../CnGalWebSite/CnGalWebSite.DataModel)，服务端行为见 [APIServer 控制器](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers)。若开发的是新版主站页面，请复用 [SDK](../../CnGalWebSite/CnGalWebSite.SDK.MainSite) 中的查询和命令服务。
