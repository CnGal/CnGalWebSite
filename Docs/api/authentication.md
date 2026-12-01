# 账号与认证

鉴权中心负责注册、登录、账号管理和签发令牌；主站 APIServer 负责读取与编辑业务数据。不要把用户密码发给主站内容 API，也不要把旧客户端的 `api/account/` 调用顺序当作新版主站的登录协议。

新版主站的登录入口是 `GET /authentication/login`。浏览器跳转到鉴权中心完成登录，回到已注册的 `/signin-oidc` 地址后，由宿主保管令牌并建立 Cookie 会话。退出使用 `POST /authentication/logout`。端点见[宿主认证路由](../../CnGalWebSite/CnGalWebSite.SDK.MainSite.AspNet/Extensions/EndpointRouteBuilderExtensions.cs)，授权码、作用域与会话配置见[认证服务注册](../../CnGalWebSite/CnGalWebSite.SDK.MainSite.AspNet/Extensions/ServiceCollectionExtensions.cs)。

第三方客户端需要注册自己的客户端标识、回调地址和所需作用域。访问需要登录的主站内容接口时，在 HTTPS 请求的 `Authorization: Bearer <access_token>` 中传递具有 `CnGalAPI` 作用域的访问令牌，不要使用 ID token。允许匿名的详情接口可不传令牌。角色权限与特定操作的其他条件以接口声明为准。

在本地验证：按[本地运行](../development/HowToRun.md)创建开发客户端，并让主站、API 与鉴权中心使用匹配的本地地址。迁移或种子不会创建可登录的普通用户；登录与注册仍使用鉴权中心配置的人机验证。
