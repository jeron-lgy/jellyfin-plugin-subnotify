# Jellyfin SubNotify 0.2.0 Beta 2 多 ABI 测试

当前开发包只用于非生产服务器的加载、权限边界、六种 Provider 投递和 Jellyfin Web 增强测试。10.9、10.10、10.11 必须使用各自的 ZIP。

## 1. 构建测试包

需要 .NET 8 与 .NET 9 SDK、Node.js/npm（用于 WebEnhancer 生成文件一致性检查）和 PowerShell 7：

```powershell
pwsh ./scripts/Build-AllPluginPackages.ps1
```

输出位于：

```text
artifacts/Jellyfin.SubNotify_10.9.0.2_jf10.9.zip
artifacts/Jellyfin.SubNotify_10.10.0.2_jf10.10.zip
artifacts/Jellyfin.SubNotify_10.11.0.2_jf10.11.zip
```

脚本会自动执行 restore、Release build、测试、程序集版本检查和 ZIP 内容白名单检查。

## 2. 安装前提

- 只安装文件名与 Jellyfin 大版本一致的包；不要跨 ABI 混装，也不要装入 12.x。
- 使用独立测试服务器，并先备份 Jellyfin 配置目录。
- 首轮只配置专用测试 Webhook，不要使用生产 Token。此版本会真实发送测试消息和匹配通知。

## 3. 手动安装

1. 停止 Jellyfin Server。
2. 在 Jellyfin 的插件目录下创建 `Jellyfin SubNotify` 文件夹。
3. 将 ZIP 内容解压到该文件夹根目录，确保 DLL 路径为：

   ```text
   plugins/Jellyfin SubNotify/Jellyfin.Plugin.Subscriptions.dll
   ```

4. 启动 Jellyfin Server。

Docker 的插件目录通常位于 `/config/plugins`。原生安装请以 Jellyfin 日志中显示的配置目录为准。

只需保证 Jellyfin 原有 config/data 卷持久化。插件会通过 `IApplicationPaths.DataPath` 在 `jellyfin-subscriptions/data-protection-keys/` 创建自己的稳定密钥环，不需要再映射 `/root/.aspnet/DataProtection-Keys`。

## 4. 首次冒烟检查

依次确认：

1. Dashboard 的 Plugins 页面出现 `Jellyfin SubNotify`，配置页副标题为“订阅通知增强”。
2. 插件配置页应能读取和保存功能开关、用户/目标限制、延迟/聚合/重试参数，并显示不含用户、URL、凭据或正文的运行诊断。
3. Jellyfin 日志包含：

   ```text
   Jellyfin SubNotify database schema 8 is ready
   Jellyfin SubNotify Data Protection key ring is ready
   ```

4. Jellyfin data path 下出现：

   ```text
   jellyfin-subscriptions/subscriptions.db
   jellyfin-subscriptions/data-protection-keys/
   ```

5. 使用一个普通用户的测试 Token 请求：

   ```http
   GET /Subscriptions/Status
   X-Emby-Token: <test-user-token>
   ```

   预期 `writeApiReady`、`deliveryReady` 和 `webEnhancerReady` 均为 `true`，`webEnhancerStatus` 为 `installed`，且 `generic_webhook`、`feishu_webhook`、`serverchan`、`pushplus` 的 `implemented` 与 `available` 均为 `true`。尚未配置服务器级凭据时，`wxpusher` 与 `ntfy` 都应为 `implemented=true`、`available=false`、`availabilityReason=admin_setup_required`。

6. 管理员先在 WxPusher 创建一个标准应用，再在插件配置页的“WxPusher 标准应用”区保存测试 appToken。页面和 API 只能返回 `AT_····xxxx` 提示，不能回显 token。刷新 `/Subscriptions/Status` 后 `wxpusher.available` 应变为 `true`。普通用户在“我的订阅”添加 WxPusher 渠道，生成二维码、微信扫码后最多等待一个轮询周期，渠道应自动创建并收到固定安全测试消息。关闭面板后服务器不应继续收到浏览器轮询；更换标准应用后用户应重新扫码。

   ntfy 管理配置同时显示 Android 与 iPhone 安装地址。已有配置缺少这两个字段时，Android 自动使用 ntfy 根地址下的 `/download/ntfy-android.apk`，iPhone 自动使用中国区 App Store。普通用户打开 ntfy 订阅信息后应看到两个本地生成的安装二维码，以及独立的 Android 一键订阅二维码；下载地址只能是无用户信息、无 fragment 的 HTTPS URL。

7. 使用同一普通用户 Token 创建默认 Generic Webhook 渠道（目标必须解析为公网 IP）：

   ```http
   POST /Subscriptions/Channels
   X-Emby-Token: <test-user-token>
   Content-Type: application/json

   {
     "name": "测试 Webhook",
     "provider": "generic_webhook",
     "configuration": {
       "url": "https://your-test-endpoint.example/hook",
       "authorization": "Bearer test-only-token"
     },
     "privacyLevel": 2,
     "isDefault": true
   }
   ```

   返回内容不得包含 `configuration`、URL 路径、查询参数或 authorization；`configHint` 只能显示 origin。

8. 请求 `POST /Subscriptions/Channels/{channelId}/Test`，预期收到固定的无媒体信息测试消息。

9. 通过 `POST /Subscriptions` 创建 Actor、Library 或 Tag 订阅，然后向测试库加入一部新电影或一集剧集。等待配置的元数据延迟后，预期只收到符合当前用户访问权限和渠道隐私等级的通知。
10. 分别保存“标准通知”和“隐私通知”后，以渠道列表的徽标确认保存值，再各触发一次真实 ItemAdded：标准通知应按“演员上架了标题 / 媒体库新增了标题 / 标签新增了标题”显示，标签和媒体库模板另附演员；多类命中按演员、标签、媒体库优先只展示一次。隐私通知不能显示具体名称、标题或演员。“发送测试”固定无媒体内容，不用于验证真实通知正文。

   “我的订阅”中的订阅管理应分为演员、标签、媒体库三个分类，并分别显示数量；搜索、暂停和启用只作用于当前分类，切换分类会清空旧搜索条件。面板底部默认显示最近 5 条投递；“查看全部”进入二级页面，每页 20 条并可前后翻页。记录应显示等待、重试、成功、失败或跳过状态；失败/跳过记录允许手动重新投递，但 Dispatcher 仍会重新执行用户、媒体、订阅和渠道检查。管理员诊断应显示不含媒体/用户标识的最近事件状态与安全 outcome code。

11. 登录 Jellyfin Web 并进行完整刷新。用户头像旁应出现“我的订阅”入口，页面右下角不应再出现悬浮订阅按钮。演员详情的原生“更多”菜单只应出现一个动态操作：未订阅时显示“订阅演员”，订阅后重新打开菜单显示“取消订阅演员”；媒体库卡片的原生菜单同样只显示“订阅媒体库”或“取消订阅媒体库”之一。媒体库页可订阅媒体库；媒体详情页列出演员和标签，并默认使用该媒体所属媒体库作为范围。渠道界面应按状态 API 的声明式 capability 创建 Generic Webhook、飞书 Webhook、Server酱、PushPlus、WxPusher 或 ntfy；尚未配置服务器级集成的 WxPusher/ntfy 仍应显示为禁用选项并提示管理员前往插件配置页，不能静默消失。表单型渠道不回显密钥，WxPusher 只允许扫码创建，ntfy 只允许生成随机 Topic。所有渠道都应支持安全测试、健康状态、停用和两步删除；订阅编辑器可切换范围、启停和渠道覆盖。未知 Web index hash 必须不注入 UI，并在状态 API 中返回 `unsupported_index`。

12. 在管理配置页点击“准备卸载”。预期页面显示“已恢复，可以安全卸载”或“无需恢复，可以安全卸载”，`index.html` 为原始 SHA-256。重复点击必须幂等。若备份缺失、当前 index 被修改或备份哈希错误，页面必须显示“被阻断”及原因，并返回 `restore_backup_not_found`、`restore_blocked_modified_index` 或 `restore_blocked_invalid_backup`，不得覆盖文件。

13. 只有第 12 步确认可以安全卸载后，才能从插件目录或插件仓库卸载并重启。该操作不会删除 `subscriptions.db`、插件密钥环或配置；需要清理时必须在停止 Jellyfin 后按精确路径另行备份和删除。

## 5. 当前预期限制

- 当前图形界面覆盖媒体库、Actor、Tag、用户菜单、六种 Provider 和订阅高级编辑；独立人物/标签页没有库上下文时会明确使用全部授权媒体库。
- Generic Webhook、飞书 Webhook、Server酱、PushPlus、WxPusher 和 ntfy 已实现并通过单元/协议测试；Server酱、飞书和 ntfy Android 已完成实机投递。ntfy iOS、WxPusher 真实扫码/投递，以及最终发布包的多渠道回归仍待测试。Gotify 和 Synology Chat 当前不在开发范围。
- Generic Webhook 默认阻止 localhost、私网、链路本地、保留地址、DNS 混合解析和 HTTP 重定向，因此不能直接指向局域网 NAS。
- 真实 Jellyfin 10.11.11 已完成插件加载、普通用户 API、Movie ItemAdded、四类 Web 入口、渠道/高级编辑、数据迁移、密钥重启解密和管理员配置诊断验收；最终发布包的 Episode 聚合、待处理事件重启恢复、账号切换和准备卸载仍待实机验收。并发租约已由自动化数据库测试覆盖。
- 发布 ZIP 不携带 .NET 框架或原生 SQLite；它使用 Jellyfin 进程提供的运行库。旧宿主的已知风险按精确包/版本/advisory 记录在 `build.host-vulnerabilities.json`，详见 `docs/release-checklist.md`。
- 测试完成后先执行“准备卸载”，确认恢复成功，再删除插件文件夹；SQLite 数据库和插件密钥环默认保留，避免误删测试记录。

若插件未加载，不要反复覆盖文件。先保留完整 Jellyfin 启动日志，重点检查 `Jellyfin.Plugin.Subscriptions`、程序集版本、依赖解析和 SQLite 初始化错误。
