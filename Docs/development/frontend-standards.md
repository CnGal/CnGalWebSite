# 主站前端编码规范（Blazor + SDK）

## 1. 适用范围

本规范适用于以下主站项目：

- `CnGalWebSite.MainSite`（Host 启动层）
- `CnGalWebSite.MainSite.Shared`（页面/组件层）
- `CnGalWebSite.SDK.MainSite`（核心通信、映射与聚合层）
- `CnGalWebSite.SDK.MainSite.AspNet`（OIDC、身份与宿主适配层）

目标：在 `.NET 11` 下落地"**静态 SSR 优先 + 按页交互 + SDK 统一数据出口**"，并形成可评审、可检查、可维护的工程标准。

---

## 2. 架构总原则（强制）

### 2.1 分层职责（MUST）

- `MainSite` 负责启动、认证接入、中间件、根文档、路由、静态资源、健康检查、Circuit 服务及 HTML 缓存策略，不承载业务页面逻辑。
- `MainSite.Shared` 负责页面、布局、组件、纯 UI 状态、浏览器控制器与编辑会话；其 C# 代码不直接发业务 HTTP 请求。Markdown 编辑器保留浏览器端图片直传的既有协议，且不向浏览器注入宿主访问令牌。
- `SDK.MainSite` 负责 API 请求、DTO/ViewModel 映射、页面聚合、公共缓存、取消与错误标准化，不依赖 ASP.NET 宿主。
- `SDK.MainSite.AspNet` 负责 OIDC/Cookie 认证、令牌存储与刷新、`ICurrentUserAccessor` 实现、认证端点及宿主 HttpClient 适配。
- 前端访问后端必须经过 SDK（禁止绕过 SDK 直连业务接口）。

### 2.2 渲染策略（MUST）

- 默认页面使用静态 SSR。
- 仅在存在明确交互必要性时，在页面根组件声明 `@rendermode InteractiveServer`；编辑页和后台页可使用 `@rendermode @(new InteractiveServerRenderMode(prerender: false))`。
- 静态页中仅登录后可见的局部控件（如点赞、收藏、评分、评论等）可单独声明 `@rendermode InteractiveServer`，并通过 `AuthorizeView` 或等效机制控制可见性。
- 禁止在 `App.razor`、`Routes.razor`、`MainLayout.razor` 整体启用交互渲染；布局内确有必要的局部交互组件可单独声明。

### 2.3 依赖方向（MUST）

- 允许依赖：`MainSite -> MainSite.Shared -> SDK.MainSite`；`MainSite -> SDK.MainSite.AspNet -> SDK.MainSite`。
- 禁止依赖：`SDK.MainSite -> MainSite.Shared`、`MainSite.Shared -> APIServer 具体实现`。
- `MainSite.Shared` 当前引用 `CnGalWebSite.Extensions` 与 `SDK.MainSite`。
- `SDK.MainSite` 当前引用 `CnGalWebSite.DataModel`、`CnGalWebSite.DrawingBed.Models`、`CnGalWebSite.Extensions`、`CnGalWebSite.TimedTask.Models`。
- `SDK.MainSite.AspNet` 引用 `SDK.MainSite` 与 `Microsoft.AspNetCore.Authentication.OpenIdConnect`。

---

## 3. SDK 设计规范（重构核心）

### 3.1 接口分层（MUST）

- SDK 服务按语义拆分：
  - `Queries/`：只读查询（如 `HomeQueryService`、`EntryQueryService`、`SpaceQueryService`、`TagQueryService`、`ArticleQueryService`、`VideoQueryService`）；`IEntryPageQueryService` 等页面聚合接口也在此层实现。
  - `Commands/`：写操作，覆盖词条、文章、视频、标签、空间、抽奖、周边、收藏夹、评论、工具箱、文件、审核、后台与展会等。
- 认证请求构造位于 `Auth/MainSiteAuthRequestService`；OIDC、令牌和宿主认证适配位于 `SDK.MainSite.AspNet/Auth/`。
- 交互页不得直接拼接 API 路径；路径细节只允许存在于 SDK 内部。

### 3.2 契约设计（MUST）

- 对外暴露接口位于 `Abstractions/`，常规命名为 `I{Domain}{Query|Command}Service`；页面聚合接口为 `I{Domain}PageQueryService`，身份访问为 `ICurrentUserAccessor`。
- 面向页面的聚合结果模型放在 `Models/`；模型内部可组合 DataModel/DTO，但页面不直接发 HTTP。
- 所有 SDK 异步接口必须支持 `CancellationToken`。

### 3.3 返回结果模型（MUST）

- 统一使用 `SdkResult<T>` 结果对象：
  - 成功：`Success=true` + `Data`
  - 失败：`Success=false` + `SdkErrorModel(Code, Message, StatusCode)`
- 使用 `SdkResult<T>.Ok(data)` 和 `SdkResult<T>.Fail(code, message, statusCode)` 工厂方法创建结果。
- 禁止把异常原样抛到页面层作为常规流程控制。
- 页面层只消费"可展示的错误语义"，不处理底层异常类型分发。

### 3.4 容错与日志（MUST）

- Query 服务继承 `QueryServiceBase`，复用 `GetAsyncWithBody`、`Deserialize<T>`、`TrimForLog` 及模板方法 `GetSingleAsync`、`GetListSafeAsync`、`GetResultSafeAsync`、`GetAsync`、`PostAsync`。
- Command 服务继承 `CommandServiceBase`，复用 `GetFromJsonAsync`、`PostAsJsonAsync`、`PostAsJsonRawAsync`、`ReadResponseAsync`，序列化统一使用 `SdkJsonSerializerOptions.Default`。
- 每个外部调用必须覆盖 HTTP 非成功、反序列化失败和运行时异常；取消不得伪装为有效空数据。
- 日志必须包含 `Path`、`StatusCode`、`BaseAddress`、业务 `ErrorCode` 等定位信息。
- `TrimForLog` 当前只输出响应体长度并省略正文，禁止在普通日志中输出私人响应正文、令牌或认证票据。

### 3.5 序列化与兼容（MUST）

- 全 SDK 统一使用 `SdkJsonSerializerOptions.Default`，禁止服务内各自 new 不同配置。
- `SdkJsonSerializerOptions` 配置：
  - `JsonSerializerDefaults.Web`（camelCase 命名）
  - `PropertyNameCaseInsensitive = true`
  - 注册 `JsonStringEnumConverter`（兼容 APIServer 返回的字符串枚举值）
  - 注册 `DateTime` / `DateTime?` 转换器（API 按 UTC 传输，站点内部按本地时间处理）
- Command 服务中的 `GetFromJsonAsync` / `ReadFromJsonAsync` 调用也必须传入 `SdkJsonSerializerOptions.Default`。
- 传给交互根的初始模型中，可空 `required` 成员使用 `[JsonIgnore(Condition = JsonIgnoreCondition.Never)]` 保留显式 `null`，避免 Blazor 参数还原失败；不要全局放宽必需成员校验。

### 3.6 DI 注册规范（MUST）

- 所有注册统一通过 `AddMainSiteSdkCore` / `AddMainSiteSdk` 完成。
- Core 按 API、图片 API、任务 API 分别创建命名 HttpClient，并配置标准弹性处理器；只有显式标记 `AllowReplay` 的请求允许重试。写接口必须使用 POST，`GetFromJsonAsync` 仅用于可安全重试的 GET 读取。
- AspNet 注册 `ICurrentUserAccessor`、`CircuitTokenStore`、`AuthenticationCircuitHandler` 与 `AuthenticatedSdkClients`，并由后者以非拥有式传输桥接创建带身份的 HttpClient。
- 不再使用 `AddHttpClient<TInterface, TImpl>` + `AccessTokenHandler` 的旧注册模式。

### 3.7 模型映射（SHOULD）

- SDK 内部完成 DTO/DataModel -> ViewModel 映射，页面不做二次业务组装。
- 进行字段兜底（空字符串、默认链接、空集合）保证页面渲染稳定。

---

## 4. Blazor 页面与组件拆分规范

### 4.1 页面职责（MUST）

- `Pages/{Domain}/{PageName}.razor` 只负责：
  - 路由声明
  - 页面级数据装配（调用 SDK）
  - 页面骨架与区域编排
  - 加载态、错误态、成功态三分支渲染
- 页面中禁止出现复杂可复用 UI 结构（抽取到组件层）。
- SEO 由每页单个 `CgPageMeta` 统一设置标题、描述、主图与 JSON-LD；`CgStructuredData` 只输出数据标签。
- 关闭预渲染的路由页使用 `@attribute [RouteTitle("页面名称")]`，由 `Routes.razor` 在首屏输出 `CgPageMeta`。共用创建和编辑路由的页面可设置 `EditTitle`，在路由参数 `Id` 为正数时使用编辑标题。
- 可被 CDN 共享的页面须通过 `PageResponseState` 标记成功/失败；主数据失败时返回 `Failed`，不得让错误页进入公共缓存。

### 4.2 组件分层（MUST）

- `Components/DesignSystem/`：基础组件（Button/Input/Modal/ConfirmDialog/ShareButton/Card/Badge/Skeleton/IconButton/EmptyState/ErrorState/PageHeader/Avatar/Divider/编辑器通用基元/图表/上传/SEO 等），当前 68 个 `.razor` 组件，除 `UserAtmosphere` 外使用 `Cg` 前缀。
- `Components/Features/{Domain}/`：业务组件，当前覆盖 `Admin`、`Analytics`、`Article`、`Comment`、`Commodities`、`Entry`、`Examine`、`Expo`、`FavoriteFolder`、`Home`、`Kanban`、`Lottery`、`Message`、`Perfections`、`Periphery`、`Space`、`Tag`、`Toolbox`、`Video`；按 `Detail/`、`Editor/` 等子目录分组。
- `Components/Layout/`：布局辅助组件（`UserMenu`、`CreateMenu`、`ThemeToggle`、`UserSessionTracker`、`FloatingActionToolbar`、`KanbanToggleContainer`）。
- `Layout/`：全局壳（`MainLayout`、`AdminLayout`），不承载业务查询逻辑。

### 4.3 组件 API 设计（MUST）

- 参数命名语义化：`Variant`、`Disabled`、`CurrentPage`、`OnClose`。
- 事件统一使用 `EventCallback` / `EventCallback<T>`。
- 可双向绑定组件必须遵循 `Value` + `ValueChanged` 模式。
- 不可变输入优先，避免子组件修改父状态。

### 4.4 生命周期规范（MUST）

- 首次加载优先 `OnInitializedAsync`。
- 依赖路由参数变化的加载逻辑使用 `OnParametersSetAsync`（如详情页、编辑页与个人空间页）。
- 页面必须传递 `CancellationToken`，路由切换时取消旧请求，并在回写前核对请求代次。

### 4.5 交互边界（MUST）

- 静态页禁止引入仅交互页需要的脚本与状态逻辑。
- 如果页面只需局部交互，优先局部交互组件而非整页交互化。
- **仅登录可见控件的交互性**：静态页中仅登录后展示的控件（如操作按钮、互动入口等）允许声明 `@rendermode InteractiveServer`。这些控件必须被 `AuthorizeView` 包裹，对未登录用户不产生任何交互开销。
- 静态页中的其他局部交互根（如评论、评分、游玩记录、工具箱、看板娘等）也应独立声明交互模式，避免整页升级。

### 4.6 浏览器模块（MUST）

- `wwwroot/CnGalWebSite.MainSite.Shared.lib.module.js` 是唯一初始化入口，负责注册 IME 事件、`cg-image-gallery`、`cg-carousel`、`cg-autocomplete-menu`、`cg-select-menu`、`cg-date-panel`、`cg-edit-nav`、`cg-record-diff`、`cg-tabs`、组件生命周期与 `site-shell`。
- 专用实现放在同名 `.razor.js`；自动挂载契约是 `mount(root, { signal }) => { update, dispose, suspend?, resume? }`，使用 Light DOM。
- 异步初始化必须检查连接代次与取消信号；`update` 幂等，`dispose` 幂等并清理监听、观察器、定时器、动画及对象 URL。
- 组件发现不得依赖全局扫描；局部内容变化使用 `observeContent` 等局部观察，并排除嵌套实例。`cg-owned` 只负责 DOM 移除时释放控制器。
- 初始化失败必须清理并显示可重试状态（`data-cg-module-error` / `data-cg-module-retry`），不得吞错。

### 4.7 编辑会话与草稿（MUST）

- 编辑会话按领域、按编辑根创建，不能作为整个 Circuit 的共享实例；页面切换由 `EditSessionHost<TSession>` 管理。
- 七种有草稿的领域会话组合 `EditDraftController<TDraft>`；收藏夹保持直接保存语义，不接入不存在的草稿格式。
- `DraftSaveLoop` 每十秒串行保存修改快照；保存、提交和丢弃共用互斥入口，提交前合并编辑器输入。
- 草稿读取失败时暂停自动保存；仅明确提交成功或用户丢弃时删除，失败或结果不确定时保留。
- 柱状图、折线图和饼图通过 `CanvasChartController` 统一创建、更新、重试和释放。

---

## 5. 样式与 Design System 规范

### 5.1 级联层与 Token-first（MUST）

- 全局样式严格遵循 CSS Cascade Layers 声明顺序：`@layer reset, tokens, base, surfaces, components;`（其中 `components` 预留给可选全局组件工具类；各组件 Blazor 隔离样式 `.razor.css` 有意保持未分层以自然高于 `surfaces`，而 `shell-states.css` 置于隔离样式包之后且不进 `@layer`，从而稳定覆写组件默认样式），入口按序加载于 `MainSite/Components/App.razor`（以及 `EditorHost/App.razor`）：
  1. `wwwroot/styles/design-tokens.css`：声明 `@layer` 顺序与明暗双主题全部 `:root` / `[data-theme="light"]` / `[data-theme="dark"]` 变量。
  2. `wwwroot/styles/base.css`：Reset、`box-sizing`、排版、`:focus-visible` 与 `.visually-hidden`。
  3. `wwwroot/styles/surfaces.css`：通用表面与交互卡片工具类。
  4. `wwwroot/styles/shell-states.css`：运行态全局状态覆写（如 `html[data-ai-mode]`、`html[data-ai-menu]`、AI 遮罩悬停解模糊等），置于隔离样式包之后且不进 `@layer`，确保稳定覆写组件默认样式。
- 核心 Token 分类（遵循 Material Design 3 扁平设计 × Apple HIG 克制留白）：
  - **M3 五档 Surface Container 阶梯与真毛玻璃**：`--cg-surface-container-lowest` / `-low` / `-default` / `-high` / `-highest`，兼容映射 `--cg-color-bg`、`--cg-color-surface`、`--cg-color-surface-subtle`、`--cg-color-surface-elevated`、`--cg-color-surface-hover`、`--cg-color-surface-active`、`--cg-color-surface-disabled`、`--cg-color-surface-glass`（`color-mix(in oklab, ...)`）。
  - **M3 State Layer 交互叠层**：`--cg-color-hover-overlay`、`--cg-color-press-overlay`，控件悬停/按压通过半透明前景叠层与温和颜色过渡表达，**禁止**伪 3D 顶边反光、按钮光泽渐变或按钮悬停上跳。
  - **三层边框与扁平轮廓控件边界**：`--cg-color-border-subtle`（装饰细线/卡片默认边框）、`--cg-color-border`（强调边界）、`--cg-control-border` / `--cg-control-border-hover`（扁平 1px 清晰轮廓线，聚焦态采用 `inset 0 0 0 1px` 锐利 2px 描边，零常态投影）。
  - **文字阶梯**：`--cg-color-text`、`--cg-color-text-muted`、`--cg-color-text-subtle`（均满足 WCAG AA ≥ 4.5:1）。
  - **语义色解耦（文字强调色 vs 实心填充色 vs 浅底提示色）**：
    - 主色文字/链接 `--cg-color-primary`（亮 `#2563eb` / 暗 `#7bb3ff`），实心按钮/激活胶囊填充 `--cg-color-primary-solid`（`#2563eb`，配 `--cg-color-on-primary: #ffffff` 对比度 `5.17:1`）及 `--cg-color-primary-solid-hover`；
    - 辅助/语义色同理拆分为 `--cg-color-{secondary|success|warning|error}-solid` 与 `--cg-color-{info|success|warning|error}-{bg|border|text}`；
    - 审核差异对比专用 `--cg-diff-{add|del}-{bg|strong|text|border}`。
  - **间距、同心圆角、字号、字重与行高**：`--cg-spacing-1` 至 `--cg-spacing-12`、`--cg-radius-sm/md/lg/xl/full`、`--cg-btn-radius`（`9999px` 胶囊按钮）、`--cg-control-radius`（`0.625rem` 表单控件）、`1rem`（`16px` 卡片）与 `1.5rem`（`24px` 模态框）形成同心视觉体系；`--cg-font-size-xs` 至 `--cg-font-size-3xl`、`--cg-font-weight-normal/medium/semibold/bold`、`--cg-leading-tight/normal/relaxed`。
  - **字体栈**：`--cg-font-family`（系统原生无衬线字体栈）与 `--cg-font-mono`（等宽字体栈）。
  - **克制阴影与焦点环**：仅浮层/抽屉/弹窗/Toast 使用环境阴影（`--cg-shadow-sm/md/lg/popover/modal`），常规按钮、输入框、静态卡片常态零投影；`--cg-focus-ring-shadow` / `--cg-focus-ring-error` 提供高对比焦点指示。
  - **统一控件、容器与 Z-Index 阶梯**：`--cg-control-height{-sm,,-lg}`、`--cg-header-height`（`4rem`）、`--cg-bottom-nav-height`（移动端仅存在 `.cg-bottom-nav` 时通过 `:has()` 激活）、`--cg-container-{narrow|prose|standard|wide|max}`、`--cg-z-{base|sticky|bottom-nav|fab|kanban|header|dropdown|nav-status|overlay}`。
  - **覆盖层、热力图、品牌与分类徽章**：`--cg-color-overlay`、`--cg-color-scrim`、`--cg-color-on-dark*`、`--cg-heatmap-lv0..4`、`--cg-color-brand-*`、`--cg-color-badge-*`、`--cg-rank-*`。
- 组件样式与页面样式禁止硬编码重复色值，优先消费 `--cg-*` 变量；颜色混合统一使用 `color-mix(in oklab, ...)`，禁止 `in srgb`。

### 5.2 样式隔离、表面材质与编码红线（MUST）

- 组件样式使用 Blazor CSS 隔离；有自定义样式的组件使用同名 `.razor.css`，无自定义 CSS 时禁止保留空 `.razor.css` 文件。
- 跨组件样式穿透仅在必要时使用 `::deep`，并在 PR 说明原因。
- **真毛玻璃严格受限**：`backdrop-filter: blur(14px) saturate(160%)` 配合 `--cg-color-surface-glass` 仅允许用于吸顶顶栏（置于 `::before` 伪元素避免截断固定定位子元素）、移动底栏、悬浮工具栏/看板操作组以及 `<dialog>::backdrop` / 遮罩层；**禁止**在不透明卡片、Hero、弹窗、浮层或 Toast 上叠加无效假毛玻璃。
- **禁止以下反模式**：
  - 禁止伪 3D 装饰：禁止在按钮/控件上使用光泽线性渐变、顶边高光/键帽斜角（`inset 0 1px 0`）、常规按钮/输入框静态投影、以及按钮/分页器悬停上跳（`translateY(-1px/-2px)`）；
  - 禁止 `transition: all` 或省略属性名的隐式过渡（必须显式列出过渡属性并配合 `@media (prefers-reduced-motion: reduce)`）；
  - 禁止在生产业务样式中使用 `!important`（`.visually-hidden` 与已加注释豁免的第三方编辑器样式除外）；
  - 禁止裸 `vh`（如 `100vh`），视口高度统一使用 `dvh` / `svh`；
  - 禁止在 `:focus-visible` 上直接写 `outline: none` 吞掉焦点（整卡伪元素焦点需保留 `outline-color: transparent` 以兼容 Windows Forced Colors 高对比模式）；
  - 禁止调用浏览器原生 `window.confirm()` / `window.alert()`，破坏性或不可逆操作统一使用 `CgConfirmDialog`。
- **优先复用 DesignSystem 基元与操作层级规范**：
  - 按钮使用 `CgButton`（支持 `primary`/`soft`/`secondary`/`outline`/`outline-primary`/`danger`/`soft-danger`/`ghost`/`ghost-danger`/`text`，并通过 `Icon`、`TrailingIcon`、`Loading`、`Async` 声明图标与加载态）；纯图标动作使用 `CgIconButton`（强制 `AriaLabel`，推荐附带 `Title`）。
  - 模态框页脚统一采用「左次右主」：`ghost` 变体“取消/关闭”（不加多余图标）居左，`primary` / `danger` 主提交按钮（带准确语义图标 + `Async` / `Loading`）居右。
  - 管理后台表格行操作色彩遵循统一语义：编辑 `primary`、查看/辅助动作 `ghost`、启用/显示/通过 `success`、置顶/降权/重置等警示项 `warning`、隐藏/删除/驳回 `danger`；页面跳转操作优先使用原生 `Href` 链接。
  - 勾选与拨动开关使用 `CgCheckbox`（`Variant="checkbox" | "switch"`），卡片使用 `CgCard`，语义标签使用 `CgBadge`（支持 `Dot` 状态点），二次确认使用 `CgConfirmDialog`，一键复制分享使用 `CgShareButton`，空态/错误态/骨架屏分别使用 `CgEmptyState`、`CgErrorState`、`CgSkeleton`，页头使用 `CgPageHeader`，头像/分割线使用 `CgAvatar`、`CgDivider`，编辑器列表/单选卡/图集网格复用 `CgRelevanceListEditor`、`CgCardRadioGroup`、`CgImageCardGrid`。

### 5.3 命名规范（MUST）

- 基础组件类名前缀统一 `cg-`（如 `.cg-btn`、`.cg-modal`、`.cg-card`、`.cg-icon-btn`）。
- 页面块级样式按页面语义命名（如 `.home-hero`、`.entry-detail`），避免通用歧义名。

### 5.4 可访问性（MUST）

- 可交互元素必须使用语义标签（`button`、`a`、`input`），纯图标动作统一使用 `CgIconButton`（强制提供 `AriaLabel` 与 `type="button"`）。
- 对话框与移动端抽屉优先使用原生 `<dialog>` + `showModal()`，复杂组件必须包含基本 ARIA（如 `role="dialog"`、`aria-modal="true"`、`aria-pressed`、`aria-current`）。
- 链接与按钮必须具备清晰 `:focus-visible` 焦点环与可感知文本，确保浅色、暗黑与高对比（`forced-colors`）模式下均可用。

### 5.5 图标生成与使用规范（MUST）

- 主站图标统一使用 `Components/DesignSystem/CgMdiIcon.razor`，禁止在业务组件中直接内联 SVG 路径数据。
- 图标名称必须使用 `@mdi/js` 导出的标准符号名（如 `mdiAccount`、`mdiControllerClassicOutline`），禁止自定义别名。
- 图标映射文件 `CgMdiIconMap.g.cs` 属于自动生成文件，禁止手工编辑。
- 当新增、删除或重命名任何 `mdi*` 图标引用后，必须在仓库根目录执行 `python mdi_extract.py` 重新生成映射文件。
- `mdi_extract.py` 会扫描 `MainSite.Shared` 与 `MainSite` 中的 `.razor` / `.cs` 文件并按实际使用生成最小映射；若报 `non-icon or unresolved names`，必须修正对应名称后再提交。
- 组件样式中若需从父组件调整 `CgMdiIcon` 尺寸/颜色，需遵循 CSS 隔离规则，使用 `::deep .cg-mdi-icon` 进行穿透，避免样式失效。
- 图标风格统一优先采用 `@mdi/js` **Outline（线性描边）** 家族以保持全局笔画粗细一致；实心（Filled）图标仅用于激活/已收藏/星级实心等二元状态切换。
- 具有实质业务语义的按钮（创建、保存、提交、导出、刷新、分享、筛选、删除等）应通过 `CgButton` 的 `Icon` / `TrailingIcon` 配置准确语义图标；模态框内的次要“取消”/“关闭”按钮保持纯文字 `Variant="ghost"` 以避免视觉噪声。
- 图标默认应标记 `aria-hidden="true"`；若图标承担语义信息，必须提供等价可读文本（可见文本或 `aria-label`）。

### 5.6 响应式设计规范（MUST）

- 推荐 mobile-first（`min-width`），允许在局部场景使用 `max-width`，全站 `@media` 仅允许使用以下 4 档断点阈值（对应 `max-width` 取减 1px，即 `639px` / `767px` / `1023px` / `1439px`；编辑器壳层为兼容既有浏览器契约测试保留 `1024px` 边界）：
  - `sm`：`640px`（大手机/手机横屏）
  - `md`：`768px`（平板竖屏）
  - `lg`：`1024px`（平板横屏/小笔记本）
  - `xl`：`1440px`（桌面）
- 浏览器基线目标为 Chrome/Edge ≥ 114、Firefox ≥ 125、Safari/iOS Safari ≥ 17.0（最低兼容 Chrome 111 / Firefox 121 / Safari 16.4），可直接采用 `@layer`、`@container`、`color-mix(in oklab, ...)`、`:has()`、`<dialog>`、`dvh`/`svh`、`inert` 与 `color-scheme`。
- **禁止使用 C# 条件渲染区分设备类型**（如旧站 `MiniModeContainer`），必须使用 CSS `@media` / `@container` 查询实现响应式适配；自适应网格统一采用 `minmax(min(100%, <min>), 1fr)` 防止 360px 窄屏溢出。
- 页面级、组件级均需验证 **360px 最小宽度** 下的基本可用性；可交互元素在粗指针（`@media (pointer: coarse)`）或移动端满足触控尺寸要求。
- 间距使用 `--cg-page-gutter`、`--cg-section-gap` 等响应式 Token，禁止在页面/组件中硬编码与断点相关的重复 padding 值。
- `MainLayout` 在移动端（`< 768px`）保留精简版 Footer（底部自动预留 `--cg-bottom-nav-height`），底部导航栏（`CgBottomNav`）在主 Tab 页面移动端展示。
- 新增页面 PR 必须附带移动端视窗截图（至少 375px 宽度）。

---

## 6. 命名、目录与代码风格

### 6.1 目录规范（MUST）

- `MainSite` 当前结构：
  - `Components/`（`App.razor`、`Routes.razor`、`Pages/`）
  - `Services/`（`PublicHtmlCachePolicy`、`IdleCircuitHandler`、`KanbanEventCircuitHandler`）
  - `Program.cs`、`appsettings.json`、`wwwroot/`
- `MainSite.Shared` 当前结构：
  - `Pages/{Domain}/`：`Admin`、`Article`、`Commodities`、`Entry`、`Examine`、`Expo`、`FavoriteFolder`、`Home`、`Lottery`、`Message`、`Perfections`、`Periphery`、`Space`、`Table`、`Tag`、`UserCenter`、`Video`。
  - `Components/DesignSystem/`：68 个基础组件及 `CgMdiIconMap.g.cs` 等辅助文件。
  - `Components/Features/{Domain}/`：按领域和 `Detail/`、`Editor/` 等子场景分组。
  - `Components/Layout/`：`UserMenu`、`CreateMenu`、`ThemeToggle`、`UserSessionTracker` 等。
  - `Layout/`：`MainLayout`、`AdminLayout`。
  - `Services/`：Toast、主题常量、MiniMode、设备识别、Circuit、页面响应状态、草稿与编辑会话、图表控制器、看板服务及 `ExternalLinkHelper` 等。
  - `Services/Editing/`：`EditSessionHost<T>`、`EditDraftController<T>` 及各领域 EditSession。
  - `wwwroot/`：设计 Token、`site-shell.js`、`component-lifecycle.js`、`dialog.js`、`edit-nav.js`、`canvas-controller.js` 等。
  - `Extensions/`：`AddMainSiteSharedServices`。
- `SDK.MainSite` 当前结构：
  - `Abstractions/`：查询、命令、页面聚合、身份与任务接口。
  - `Queries/`、`Commands/`：API 查询与写操作实现。
  - `Auth/MainSiteAuthRequestService.cs`。
  - `Models/`：页面模型、结果模型及 `ArticleEdit/`、`EntryEdit/`、`VideoEdit/`、`TagEdit/`、`PeripheryEdit/`、`SpaceEdit/`、`Files/`、`Comments/`、`Kanban/`、`Toolbox/` 等子目录。
  - `Infrastructure/`：`QueryServiceBase`、`CommandServiceBase`、`PublicDataCache`、`SdkRequestPolicy`、`SdkJsonSerializerOptions`、`SdkFailure`、`StaffBatchParser` 等。
  - `Services/Toolbox/`：工具箱业务编排与外站内容处理。
  - `Extensions/ServiceCollectionExtensions.cs`：`AddMainSiteSdkCore`。
- `SDK.MainSite.AspNet` 当前结构：
  - `Auth/`：OIDC、Cookie 刷新、令牌存储、`AccessTokenHandler`、`ICurrentUserAccessor` 实现及 `AuthenticatedSdkClients`。
  - `Extensions/`：`AddMainSiteOidcAuthentication`、`AddMainSiteSdk`、认证端点映射。
  - `Services/Toolbox/ToolboxLocalRepository.cs`。

### 6.2 命名规范（MUST）

- 页面组件：`{Domain}{Function}Page.razor`（如 `HomePage.razor`、`EntryDetailPage.razor`、`EntryEditPage.razor`）。
- 基础组件：`Cg{Component}.razor`（如 `CgButton.razor`、`CgEnumSelect.razor`）。
- 业务组件：`{Domain}{Feature}.razor`（如 `EntryHero.razor`、`HomeGameCard.razor`、`SpaceHero.razor`）。
- 业务组件按领域分组后可进一步按子场景分子目录，如 `Entry/Detail/EntryHero.razor`、`Entry/Editor/EntryMainEditor.razor`。
- Query Service：`{Domain}QueryService`，接口 `I{Domain}QueryService`。
- Command Service：`{Domain}CommandService`，接口 `I{Domain}CommandService`。
- Result 错误码：全大写蛇形，带领域前缀（如 `ENTRY_NOT_FOUND`、`HOME_ALL_REQUESTS_FAILED`）。

### 6.3 C# 编码风格（MUST）

- 开启空引用上下文（四个项目均已启用 `<Nullable>enable</Nullable>`），禁止关闭 `nullable`。
- 公共模型属性使用 `required init`（如 `SdkErrorModel` 中的 `Code`、`Message`）。
- 对外只读集合类型优先 `IReadOnlyList<T>`。
- 能表达"无结果"时返回空集合，不返回 `null` 集合。

---

## 7. 性能与稳定性规范

### 7.1 SSR 输出（MUST）

- 页面首屏必须可在无客户端交互脚本前提下展示核心内容。
- 避免在首屏输出中引入与当前页面无关的重型资源。

### 7.2 网络调用（MUST）

- 单页面多接口聚合由 SDK 统一编排；页面层禁止并发细节外泄。
- 同类聚合接口失败时采用"部分可用"策略（如 warnings），保证页面尽量可渲染。

### 7.3 异常降级（MUST）

- 页面必须提供失败态 UI（错误文案 + 可恢复动作）；`HomePage`、各类详情页和编辑页均已按此约定实现。
- 交互页面可使用 `ICgToastService` 进行轻量级操作反馈通知（成功/失败/警告/信息），服务通过 `AddMainSiteSharedServices()` 注册。
- 静态公共页面应通过 `PageResponseState` 上报结果，供 `PublicHtmlCachePolicy` 决定是否允许共享缓存。
- 不可恢复错误要有明确回退路径（返回首页、重试等）。
- Command 响应中的 4xx JSON 业务拒绝（`Successful=false` 且 `Error` 非空）应通过 `SdkResponse` / `SdkFailure` 保留业务提示和 HTTP 状态码；非约定格式及 5xx 响应继续显示通用 HTTP 错误，不直接回显响应正文。

### 7.4 缓存与身份（MUST）

- SDK 公共数据缓存只保存确认匿名、身份代次未变化的数据；`PublicDataCache.BeginQueryAsync` 每次查询捕获身份与失效代次。
- 写请求通过 `CommandServiceBase` 推进对应 API 来源的失效代次；旧代次结果不得回填。
- 缓存失效只影响缓存命中和回填，不把并发读取的正常快照或原始错误改为页面失败，也不因此重发请求；身份代次变化仍必须拒绝旧身份结果。
- 源站通过 `PublicHtmlCachePolicy` 判断 HTML 是否可共享，默认 `private, no-store`。页面必须通过 `PageResponseState` 标记成功，请求为 GET，响应为 200，用户未认证，无 `Authorization` / `Set-Cookie`，且不含 MiniMode 查询参数。请求允许携带主题 Cookie `cg-theme`、引导提示 Cookie `cg-ai-guide`、ESA 安全 Cookie `acw_tc`、`cdn_sec_tc` 和 Microsoft Clarity 统计 Cookie `_clck`、`_clsk`。源站对其他 Cookie 返回私有响应。若 ESA 已命中游客缓存，请求不会到达源站，因此还需执行下面的边缘隔离约定。
- AI 作品默认使用「遮挡」模式，切回默认时清除 `cg-ai-content`，通过 `cg-ai-guide` 单独记录引导关闭状态。其他展示模式仍使用 `cg-ai-content`，影响服务端渲染。
- 因此新增/改造静态公共页面时必须调用 `PageResponseState.Succeeded()` / `Failed(...)`；未上报结果的页面不会被共享缓存。

### 7.5 主站 Cookie 命名与边缘隔离（MUST）

统一在 `CnGalWebSite.SDK.MainSite/MainSiteCookieNames.cs` 声明名称。名称使用小写 ASCII 和短横线，既有认证与第三方名称保持原样。

| 类别 | 注册位置 | 开发约定 |
| --- | --- | --- |
| 身份认证 | `Authentication` | 保留 `__Host-cngal-main-site` 及全部分片，不在前端读取凭据。 |
| 影响服务端 HTML 的偏好 | `Ssr` | 新常量使用 `SsrPrefix + "language"` 这样的写法。保留 `cg-ai-content` 和 `cg-mini-mode` 两个历史名称。 |
| 纯前端偏好 | `Ui` | 新名称使用 `cg-ui-` 前缀。保留 `cg-theme` 和 `cg-ai-guide`。 |
| 安全与统计 | `External` | 按服务商名称登记。禁止用于选择首屏内容。 |

- 只要偏好改变首屏正文、布局、元数据或服务端数据查询，就用 `cg-ssr-`。不能让已放行的 UI Cookie 改为影响 SSR。需要时改用新的 SSR 名称，并在上线前处理旧值。
- `App.razor` 只通过 `data-cookie-*` 传递前端所需的公开名称，不输出用户 Cookie 值。`site-shell.js` 为旧版缓存 HTML 保留原名称回退。不要把浏览器存储键或事件名当作 Cookie 名称一起改动。
- 登记 UI 或第三方名称不等于加入共享白名单。确认 HTML 与匿名响应一致后，才能在 `PublicHtmlCachePolicy` 显式放行。认证、SSR 前缀及历史个性化名称优先拒绝共享。
- ESA 在查缓存前按请求头忽略大小写匹配登录名称、历史名称和 `cg-ssr-`，另行绕过 Authorization 和 ref。任意未知名称仍可能命中已有游客缓存。新增身份机制或更改前缀时，先验证边缘绕过，再发布源站。
- 验收时先用无 Cookie 请求预热相同 URL，再分别测试新偏好、大小写变体、混合统计 Cookie 和匿名请求。个性化请求应返回 `private, no-store` 且不命中，随后游客仍应命中原缓存。不得使用真实登录凭据做回归样例。

---

## 8. 测试与验收规范

### 8.1 最低测试要求（MUST）

- SDK Query/Command 服务：至少覆盖成功、HTTP 失败、反序列化失败三类用例。
- 页面组件：至少验证成功态、失败态两个渲染分支。
- 关键页面（首页、详情）需有基础回归测试。

### 8.2 PR 检查清单（MUST）

每个主站重构 PR 必须回答：

- 页面是否默认静态 SSR？若启用交互，必要性是什么？
- 是否新增或修改了 SDK 抽象接口？是否复用既有能力？
- 是否在 `MainSite.Shared` 出现了业务 API 直连？
- 是否新增硬编码样式值而未进入 Tokens？
- 是否覆盖了失败态与日志关键信息？
- 若改动涉及图标：是否仅使用 `CgMdiIcon`，并在图标引用变更后执行了 `python mdi_extract.py`？
- 新 Cookie 是否在 `MainSiteCookieNames` 分类登记，并补充 `PublicHtmlCachePolicyTests` 及必要的浏览器测试？
- 静态公共页是否正确使用 `PageResponseState`，并符合 `PublicHtmlCachePolicy`？
- 若改动浏览器模块：是否遵守 `mount(root, { signal })` 生命周期、取消与失败重试契约？
