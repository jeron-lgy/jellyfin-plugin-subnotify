# Jellyfin SubNotify 架构基线

## 1. 原则

- 服务端是事实来源；Web enhancer 只是客户端交互适配层。
- 权限检查发生在查询、创建订阅和投递三个边界，不能只靠隐藏 UI。
- Event、Rule、Aggregate、Delivery 分层，Provider 不承担业务规则。
- 持久化投递先于网络发送，幂等由数据库约束兜底。
- 所有外部渠道都被视为不可信网络边界。

## 2. 组件与数据流

```text
ILibraryManager.ItemAdded
        |
        v
EventCollector --有界队列/延迟--> MetadataResolver
        |                              |
        |                              v
        |                       ResolvedMedia
        |                              |
        v                              v
    运行状态                      RuleMatcher
                                       |
                                       v
                                  MatchResult
                                       |
                                       v
                                  Aggregator
                                       |
                                       v
                              LogicalNotification
                                       |
                         权限复核 + Deduplicator
                                       |
                                       v
                                  deliveries
                                       |
                                       v
                            NotificationComposer
                                       |
                                       v
                                  Dispatcher
                                       |
                                       v
                         INotificationProvider(s)
```

## 3. 项目边界

### `src/Jellyfin.Plugin.Subscriptions`

- `Api`：认证后的普通用户 API；请求 DTO 不包含 UserId。
- `Configuration`：管理员配置和 Dashboard 页面。
- `Domain`：枚举、实体、媒体解析结果和逻辑通知。
- `Data`：SQLite 连接、schema migration、repositories、受保护配置。
- `Events`：Jellyfin ItemAdded 订阅和有界队列。
- `Core`：解析、匹配、聚合、去重、组合与发送接口。
- `Providers`：可插拔 Provider 与注册表。

### `src/WebEnhancer`

独立 TypeScript/JavaScript 包，只通过 REST API 与插件通信。其路由监听、DOM selector、Jellyfin Web 版本探测和 mount/unmount 生命周期不能被后端引用。

## 4. 运行时模型

### 4.1 EventCollector

- 只接收 Movie 和 Episode，忽略虚拟项。
- 回调只做最小复制并尝试写入有界 Channel。
- 队列满时记录无敏感计数并触发可恢复的补扫机制；不能阻塞 Jellyfin 扫描线程。
- 消费者等待配置的 metadata delay 后重新按 ID 读取对象。

### 4.2 MetadataResolver

输出不可变 `ResolvedMedia`：Item、Series、Library、People、Tags、ProviderIds、Image reference。Episode 的 People 回退属于这里。

### 4.3 RuleMatcher

输入为某用户当前启用订阅与 `ResolvedMedia`。匹配顺序不影响结果，输出稳定的命中原因集合。Tag 使用 ordinal ignore-case exact match；Actor 优先 PersonId，重关联逻辑单独运行，不能在热路径里按名字模糊匹配。

### 4.4 Aggregator

- Movie key：`item:<item-id>`。
- Episode key：`series:<series-id>:window:<window-id>`。
- 先按用户和逻辑聚合对象合并订阅命中，再按渠道展开投递。
- batch window 是核心服务，不属于 Provider。

### 4.5 Deduplicator 与 deliveries

使用数据库唯一索引作为最终幂等保证。Dispatcher 只处理已持久化的 Pending/Retry delivery，并以租约或原子状态迁移避免并发重复发送。

### 4.6 NotificationComposer

Composer 先应用渠道的通知名称与 PrivacyLevel，再产生与 Provider 无关的标题、正文、图片 URL 和跳转 URL。通知名称默认 `Jellyfin`，按渠道保存并在进入 Composer 前完成长度和控制字符校验；Provider 只能进一步丢弃不支持的字段，不能恢复被隐私策略移除的字段。

通知正文使用 Dispatcher 投递时重新从 Jellyfin 解析的最新元数据，而不是 ItemAdded 回调中的早期快照。`Full` 条件式输出 Jellyfin 已存在的展示字段，缺失字段直接省略；`Private` 只保留内容标题、Episode 编号和年份；`HighlyPrivate` 不保留任何媒体字段。图片和详情链接必须来自明确可外部访问且安全的 URL，本地刮削图片路径不能直接发送给 Webhook。

### 4.7 Dispatcher / Provider

`INotificationProvider` 暴露 provider key、配置校验、脱敏提示、能力描述和发送方法。`NotificationProviderCatalog` 向 Web enhancer 提供声明式配置字段，避免每增加一种渠道就复制一套硬编码表单。Dispatcher 统一处理超时、取消、重试分类、渠道健康记录和日志脱敏。所有 Webhook 网络边界在 DNS 解析后拒绝非公网或混合地址，将连接固定到已验证 IP，禁用重定向、代理、Cookie 与自动解压，并限制响应头和响应正文；正文最多读取 64 KiB，仅供 Provider 判断业务响应码，禁止记录或回显。

当前 Provider key 固定为：

```text
ntfy
wxpusher
serverchan
pushplus
feishu_webhook
generic_webhook
```

每个渠道仍由当前 Jellyfin 用户独立创建；投递只从该用户的默认渠道或订阅级渠道覆盖中选取。表单型 Provider 的凭据保存在用户渠道中。WxPusher 与 ntfy 使用两层凭据模型：WxPusher 管理员配置标准应用 `appToken`，用户扫码保存自己的 UID；ntfy 管理员配置 HTTPS 根地址和受 ACL 限制的 write-only Access Token，用户渠道保存随机 192-bit Topic 与创建时的服务器地址。服务器级配置与用户级配置分别加密，普通渠道列表不返回 UID、Topic 或 Token。ntfy 管理员更换根地址后旧渠道必须重新开通，不能静默改投。Gotify 和 Synology Chat 不在当前开发范围。

WxPusher 的扫码创建属于 Provider 专用 setup handler，不进入 Dispatcher：浏览器请求 Jellyfin 创建短期会话，服务器向官方接口生成参数二维码；浏览器只在面板打开时以至少 10 秒间隔轮询 Jellyfin，服务器再查询扫码 UID。成功后 handler 创建普通 `notification_channels` 记录并发送固定安全测试消息；之后所有真实通知仍走 Composer、幂等 delivery、重试和渠道健康这条通用管线。

ntfy 使用 `topic_provisioning`，不伪造“设备已绑定”状态：服务器先创建加密渠道，再向当前用户显式返回服务器地址、随机 Topic、Android Deep Link 和 Web URL。Web enhancer 在本地生成二维码，不把 Topic 发送给第三方二维码服务。用户订阅后主动发送固定安全测试消息确认设备端链路；真实通知仍回到统一 Dispatcher。

## 5. API 设计

普通用户路由前缀：`/Subscriptions`。

```text
GET    /Subscriptions/Status
GET    /Subscriptions
POST   /Subscriptions
GET    /Subscriptions/{id}
PUT    /Subscriptions/{id}
DELETE /Subscriptions/{id}
GET    /Subscriptions/Channels
POST   /Subscriptions/Channels
PUT    /Subscriptions/Channels/{id}
POST   /Subscriptions/Channels/{id}/Test
DELETE /Subscriptions/Channels/{id}
POST   /Subscriptions/Providers/{provider}/SetupSessions
GET    /Subscriptions/Providers/{provider}/SetupSessions/{id}
DELETE /Subscriptions/Providers/{provider}/SetupSessions/{id}
GET    /Subscriptions/{id}/Channels
PUT    /Subscriptions/{id}/Channels
GET    /Subscriptions/Admin/Diagnostics
GET    /Subscriptions/Admin/Providers/WxPusher
PUT    /Subscriptions/Admin/Providers/WxPusher
DELETE /Subscriptions/Admin/Providers/WxPusher
POST   /Subscriptions/Providers/Ntfy/Channels
GET    /Subscriptions/Providers/Ntfy/Channels/{id}/Provisioning
GET    /Subscriptions/Admin/Providers/Ntfy
PUT    /Subscriptions/Admin/Providers/Ntfy
DELETE /Subscriptions/Admin/Providers/Ntfy
POST   /Subscriptions/Admin/WebEnhancer/PrepareUninstall
```

管理员诊断路由使用独立 Controller 和 `RequiresElevation` 策略，只返回兼容状态、Web 哈希前缀和聚合计数。所有普通用户 Controller 从 `User` Principal 获取 Jellyfin user ID。任何 DTO 增加 UserId 字段都应在评审中被拒绝。

## 6. SQLite

- 数据库目录位于 Jellyfin data path 下的插件私有目录。
- 启用 foreign keys、WAL 和 busy timeout。
- migration 只向前执行并记录 schema version。
- 时间以 UTC ISO-8601 文本存储。
- `protected_config` 由 ASP.NET Core Data Protection 派生的插件 purpose 保护。插件使用稳定 ApplicationName，并把独立 key ring 固定保存在 Jellyfin `DataPath/jellyfin-subscriptions/data-protection-keys/`；密钥缺失或损坏时必须失败关闭，而不是写明文或使用宿主临时 key ring。

## 7. 权限适配

定义 `IUserMediaAccessPolicy` 作为防腐层，封装目标 Jellyfin 版本的用户、库与 item 可见性 API。后续升级 Jellyfin 时只重验该适配层及集成测试。

必须提供以下方法语义：

- 列出用户可访问的 library IDs。
- 判断用户是否可创建指定 target + scope。
- 判断投递前用户是否仍可访问 resolved item。
- 对 Actor/Tag 查询限定 library scope，禁止全库旁路。

骨架阶段没有经真实服务器验证的权限适配时，写操作应 fail closed；不能用 `return true` 占位。

## 8. Web enhancer 安装策略

V1 目标是管理员安装一个插件后由服务端提供 enhancer 资源并进行受版本控制的加载。具体 loader 机制必须经过支持版本的真实部署验证后才能锁定；当前不承诺修改 Jellyfin Web 静态文件、依赖浏览器扩展或要求最终用户手工安装脚本。

兼容层需要：

- 读取 Jellyfin Web 版本并与显式 allowlist 比较。
- 路由变化时幂等 mount，离开页面时 unmount。
- 使用稳定语义定位优先，DOM selector 集中管理。
- 每个入口独立 feature flag；单点失败不影响其他入口。
- 向管理员状态页报告版本、加载结果和最后兼容错误，不包含用户浏览内容。

## 9. 可观测性

允许记录：队列深度、解析成功/跳过/失败数、匹配数、聚合数、投递状态计数、Provider 延迟区间、Web enhancer 版本状态。

禁止记录：Token、完整 Webhook URL、通知正文、演员/片名（默认生产日志）、Provider 原始响应体、用户的完整订阅清单。

## 10. 实施顺序

1. 编译骨架、配置、SQLite schema、领域纯函数和单元测试。
2. Jellyfin 10.9、10.10、10.11 分 ABI 编译与权限适配；每个大版本分别做真实实例集成测试。
3. EventCollector + resolver + dispatcher 恢复语义。
4. Generic Webhook、飞书 Webhook、Server酱、PushPlus 和 WxPusher 端到端。
5. 我的订阅 API 与页面。
6. Web enhancer 四类入口与兼容矩阵。
7. 安全验收、批量导入压测和插件打包。
