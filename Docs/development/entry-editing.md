# 词条编辑与审核

以修改已有词条的名称为例。详情页的数据、用户正在编辑的表单、已经通过审核的历史版本是三种不同的视图。

1. **查看和编辑。** `GET /api/entries/GetEntryView/{id}` 返回详情视图。进入编辑页时，[EntryCommandService](../../CnGalWebSite/CnGalWebSite.SDK.MainSite/Commands/EntryCommandService.cs) 分别获取主要信息、附加信息、正文、相册、关联、标签、音频和官网信息。`GET /api/entries/EditMain/{id}` 返回主要信息的编辑模型；服务端会检查该分块是否被锁定，并把当前用户已有的待审核修改应用到模型上。
2. **提交分块。** 客户端将主要信息模型 POST 到 `/api/entries/EditMain`。[EntriesAPIController](../../CnGalWebSite/CnGalWebSite.APIServer/Controllers/EntriesAPIController.cs) 处理名称边界空白、查重并检查编辑限制。[EntryService](../../CnGalWebSite/CnGalWebSite.APIServer/Application/Entries/EntryService.cs) 比较修改前后的实体；主要信息没有实际差异时返回成功，不新建记录。
3. **保存和生效。** 有差异时由 `SaveAndApplyEditRecord` 保存审核记录，并按权限与审核规则决定是否直接应用。提交成功不等于修改已经对所有读者可见。创建词条走 `EstablishEntry`，不要把一整份新词条当作已有词条的主要信息提交。
4. **验证历史。** 查看两个已通过版本的差异，应使用历史对比接口，而不是用当前详情反推旧值。[编辑记录与审核详情测试](../../CnGalWebSite/CnGalWebSite.UnitTest/Fixtures/Examine.md)提供 SQLite 和本地浏览器夹具，说明了正文、审核状态及历史回放的验收方式。
