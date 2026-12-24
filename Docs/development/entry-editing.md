# 词条编辑与审核

## 打开编辑器

普通编辑和「继续编辑」使用 `/entries/edit/{id}`。作者从驳回记录进入时使用 `/entries/edit/{id}?reEditId={审核记录编号}`。网址中的对象编号与审核记录编号分别处理。

[EntryCommandService](../../CnGalWebSite/CnGalWebSite.SDK.MainSite/Commands/EntryCommandService.cs) 通过 `GET /api/entries/GetEditForm/{id}` 读取完整表单。服务端在只读事务内检查对象权限、待审状态和驳回记录归属。[SectionEditController](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/SectionEditController.cs) 以正式内容为基础，分别回放当前用户的待审记录和指定的驳回记录。

| 分区状态 | 编辑器显示 | 保存行为 |
| --- | --- | --- |
| `Normal` | 正式内容，重编目标显示驳回稿 | 正常校验和提交 |
| `Preview` | 本人待审稿，重编目标显示驳回稿 | 有实际改动时更新本人当前待审记录 |
| `Locked` | 正式内容，只读 | 跳过校验、导入、上传和提交 |

他人的待审优先产生锁。无效记录、缺失分区或未知状态会中止加载。对于可读取当前内容但无法安全回放的历史分区，页面显示未恢复的原因。只有在作者选择「使用当前版本」或「继续上次草稿」后，才会替换已载入的驳回稿。

## 提交与并发

1. [SectionEditor](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/SectionEditor.cs) 刷新输入、保存草稿并请求 `GetEditForm/{id}?statesOnly=true`。锁定状态发生变化的分区会重新读取，并跳过本轮提交。
2. SDK 为可提交的分区分别发起原有 POST，请求头 `If-Match` 携带对应分区上次完整读取的版本。若词条只锁定相册，则发送其余七个请求。旧客户端保留原分区 GET 和 POST。
3. API 在事务内锁定业务对象行，重查权限和待审记录。与当前编辑内容等价时返回 `Unchanged`。产生差异时按权限返回 `Pending` 或 `Applied`。回到正式值但仍有待审稿时返回 `PENDING_UNCHANGED`，撤销操作保持独立。
4. `SECTION_LOCKED` 表示其他用户已提交待审修改，`SECTION_CHANGED` 表示版本冲突。部分成功时仅清理确认成功的分区。提交结果不明确时重新读取状态，保留原输入和原版本，待作者核对后再重试。

草稿按账号、对象和入口分开保存。创建组使用主记录编号。旧版普通编辑草稿缺少账号和版本，用户确认后可展开对照。切换到其他账号或驳回稿时不会自动套用旧版内容。

## 创建与历史

普通新建沿用 `EstablishEntry`。当服务端核验为未发布的创建占位对象时，返回 `ResumeCreation` 模式和组版本。SDK 向 `POST /api/entries/ResumeCreation/{id}` 一次提交允许写入的分区。主要信息和子记录在同一事务内保存，已有待审组时复用主记录。请求不携带原驳回记录编号，历史内容、批注和前置关系保持原值。

文章、视频、标签和周边共用上述流程。五类内容共 22 个分区，定义见 [EditLayout](../../CnGalWebSite/CnGalWebSite.DataModel/ViewModel/Editing/EditFormResponse.cs)。个人资料和主页通过 `api/space/GetEditForm` 读取，收藏夹通过 `api/favorites/GetEditForm/{id}` 读取，游玩记录通过 `api/playedgame/GetReEditForm/{reEditId}` 核对归属并取得游戏词条编号。四类个人操作仍使用原保存接口。

先部署兼容旧客户端的主站 API，再更新 SDK 和新版主站。无需数据库迁移。历史对比使用已通过记录的历史接口。测试方法见[编辑记录与审核详情验收](../../CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md)。
