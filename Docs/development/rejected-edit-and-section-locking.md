# 被驳回后重新编辑与分区锁定方案

**状态**　待确认，尚未实施。基于仓库 `130e0657` 的新版主站、SDK 和主站 API 核查。

## 1. 预期结果

**点击驳回记录的「重新编辑」，目标分区就直接载入选中的驳回稿。** 即使该区已有本人的待审稿，也不弹出选择框。普通「编辑」或「继续编辑」优先载入本人待审稿。两种入口都打开现有完整编辑器。

**所有分区都能看到。锁定分区只读，跳过校验，不发送该分区的保存请求。其余分区照常提交，由 API 判断实际变化。** 普通编辑、继续编辑本人待审稿和重新编辑共用这套规则。

以一条包含 8 个分区的词条为例，假设作者的介绍被驳回，相册被另一位用户的待审修改锁定，标签有作者本人的待审稿。

| 用户操作 | 新站点行为 | API 结果 |
| --- | --- | --- |
| 点击「重新编辑」 | 介绍带回被驳回的正文，相册只读展示正式图片，标签显示本人待审内容。其余分区照常显示 | 只读加载，无写入 |
| 修正介绍后提交 | 发送除相册以外的 7 个分区请求 | 只有介绍产生新审核记录。标签的待审记录及申请时间保持不变 |
| 同时修改音频 | 同样发送 7 个请求 | 介绍和音频各按现有规则处理 |
| 介绍已有本人待审稿时点击「重新编辑」 | 直接显示选中的驳回正文，提示提交后会更新已有待审稿。通过「继续编辑」进入则显示待审正文 | 打开或取消均不写入。提交后有实际变化时更新本人的介绍待审记录，驳回记录保持原样 |
| 介绍也被他人锁定 | 介绍展示正式正文，提示本次未恢复，可继续编辑其他部分 | 不发送介绍和相册，原驳回记录仍可在解锁后使用 |

以上示例按普通需审核用户计算。有直接生效权限时沿用现有权限规则。提交成功与审核通过分别提示。

### 设计边界

- **数据库结构不变。** 不新增字段、表、索引或迁移，不保存新旧审核记录的来源关系。驳回记录的内容、状态、批注、审核人、时间和原前置关系全部保留。
- `reEditId` 只用于打开编辑器、服务端读取与鉴权、区分浏览器草稿。提交不传来源审核 ID，也不把它写进 `Note`、`Context` 或 `PrepositionExamineId`。
- 使用原编辑器的分区顺序、控件和提交入口。可以定位并标记恢复的分区，不能因为从驳回记录进入就隐藏或禁用其他可编辑分区。
- 普通新建继续走原创建接口。首次创建整组被驳回时沿用原对象 ID，无有效待审组则按创建规则生成新组，已有本人待审组则按区更新，详见第 6 节。
- 覆盖五类内容的 22 个分区及 4 个个人操作。评论发布、用户认证、旧消歧义页及旧版 `EditTag` 不在本次范围，保留原查看和处理方式。

## 2. 代码核查与改动依据

| 核查位置 | 当前行为 | 方案中的处理 |
| --- | --- | --- |
| [Examine 与 Operation](../../CnGalWebSite/CnGalWebSite.DataModel/Model/Examine.cs)、[ExaminesAPIController](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/ExaminesAPIController.cs) | `IsPassed` 为 `null / true / false` 分别表示待审、通过、驳回。驳回主记录会连带驳回待审子记录。详情接口允许匿名读取，已完成的前置审核在视图里可能是 `-1` | 服务端按原始记录查作者、对象、状态和前置关系。详情页只提供入口 |
| [ExamineService](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/ExamineService.cs) | `AddEditRecordAsync` 对正文保存 Markdown 原文，其他操作多为结构化 JSON。`GetUser*ActiveExamineAsync` 只取本人待审记录 | 单独读取驳回记录，保留原待审查询语义。复用领域服务回放差异 |
| [词条命令](../../CnGalWebSite/CnGalWebSite.SDK.MainSite/Commands/EntryCommandService.cs)、[文章命令](../../CnGalWebSite/CnGalWebSite.SDK.MainSite/Commands/ArticleCommandService.cs) | 现有编辑页分块读取。词条任一分块读取失败会中断整个编辑页，其他命令中存在空响应回退到空模型的路径。锁定可能返回 409 或 404 | 新站点读取明确的分区状态和内容。真实加载错误保留重试，禁止用空模型补位 |
| 五类控制器的 22 个分区 POST，见第 3 节 | 都调用对应的 `ExaminesCompletion`，只取当前 `Operation` 的差异。无差异返回成功，有差异调用 `SaveAndApplyEditRecord` | 保留按未锁定分区全部提交的方式，不在前端另写一套内容差异算法 |
| [待审更新](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/ExamineService.cs)、[个人主页提交](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/SpaceAPIController.cs) | 五类内容的编辑 GET 会叠加本人待审稿，POST 通常与正式内容比较。未改动的待审稿仍可能触发 `UpdatePendingRecordAsync` 并刷新 `ApplyTime`。个人主页已有按待审内容判等的先例 | 先与本人当前可编辑内容判等，再对正式内容生成真正的审核差异。无变化不写入，不因待审数量上限报错 |
| [EntryEditSession](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/EntryEditSession.cs)、[EditDraftController](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/EditDraftController.cs) | 当前整表校验、整份草稿覆盖，提交成功后清整份草稿 | 校验、草稿合并、保存请求及结果清理都按分区处理 |

## 3. 分区与操作的对应关系

以现有 `Operation` 为分区标识。下表依次对应表单属性、审核操作和现有 POST 动作。保留代码中 `Relevanes` 的拼写及枚举值。SDK 在各领域的分区定义中绑定取值、校验、请求和结果名称，页面按相同的操作标识读取状态。API 根据控制器和动作确定操作，拒绝客户端指定任意操作写入。

| 类型与 API | 分区 | 表单属性 | Operation | POST 动作 |
| --- | --- | --- | --- | --- |
| [词条](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/EntriesAPIController.cs) `entries` | 主要信息 | `Main` | `EstablishMain` | `EditMain` |
| 词条 | 附加信息 | `AddInfor` | `EstablishAddInfor` | `EditAddInfor` |
| 词条 | 介绍 | `MainPage` | `EstablishMainPage` | `EditMainPage` |
| 词条 | 相册 | `Images` | `EstablishImages` | `EditImages` |
| 词条 | 关联 | `Relevances` | `EstablishRelevances` | `EditRelevances` |
| 词条 | 标签 | `Tags` | `EstablishTags` | `EditTags` |
| 词条 | 音频 | `Audio` | `EstablishAudio` | `EditAudio` |
| 词条 | 官网 | `Website` | `EstablishWebsite` | `EditWebsite` |
| [文章](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/ArticlesAPIController.cs) `articles` | 主要信息及补充信息 | `Main` | `EditArticleMain` | `EditMain` |
| 文章 | 正文 | `MainPage` | `EditArticleMainPage` | `EditMainPage` |
| 文章 | 关联 | `Relevances` | `EditArticleRelevanes` | `EditRelevances` |
| [视频](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/VideoAPIController.cs) `videos` | 主要信息 | `Main` | `EditVideoMain` | `EditMain` |
| 视频 | 正文 | `MainPage` | `EditVideoMainPage` | `EditMainPage` |
| 视频 | 图片 | `Images` | `EditVideoImages` | `EditImages` |
| 视频 | 关联 | `Relevances` | `EditVideoRelevanes` | `EditRelevances` |
| [标签](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/TagsAPIController.cs) `tags` | 主要信息 | `Main` | `EditTagMain` | `EditMain` |
| 标签 | 子标签 | `Tags` | `EditTagChildTags` | `EditChildTags` |
| 标签 | 子词条 | `Entries` | `EditTagChildEntries` | `EditChildEntries` |
| [周边](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/PeripheriesAPIController.cs) `peripheries` | 主要信息 | `Main` | `EditPeripheryMain` | `EditMain` |
| 周边 | 图片 | `Images` | `EditPeripheryImages` | `EditImages` |
| 周边 | 关联词条 | `Entries` | `EditPeripheryRelatedEntries` | `EditRelatedEntries` |
| 周边 | 关联周边 | `Peripheries` | `EditPeripheryRelatedPeripheries` | `EditRelatedPeripheries` |

个人操作沿用原保存接口，分别按 `EditUserMain`、`UserMainPage`、`EditFavoriteFolderMain` 和 `EditPlayedGameMain` 恢复。详情见第 7 节。

### 需要一起修正的锁判断

由同一个查询服务为详情、`*EditInforBindModel`、编辑器、旧分区 GET 和所有保存路径提供判定。查询限定**对象类型对应的外键、对象 ID、操作、待审状态、提交者**。查询他人待审时只取操作标识，无需读取他人 `Context`。一次加载同一对象的各分区状态，避免循环查询。

| 位置 | 已核实的问题 | 修正 |
| --- | --- | --- |
| `EntriesAPIController.EditMainPageAsync` | 正文 POST 检查了 `EstablishMain` | GET 和 POST 均检查 `EstablishMainPage` |
| 词条详情与 [EntryService.GetEntryEditState](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Entries/EntryService.cs) | 官网状态检查了音频操作 | 官网使用 `EstablishWebsite`，与音频独立 |
| `VideoAPIController`、[AppHelper.IsEntryLockedAsync](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Helper/AppHelper.cs) | 视频调用只查 `EntryId` 的方法，图片和关联的锁及本人待审查询混用词条操作，正文 POST 也用了词条主要信息 | 统一为 `VideoId` 和表中的四个视频操作，同时修正待审回填 |
| `TagsAPIController`、`PeripheriesAPIController` | 部分查询拿审核记录的 `Id` 与业务对象 ID 比较 | 分别按 `TagId` 和 `PeripheryId` 查询 |
| [TagService.GetTagEditState](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Tags/TagService.cs) | 标签主要信息误用 `EditPeripheryMain` | 使用 `EditTagMain` |
| `ArticlesAPIController.EditRelevancesAsync` | 关联 POST 被文章任意分区的锁阻断 | 仅检查 `EditArticleRelevanes`，文章编辑权限继续单独判断 |

## 4. 进入编辑器与加载数据

### 4.1 入口和交互

- 在 [审核详情](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Examine/ExamineDetailPanel.razor) 和 [个人编辑记录](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Examine/UserEditRecordsPanel.razor) 中保留「查看」，为已登录的提交者增加「重新编辑」。只对 `IsPassed == false` 且在支持列表中的记录展示。列表用 `UserInfor.Id`，详情用 `UserId` 比对当前身份。
- 在 [RecordPresentation](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Examine/RecordPresentation.cs) 集中生成入口。继续支持通知中的 `/home/examines?id=1003` 和详情页 `/examine?Id=1003`。无需修改历史通知。通过记录仍进入历史对比，待审记录保留[继续编辑与撤销](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Examine/PendingEditNotice.razor)。
- 五类对象分别使用 `/entries/edit/{id}`、`/articles/edit/{id}`、`/videos/edit/{id}`、`/tags/edit/{id}`、`/peripheries/edit/{id}`，追加 `?reEditId=1003`。路径中的 `id` 是业务对象 ID，查询参数是审核记录 ID，使用 `long` 读取，不截断。
- 页面顶部显示原记录编号、审核批注、原记录链接和实际恢复范围。原提交说明供参考，本次说明由作者填写。批注按文本渲染。若与本人待审稿同区，在该区及提交处显示非阻塞提示，例如「已载入驳回记录 #1003 的介绍。提交后，该部分如有变化，将更新你现有的待审核稿。」无需二次选择才能开始编辑。
- 如果记录已不适用，显示原因和可用操作，如「查看原记录」「进入普通编辑」「重新加载」。不能悄悄打开空白新建页，也不能提示已经恢复。

### 4.2 新站点的读取契约

建议在五类现有控制器各增加同名的授权读取动作。用一次请求同时得到完整编辑数据、各分区状态和可选的驳回内容，避免把 22 个旧 GET 逐一改成两种返回结构。旧客户端和工具箱继续使用原分区接口及错误格式。新旧路径共用实体加载、编辑模型映射和锁判定。

| 拟新增请求 | 用途 |
| --- | --- |
| `GET /api/{domain}/GetEditForm/{id}` | 普通编辑和继续编辑。`domain` 取第 3 节的五个 API 路径 |
| `GET /api/{domain}/GetEditForm/{id}?reEditId=1003` | 返回与普通编辑相同的当前内容，并附加已授权的恢复信息 |
| `GET /api/{domain}/GetEditForm/{id}?statesOnly=true` | 提交前或手动刷新时，只查当前权限和各分区锁状态，不加载正文、集合和历史。首次创建恢复时保留 `reEditId` 做读取鉴权 |

建议返回 `EditFormResponse<TForm, TParts>`。公共结构放在 `DataModel/ViewModel`，不修改实体。SDK 将状态与当前表单分开存放，避免表单序列化带出只读信息。

| 字段 | 含义 |
| --- | --- |
| `Mode` | 服务端区分已有对象编辑与首次创建恢复。客户端不能仅凭路径有无 ID 判断 |
| `GroupRevision` | 仅首次创建恢复返回。区分尚无待审组、已有本人待审组及主记录状态变化，用于提交时复核。由当前对象和有效主审核状态计算，不保存来源关系 |
| `Data` | 完整的当前编辑表单，沿用 `EstablishEntryViewModel`、`CreateArticleViewModel` 等类型。锁定区取正式值，其余区取本人待审值或正式值。它是对照和判等的基准，恢复目标区的显示值取自 `Recovery.Parts` |
| `Sections[]` | 每项包含 `Operation`、`State`，完整读取另带该区 `Revision`。状态复用 [EditState](../../CnGalWebSite/CnGalWebSite.DataModel/ViewModel/Entries/EntryIndexViewModel.cs) |
| `Recovery` | 普通编辑为空。恢复时带上原记录编号、创建组主记录编号（如有）、原批注、原说明、各目标区恢复结果及 `Parts`。`Parts` 返回选中记录对应的强类型分区模型，包含与本人待审稿重合的目标区。未涉及和锁定的分区省略 |
| `Warnings` | 标明需要核对的分区和原因，如正文已有更新、关联项失效。避免返回他人的待审内容和内部异常 |

`statesOnly=true` 只返回模式与状态列表。完整读取时，SDK 必须校验对象与分区是否齐全，缺少必需数据、操作重复或状态未知均中止本次加载并允许重试。明确返回 `Locked` 且有可展示内容才按锁定处理。禁止把普通 404、409、超时或反序列化失败解释为锁定。

| 服务端判定 | `Data` 中的当前值 | 页面与提交 |
| --- | --- | --- |
| 同对象同操作存在他人待审，`Locked` | 当前用户有权查看的正式内容 | 只读，禁止草稿覆盖，跳过校验和提交 |
| 只有本人待审，`Preview` | 当前正式内容叠加本人待审修改 | 手动重编的目标区显示选中驳回稿，其他情况显示本人待审稿。均可编辑 |
| 无待审，`Normal` | 当前正式内容 | 手动重编的目标区显示选中驳回稿，其他情况显示正式内容。均可编辑 |
| `None` 或缺少状态 | 已有对象不据此推断可编辑 | 拒绝不完整响应。普通新建使用原模板和创建校验 |

如果旧数据中本人和他人同时有待审稿，优先锁定，保留本人记录并提示冲突。仅存在驳回记录不会产生锁。所有授权编辑响应均按当前用户隔离，禁用公共缓存，避免把恢复内容、本人待审稿或状态放入公开详情缓存。

### 4.3 服务端读取与授权

1. 先校验登录、资源可见性和当前编辑权限。带 `reEditId` 时按审核 ID 从 `Examine` 读取真实记录，核对 `ApplicationUserId`、`IsPassed == false`、`Operation`、对象类型、对象外键和路由 ID。未发布占位对象走下一步的创建者判定。查看或处理审核的管理员权限不能替代作者身份。
2. 按真实 `PrepositionExamineId` 解析分组，区分普通编辑与首次创建恢复。创建者的特殊授权只用于第 6 节验证通过的占位对象。未登录返回 401，无权查看的目标与不存在的目标统一返回 404。本人可见但状态不符时给出明确业务错误。
3. 在 [RecordReadScope](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/RecordReadScope.cs) 内使用无跟踪查询，按原 GET 所需的导航属性加载数据。一次取本人相关待审记录和他人锁定操作，领域内复用投影。多集合分开加载，避免一个大联表或在同一 `DbContext` 上并发执行查询。保证本次读取使用一致的内容与状态。
4. 保留正式数据、当前可编辑数据和恢复候选三份互不影响的值。只在内存副本上回放，禁止调用审核通过、保存、积分、通知或更新阅读量逻辑。原始 `Context` 的解析留在 API 端，客户端不从展示用 `AfterModel`、HTML 或 `RawContent` 逆向组装表单。已通过版本的 [RecordHistoryService](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/RecordHistoryService.cs) 保持原职责。

## 5. 已有对象如何恢复

每个可编辑分区有两个用于比较的值。**正式值**是数据库中已生效的内容。**当前编辑值**是正式值叠加本人最新待审修改后的结果。驳回稿和本地草稿都属于准备提交的输入，不能提前并入用于判等的当前编辑值。

| 对象 | 复用的差异回放方法 |
| --- | --- |
| 词条 | [EntryService.UpdateEntryDataAsync](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Entries/EntryService.cs) |
| 文章 | [ArticleService.UpdateArticleData](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Articles/ArticleService.cs) |
| 视频 | [VideoService.UpdateData](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Videos/VideoService.cs) |
| 标签 | [TagService.UpdateTagDataAsync](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Tags/TagService.cs) |
| 周边 | [PeripheryService.UpdatePeripheryDataAsync](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Peripheries/PeripheryService.cs) |

1. **按入口确定目标。** 普通编辑和「继续编辑」直接使用 `Data`。点击具体驳回记录时，只恢复选中的 `Operation`。同对象的其他分区仍使用 `Data` 中的本人待审稿或正式内容，不批量载入其他驳回记录。
2. **同区分开还原。** 用最新正式内容的两份独立副本分别回放本人待审记录和选中的驳回记录。前者作为比较基准，后者作为该区表单初值。不把两份修改按先后叠加，以免带入待审稿独有的字段、重复添加图片或误删关联。例如正式标题为「春」，待审标题为「夏」，选中的驳回标题为「秋」，重编页直接显示「秋」。
3. **打开只回填，提交才更新。** 本人待审稿保留在服务端。可查看与待审稿的差异，或点「使用当前版本」恢复为待审值，无待审时恢复为正式值。以上例而言，即使没有再次输入，提交「秋」也会将普通用户现有的「夏」待审记录更新为「秋」。若提交值与待审值相同则不写入。原驳回记录始终不变。

   同一区内仅存在于待审稿的改动不会自动合并。例如驳回稿只改标题，待审稿还换过主图，重编页会显示驳回标题和正式主图。提交前的分区对照要列出主图的变化，作者可决定是否保留。
4. **他人锁定优先于回填。** 只显示正式内容，明确提示「介绍已锁定，本次未恢复该部分。你仍可编辑其他分区。」用户主动刷新并确认已解锁后，按原入口重新读取该区。仍在重编时直接载入选中的驳回稿。预检发现解锁不会自动把新内容加入正在发送的请求。
5. 检查提交以来同分区的已通过记录、原值变化和关联有效性。Markdown 是整段替换，直接载入选中的驳回正文，同时提供与最新内容的对照和变更提示。集合按业务标识处理增删改，防止重复追加、误删和失效引用。仅在无法可靠还原时保留当前值并标明未恢复。
6. 兼容现有 `Examine.Version` 和各领域支持的历史格式。无法解析、缺失关键引用或无法可靠回放时明确指出受影响分区，保留可用的当前表单和其他分区，不生成空的恢复内容。若当前表单本身加载失败，则禁止提交。

## 6. 首次创建被驳回

[ExamineService 的创建方法](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/ExamineService.cs) 先插入对象，再按 `ExaminesCompletion(..., isCreating: true)` 生成主要信息和附属审核。直接再次调用普通创建会多建对象，普通分区 POST 又无法保证新子记录依赖正确的主记录。因此该场景单独处理保存，前端仍复用完整编辑器。

### 6.1 判定和回填

| 记录情况 | 处理方式 |
| --- | --- |
| 主要信息被驳回，或点击了因该主要信息被驳回的子记录 | 按数据库中的前置外键定位主记录，加载同作者、同对象、同一前置且已驳回的子记录。展示主记录的审核批注 |
| 只有主要信息一条记录 | 也支持恢复。核验原始主要信息记录、提交者、空白占位对象和历史，不能要求一定有子记录 |
| 主要信息已通过，某个子分区单独被驳回 | 按第 5 节只恢复该子分区 |
| 对象已有新一组本人待审创建 | 手动选中的驳回组决定恢复范围。重合的可编辑分区直接展示驳回稿，未涉及分区保留当前待审内容。提交复用现有待审主记录，不重复建组 |
| 对象已正式发布、已删除、被隐藏、归属冲突或记录关系异常 | 禁用原创建恢复路径。已发布的对象有普通编辑权限时可转普通编辑，不能把旧创建组整组覆盖上去 |

创建恢复必须能确认占位对象仍未发布、没有已生效的主要信息、原始创建者和当前用户一致。文章和视频额外核对实际创建人。不能只凭名称为空、操作名包含 `Establish` 或一条驳回记录授予权限。尤其是 [CanUserEditArticleAsync](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Articles/ArticleService.cs) 会排除被驳回的记录，保留普通权限逻辑，为已验证的未发布创建单独放行。无法可靠证明归属的历史数据只允许查看已有权限范围内的信息。

先恢复主要信息，再按对应类型装配模板和依赖分区，最后回填有效子记录。保留原对象 ID、创建人及创建时间。不同批次不按相近时间或相同名称拼组。组内同一操作重复、外键不一致或前置链异常时停止自动合并。

### 6.2 在原对象上重新提交

- 拟增加 `POST /api/{domain}/ResumeCreation/{id}`。请求含可提交的强类型分区、本次说明及并发校验用的版本。使用可缺省的分区属性，序列化时真正省略锁定分区，避免原创建模型的 `new()` 默认值把缺省分区变成空列表。服务端按实际收到的分区处理，缺省表示跳过。
- 按对象 ID 和当前用户重新查验创建归属、历史、锁及待审状态，禁止客户端指定作者、占位对象之外的目标或前置记录。复用原创建的名称查重、类型权限、关联、媒体、必填条件及限额校验。查重排除当前占位对象。
- 无有效待审组时复用创建流程中「生成差异、写入审核组」的部分，跳过插入新对象。在同一事务中先写新的主要信息审核，再为有实际内容且允许提交的子分区写入审核。新子记录的 `PrepositionExamineId` 只指向**本次新生成的主审核**。具备直接生效权限时沿用原创建规则。
- 打开时已有本人有效待审组，则按第 8 节的判等规则在同一事务内更新实际变化的待审分区，新增子记录关联当前有效的主记录。请求携带读取时的组版本和提交分区版本，不传原驳回记录编号。若打开后才出现新组，或主记录已被审核，返回冲突要求刷新，不把旧页面的输入自动写进新组。
- 附属分区锁定时只读并省略该区，其他可独立提交的内容继续提交。若主要信息被锁且不存在本人有效前置，无法合法创建子审核，此时允许编辑和暂存其他分区，明确提示必须等待主要信息解锁。已有正式内容的对象不受此限制。
- 事务内先锁定并重新读取原占位对象，再判断是否仍可创建。重复点击、并发标签页及超时重试优先查询当前组，避免同一对象出现两组活跃创建。组内任一步失败整体回滚，提交后按原流程更新缓存与积分。无来源关联，因此历史页不展示「已重新提交至某条记录」，也不承诺一条驳回记录只能使用一次。

## 7. 四个个人操作

复用现有页面和弹窗。个人资料与个人主页使用 `/space/edit?reEditId=...`，收藏夹使用 `/favoritefolders/edit/{id}?reEditId=...`，游玩记录从记录列表或详情直接打开已有编辑弹窗。**同区重编优先载入手动选中的驳回稿**，其他审核分区保留本人待审稿，直接保存的个人设置保留当前值。

| 操作与实现 | 恢复的内容 | 保留当前值和既有行为 |
| --- | --- | --- |
| [个人资料](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/SpaceAPIController.cs) `EditUserMain` | 用 `UpdateUserData` 恢复用户名、签名、头像和背景等审核字段 | 生日、Steam 绑定、头衔、评论及隐私设置读取当前值。未主动修改时不能触发解绑或同步 |
| 个人主页 `UserMainPage` | 仅恢复 Markdown 原文 | [SpaceEditSession](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/SpaceEditSession.cs) 的无改动判断使用恢复前的当前编辑值。沿用 `MarkdownContentComparer`，避免吞掉已回填但未再次输入的正文 |
| [收藏夹](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/FavoriteFolderAPIController.cs) `EditFavoriteFolderMain` | 用 `UpdateData` 恢复名称、简介、主图、公开选项 | 沿用原收藏夹 ID，隐藏、默认标志取当前值。单分区被他人锁定时只读且不调用整张表单的保存接口 |
| [游玩记录](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/PlayedGamesAPIController.cs) `EditPlayedGameMain` | 用 `UpdatePlayedGameData` 恢复感想和公开选项 | 评分、游玩状态、隐藏设置取当前值。区分公开感想送审及非公开或空感想直接保存的现有规则 |

- 建议给 `api/space` 和 `api/favorites` 提供对应的 `GetEditForm` 读取动作，用户身份取自登录上下文。游玩记录使用授权的 `GET /api/playedgame/GetReEditForm/{reEditId}`，由 API 通过 `PlayedGameId` 核对归属并解析 `EntryId`，再传给 [SpaceGameRecordEditModal](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Space/SpaceGameRecordEditModal.razor)。不能把游玩记录行号当作游戏词条 ID，也不能让 Steam 默认评语覆盖已恢复内容。
- 个人资料及游玩记录只操作本人的数据，不能把其他用户对其个人主页或同一游戏的待审记录算成分区锁。收藏夹沿用自身的对象授权和 `FavoriteFolderId` 锁判断。
- 保存仍走 `EditUserData`、`EditMainPage`、`EditFavoriteFolder`、`EditGameRecord`。分别判断审核字段与直接保存字段是否变化。无变化时避免更新待审时间、重复记录评分或触发外部同步。收藏夹现有非公开且内容变化的分支需补充持久化回归测试，确保不会返回成功却丢失修改。

## 8. 分区只读、校验与提交

### 8.1 编辑器行为

- 从 `*EditSession` 向每个分区传递可编辑状态。在 [CgEditNavItem](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgEditNavItem.cs) 和 [CgEditSidebar](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgEditSidebar.razor) 及各区标题标注锁图标和「只读」。保留导航、展开、查看和复制。说明「其他用户的修改正在审核，本次不会提交此分区」，提供「刷新状态」。
- 文本控件只读，选择器、增删、排序、拖放、上传、裁剪、导入、弹窗确认按钮禁用。[CgMarkdownEditor](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/DesignSystem/CgMarkdownEditor.razor) 使用 `Disabled`，防止粘贴、快捷键和延迟回写。动态列表、弹窗、上传完成与异步回调写入模型前再检查相应操作和当前会话。
- [文章核心内容组件](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Article/Editor/ArticleMainEditor.razor) 中标题、类型、主图与[补充信息](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Article/Editor/ArticleSupplementaryEditor.razor) 归主要信息，Markdown 归正文。分别控制两组控件，导航需要能表示部分锁定。
- [词条 Steam 导入](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Components/Features/Entry/Editor/EntrySteamImportCard.razor) 对主要信息、附加信息、相册和正文逐个判断。跳过锁定目标及对应上传，完成后说明跳过哪些区。所有目标都锁定时禁用导入。
- [词条类型联动](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Pages/Entry/EntryEditPage.razor) 会调整附加信息、关联及信息模板。依赖区锁定时，禁止会重置锁定内容的类型切换，并解释原因。保留主要信息中的其他可编辑字段。服务端也要检查此类跨分区写入，不能借一个未锁定接口间接改写锁定内容。
- 有可提交分区时保留提交按钮。全部锁定时禁用提交并提示等待审核，仍可查看、刷新和离开。锁定本身不显示成加载错误。

### 8.2 SDK 只发允许提交的请求

1. 在 [EditDraftController.SubmitAsync](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/EditDraftController.cs) 已有的串行提交流程中刷新输入，保存当前未提交值，阻止重复点击。轻量读取最新分区状态。状态读取失败时保留表单并提示重试。
2. 以**本次已完整加载且当前仍允许提交**的分区生成提交列表。刚锁定的分区先保留未提交输入，再重新取回该区正式值只读展示。刚解锁的分区先重新读取当前内容，下次经作者查看后再提交。刷新只合并状态发生变化的分区，不覆盖其他区的输入。
3. 五类编辑会话按提交列表逐区调用已有的 `Validate()`，保留必要的跨区约束。锁定区不参与必填、链接、查重、上传状态等校验，不因历史数据缺项阻塞其他区。可编辑区校验失败时定位具体字段。普通新建仍使用原整表校验。
4. `*EditViewModel` 保存服务器状态，`*EditRequest` 向 SDK 传递允许提交的操作集合。`*CommandService` 按列表创建现有分区 POST 任务，保留并行提交和缓存失效处理。**先过滤，再创建任务**。不发送锁定分区，不传空对象、空数组、旧快照或隐藏字段代替。没有可提交分区时发送零个写请求。
5. 原有分区 POST 仍接收对应的完整编辑模型。新站点不按照 `reEditId` 限定提交范围，也不根据前端字段变化删减可编辑分区。首次创建恢复按第 6 节一次提交允许保存的分区。

### 8.3 API 如何保证只处理实际变化

后端对每个分区独立处理。下表按先后顺序匹配。任何客户端传入的可编辑标志都不能绕过权限或锁校验。

| 判断 | 服务端动作 |
| --- | --- |
| 目标不可用、无权编辑或存在他人同区待审 | 拒绝该区写入，锁定返回可识别的 `SECTION_LOCKED` |
| 提交内容与当前编辑值等价 | 返回 `Unchanged`。不新增、不更新待审记录，不改 `ApplyTime`，不触发审核副作用 |
| 内容不等价，分区版本已经变化 | 返回 `SECTION_CHANGED`，保留本地输入，提示加载最新内容 |
| 本人有待审稿，提交值与正式值相同 | 此时无差异可送审。返回 `PENDING_UNCHANGED` 并提示原待审稿仍有效，不显示替换成功。需要移除待审稿时沿用现有撤销入口，明确文章撤销会影响整篇待审内容 |
| 确有差异 | 校验数据、关联、权限及适用的审核数量限制，按当前正式内容重新计算该操作的差异，通过现有审核流程写入 |

- 判等复用领域的规范化和 `ExaminesCompletion`。无本人待审时只需比较一次。有本人待审时，先比较提交值与当前待审值，确定是否需要更新。需要写入时再用**完整提交值与正式值**计算新差异。不要把驳回差异追加到旧待审差异上。只处理当前分区，未涉及的其他待审分区不变。
- 对名称边界空白、图片地址、空值、Markdown 换行和集合顺序采用已有业务规则。保持有意义的顺序及 Markdown 原文，不使用整表 JSON 字符串相等代替业务比较。把会阻断无变化请求的待审上限检查移至确认需要写入后，权限和锁检查始终在前。
- 有差异时使用 [EditRecordService.SaveAndApplyEditRecord](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/EditRecordService.cs)。按现有权限新增审核、更新本人的待审记录或直接生效。同区已有本人待审时，普通用户更新当前这条记录，保留其 ID 和前置关系，不产生并列待审记录。读写均按同一对象、作者、操作及 `IsPassed == null` 定位，若历史上有重复记录则以 `ApplyTime`、`Id` 倒序取最新并记录异常。禁止更新已驳回或已通过的历史记录。
- 已有未发布的本人待审创建组再编辑时，已有子记录保留原前置，新增加的子分区挂到当前有效的主要信息审核。主要信息通过后按已发布对象处理。

### 8.4 并发、部分成功与用户反馈

- `Revision` 由 API 根据该分区的正式可编辑值和本人待审记录标识、内容在读取时计算。排除浏览量、展示字段及其他分区的更新时间。它不依赖新增数据库列，也不复用记录格式字段 `Examine.Version`。新 SDK 通过每个分区请求的 `If-Match` 传递原版本。预检不能更新用户尚未看到的版本。
- [EditRecordUnitOfWork](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Examines/EditRecordUnitOfWork.cs) 覆盖写入前的最终复核与保存。为防两人同时查到空闲，所有对应写入路径先按相同顺序锁定目标对象行，再重读当前分区和待审记录。MySQL 用事务内的行锁完成串行检查，锁只持有到本次写入结束。避免用单进程内存锁替代多实例下的数据库并发控制。
- 锁状态可在预检和 POST 之间改变。此时已发出的请求由 API 拒绝，其他分区继续。版本冲突、权限变化和锁定分别返回明确错误。保留旧请求的 `Result.Successful/Error` 兼容性，新 SDK 可按分区读取机器可识别的错误码及 `Unchanged / Pending / Applied` 结果，避免解析中文错误消息。
- 待审更新和审核同时发生时，条件更新失败即返回冲突，不能偷偷插入另一条记录。仅在事务动作能重新加载全部对象时使用现有死锁重试。需要在提交后执行的积分、通知和缓存操作以最外层事务为准。
- 现有分区请求相互独立。SDK 按 `Operation` 捕获每项结果，单项异常不能丢失其他成功结果。已知锁定且预先跳过的区不算失败。若全部无变化，提示「没有需要提交的修改」。有待审和直接生效的区时分别列出，不一律提示等待审核。
- 发生部分失败时留在当前页面。例如「介绍已提交审核。相册刚被锁定，未提交，已保留草稿。」只更新成功分区的当前值及版本，失败分区保留输入。超时或取消导致结果不确定时先查询最新状态再允许重试。任何写入尝试后按既有策略使相关内容、本人记录和审核队列缓存失效。

## 9. 草稿与会话生命周期

1. [EditSessionHost](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/Editing/EditSessionHost.cs) 的会话标识加入当前用户、对象、模式和 `reEditId`。同对象换一条驳回记录、退出重编或切换用户时，取消旧请求，丢弃迟到响应并重建会话。保持现有 [10 秒自动保存](../../CnGalWebSite/CnGalWebSite.MainSite.Shared/Services/DraftSaveLoop.cs)、串行保存和离页保存。
2. 重新编辑草稿与普通编辑、新建草稿分开。建议按 `ReEdit_{userId}_{domain}_{objectId}_{recordId}` 保存，首次创建组使用主审核 ID。先完成服务端归属和分组校验，再读取对应的本地草稿。普通草稿保留兼容读取，缺少身份信息的旧草稿不得自动带入其他账号或重编会话。
3. 草稿按分区保存用户实际输入、对应的原始版本和未提交状态。服务端决定对象 ID、权限、锁、当前待审状态、创建模式及前置关系。恢复时不能用本地整表替换服务端响应，不能信任草稿里的状态。
4. 首次打开时按下表从上到下取第一个匹配值。手动点击「重新编辑」已明确指定内容，已有本地草稿不自动盖掉该记录。若这条重编记录留有未提交修改，非阻塞地提供「继续上次草稿」。用户主动恢复时仅合并本人、同一记录、版本匹配且仍可编辑的分区。版本冲突时保留本机输入供对照。

| 优先级 | 条件 | 分区初值 |
| --- | --- | --- |
| 1 | 他人锁定 | 正式内容，只读。未提交的本地输入另存，不提交 |
| 2 | 手动选择的驳回记录涉及该区，且可恢复 | 直接载入该驳回稿，即使存在本人同区待审稿 |
| 3 | 未命中以上条件且有本人待审稿 | 本人的当前待审稿 |
| 4 | 其余情况 | 最新正式内容 |

同一会话的重渲染、预检和状态刷新不能再次回填驳回稿并覆盖手工输入。仅查看驳回稿而未恢复上次草稿时，自动保存不能用初始表单覆盖旧草稿。

5. 「放弃草稿」仅删除本会话的本地改动，重新应用上述取值规则。「使用当前版本」只撤下选中区的驳回内容并显示本人待审值或正式值，已有手工修改时先提示。两者都不撤销待审记录。选择后刷新当前分区的编辑器实例，防止旧的 Markdown 缓冲再次覆盖。
6. 提交前发现新锁，先保存该区真实输入，再用正式值替换只读区。自动保存不能用只读快照覆盖被保留的输入。只有本次草稿中所有改动均已确认成功、无变化或明确放弃，才调用 `CompleteAsync`。部分成功时只清已确认的分区。草稿写入失败时保留内存输入并提示，不能误报已保存。
7. 收藏夹和游玩弹窗保持现有会话方式，不新增常驻本地草稿。保存失败保留当前表单与错误提示，避免在处理失败后关闭弹窗。

## 10. 实施顺序和兼容性

| 顺序 | 落点 | 交付标准 |
| --- | --- | --- |
| 1 | `DataModel/ViewModel`、`APIServer/Application` 和五类控制器 | 固定操作映射、授权及锁查询，修正第 3 节错误。给 22 个操作补充表驱动测试 |
| 2 | API 编辑读取、`ExamineService` 和领域映射 | 提供完整表单、锁定区正式内容、按入口回填驳回稿或待审稿及创建组识别。验证所有读取零写入 |
| 3 | API 分区保存、创建恢复、个人保存 | 处理无变化、版本冲突、事务复核和同对象的创建重提。沿用原审核权限、撤销及直接生效规则 |
| 4 | [SDK.MainSite](../../CnGalWebSite/CnGalWebSite.SDK.MainSite) 的 `Models`、`Abstractions`、`Commands` 和相关查询 | 读取状态、按分区筛选请求和返回结果，验证实际发出的请求路径、数量及请求体 |
| 5 | [MainSite.Shared](../../CnGalWebSite/CnGalWebSite.MainSite.Shared) 的 `Pages`、`Services/Editing`、`Components/Features` 和 `Components/DesignSystem` | 普通编辑与重新编辑共用锁定行为，再接入记录入口、恢复提示、个人弹窗和草稿合并。遵循[前端编码规范](frontend-standards.md) |
| 6 | [UnitTest](../../CnGalWebSite/CnGalWebSite.UnitTest) 和[浏览器验收夹具](../../CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md) | 完成第 11 节矩阵。通过后更新[现有编辑文档](entry-editing.md) |

先上线兼容旧客户端的 API，再上线 SDK 与新站点。原分区接口保留原请求格式，所有写入方都受服务端权限和锁检查约束。新站点遇到缺少新契约的 API 时提示服务版本不匹配，不能在锁状态未知时降级成空模型提交。回退时先回退新站点，已创建的审核记录仍符合原有数据结构，无需回滚数据库迁移。

## 11. 验收矩阵

以下为实施后的验收要求。自动化测试同时检查界面状态、SDK 实际请求和数据库写入结果，不能仅凭页面出现「提交成功」判断通过。

| 场景 | 必须验证的结果 |
| --- | --- |
| 入口与鉴权 | 作者可由通知、详情、个人列表进入。匿名、其他账号、伪造对象 ID、跨类型、待审或已通过记录均无法借恢复接口取回内容 |
| 22 个分区逐一恢复 | 每次只回填目标区，其他区保留当前值，完整编辑器可用。检查 Markdown、图片、音频、官网、附加信息、标签及双向关联 |
| **同一分区已有本人待审稿** | 驳回稿 A、待审稿 B、本地旧草稿 C 内容不同。点 A 的「重新编辑」直接看到 A，无二选一弹窗，B 和 C 均不覆盖 A。点「继续编辑」看到 B。打开、取消均不修改 B |
| **同区提交** | A 与正式值、B 均不同时，不再键入也可提交。普通用户提交后 B 的 ID 不变，内容更新为本次提交值。A 原样保留，无第二条待审记录。若提交值与 B 相同则连申请时间也不变。若 B 在打开后变化且提交值不同，则提示冲突 |
| 同区不同字段 | A 只改标题，B 只改主图。重编显示 A 的标题和正式主图，提交前可看到与 B 的主图差异。选择「使用当前版本」可只还原这一区，其他区手工输入保留 |
| 其他分区有本人待审 | 修改介绍并提交所有未锁定区，只写介绍。其他待审稿的 `Id`、`Context`、`ApplyTime`、前置关系均不变 |
| 全部与当前编辑值相同或同时改两区 | 前者无审核写入，后者仅对应两区有变化。验证待审上限、直接生效权限及无变化时的准确提示 |
| 每个分区分别锁定 | 轮流锁定 22 个分区。正式内容可读、无他人待审数据，不能输入、导入、上传或排序。锁定区含历史无效值时也不参与校验。网络层该区 POST 为零 |
| 锁定数量 | 词条锁 1 区发 7 个 POST，锁 2 区发 6 个，全部锁定发 0 个。普通编辑和重编结果一致。绕开 SDK 直接提交锁定区也不能写入 |
| 锁定映射 | 词条主要信息与介绍、音频与官网互不误锁。同 ID 的词条和视频独立。标签和周边使用与审核 ID 不同的对象 ID。文章正文被锁时仍可改关联 |
| 重编目标被锁 | 目标显示正式内容并明确未恢复。其他区可提交，原记录保留。解锁后主动重新加载，仍以选中的驳回稿为目标，普通编辑按当前内容载入 |
| 跨区控件与联动 | 文章主要信息、补充信息及正文按实际操作独立受控。Steam 导入、类型切换、弹窗确认和延迟上传完成均无法写入锁定区 |
| 提交期间状态变化 | 预检前加锁时不发该区请求。预检后加锁由 API 拒绝。已有成功区不重复写入，未提交区输入可找回。服务器发生新变更时旧值不会覆盖新版 |
| 首次创建 | 主记录和连带驳回子记录均能恢复同一组，只有主要信息也可恢复。对象数量不增加，新子记录仅依赖新主记录。主通过后单独驳回的子项只恢复本区 |
| 创建重试和权限 | 打开时已有本人待审组，重合区载入驳回稿，提交不重复建组。打开后才出现新组则提示冲突。验证并发重提、失败回滚、他人占位对象、已发布对象、受限文章及锁定子区请求体缺省 |
| 四个个人操作 | 验证手动选中的驳回稿在同区优先、其他待审区及直接保存字段保留、对象 ID 不变。游玩记录行号与游戏 ID 特意使用不同值 |
| 草稿与异常 | 切账号、切记录、普通编辑与重编互不串稿。刷新、离页、自动保存、草稿损坏、部分成功、网络中断和过期响应均不覆盖已保存内容 |
| 历史与兼容性 | 驳回记录及其前置关系逐字段保持原值。已通过历史、原审核详情、通知链接、旧客户端和工具箱仍工作。无实体映射、迁移及数据库结构变化 |

测试分三层执行。领域与控制器复用 SQLite 夹具并检查实际变更列，SDK 用模拟 HTTP 记录发出的请求，浏览器使用本地模拟 API 验证桌面和移动端交互。MySQL 特有的行锁竞争与事务重试在隔离的 MySQL 环境验证，不以 SQLite 结果代替。
