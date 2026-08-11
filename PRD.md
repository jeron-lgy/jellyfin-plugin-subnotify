# Jellyfin SubNotify V1 产品需求文档（确定版）

- 文档状态：实施基线
- 产品名：Jellyfin SubNotify
- 中文副标题：订阅通知增强
- 代码命名：`Jellyfin.Plugin.Subscriptions`
- 版本范围：V1
- 变更规则：任何偏离“硬性产品决策”或“安全边界”的实现都必须先修改本 PRD 并记录理由，不能用实现便利默默稀释需求。

## 1. 产品定位

Jellyfin SubNotify 是一个 Jellyfin 用户级 Follow / Subscription System，不是单纯的 Webhook 通知插件。

管理员安装一次后，符合管理员策略且拥有相应媒体库访问权的普通用户，可以直接在 Jellyfin Web 中订阅演员、媒体库和标签。后端负责订阅持久化、事件匹配、聚合、去重、权限检查和通知发送；前端增强层负责把订阅交互接入 Jellyfin Web。

V1 只承诺 Jellyfin Web。Android TV、Roku、Kodi 等独立客户端不承诺出现原生 UI；即使 Web 增强失败，服务端已有订阅的匹配和通知仍必须独立运行。

## 2. 用户与角色

- 管理员：安装插件、启停功能、限定允许用户、订阅类型、Provider 和单用户上限，查看不含敏感内容的运行状态。
- 普通用户：只管理自己的订阅和通知渠道，只能看到并订阅自己有权访问的对象。
- 系统：监听新媒体入库，延迟解析完整元数据，复核权限，聚合并发送通知。

## 3. V1 必做订阅类型

### 3.1 Actor

- 主键使用 Jellyfin `PersonId`。
- 同时保存显示名、`NormalizedName` 和可用的 `ProviderIds`，用于元数据重建后的重关联。
- 演员订阅默认作用域为进入演员页面时所在的当前媒体库。

### 3.2 Library

- 使用媒体库 / CollectionFolder ID。
- 仅允许订阅当前用户可访问的媒体库。

### 3.3 Tag

- 保存标签原值和规范化值。
- 默认使用忽略大小写的精确匹配，不做模糊匹配或 DSL。
- 标签订阅默认作用域为用户点击标签时所在的当前媒体库。

## 4. 硬性产品决策

以下三项必须进入 V1，不得降级为“以后再做”：

1. **默认媒体库作用域**：演员和标签订阅默认限定当前媒体库；用户只能在高级设置中改为所有当前有权访问的媒体库。
2. **按渠道通知内容**：每个通知渠道独立设置通知名称并选择“标准通知”或“隐私通知”；通知名称默认 `Jellyfin` 并显示在标题开头，标准通知显示标题和演员，隐私通知只显示不含媒体信息的通用提示。
3. **一键订阅与高级设置分离**：已有默认渠道时点击铃铛立即完成订阅，禁止每次弹复杂表单。

## 5. Jellyfin Web 交互

统一使用“铃铛 = 订阅”的视觉模型。

### 5.1 演员

- 演员详情页名字附近显示“🔔 订阅”或“🔔 已订阅”。
- V1 不在演员卡片列表上堆叠铃铛。
- 未订阅按钮执行一键订阅；已订阅按钮打开该订阅设置，不能重复创建。

### 5.2 媒体库

- 媒体库菜单或更多操作中增加“🔔 订阅此媒体库”。
- 已订阅时显示状态。
- 顶部可显示轻量状态入口，但不能抢占 Jellyfin 核心操作。

### 5.3 标签

- 点击标签 chip 后显示轻量浮层或标签页。
- 浮层同时提供“查看全部”和“🔔 订阅此标签”。

### 5.4 我的订阅

用户菜单增加“🔔 我的订阅”。页面包含演员、媒体库、标签、通知方式四个 section 或 tab。

每个订阅显示名称、范围、绑定渠道、启用状态，并支持编辑和取消。通知方式支持添加、编辑、测试、设默认、设置通知名称和隐私等级。

### 5.5 一键订阅

- 用户已有默认通知渠道集合：点击后立即创建，显示 Toast。
- Toast 示例：`已订阅 <Actor/Tag>；范围：<Library>；通知：<Default Channels>；设置`。
- 用户首次使用且没有默认渠道：引导配置渠道；配置成功后自动完成原本的订阅，不要求用户返回重试。
- 取消订阅需要轻确认或可撤销 Toast。

## 6. 通知渠道

V1 产品范围：

- WxPusher
- Server酱
- PushPlus
- 飞书 Webhook
- Generic Webhook
- ntfy

这六类渠道均由普通用户在自己的 Jellyfin 账户下创建，用户的订阅只投递到自己的默认渠道或订阅级覆盖渠道。表单型渠道的凭据彼此隔离。WxPusher 使用管理员创建的一个标准应用：管理员加密保存 appToken，普通用户通过参数二维码获取并加密保存自己的 UID。ntfy 使用管理员配置的自建服务器和 write-only 发布 Token，普通用户由系统生成随机 Topic，通过本地二维码或复制信息订阅，不要求创建 ntfy 账号。Provider 必须通过统一接口和声明式 capability 注册，不允许把聚合、隐私或去重逻辑写进单个 Provider；专用开通流程完成后的投递必须回到统一管线。Gotify 和 Synology Chat 当前不开发；后续可重新评估 Bark、Telegram 等渠道。

## 7. 通知渠道配置模型

- 每个用户可以创建多个通知渠道。
- 每个用户有一个默认通知渠道集合，因此 `is_default` 不是全用户唯一的单选值。
- 单个订阅可以不指定渠道并继承默认集合，也可以覆盖默认集合并绑定一个或多个渠道。
- 每个渠道都能发送测试通知。
- 测试通知内容固定为：`Jellyfin SubNotify 测试成功。本消息不包含媒体信息。`
- 测试通知不得读取真实演员、片名、标签、海报或最近入库内容。

## 8. 通知内容与隐私

### 标准通知

- 使用自然语言模板：`演员上架了《标题》`、`媒体库新增了《标题》`、`“标签”标签新增了《标题》`；标签和媒体库模板另附演员。Episode 的标题使用 Series、季/集和单集标题。
- 同一媒体命中多类订阅时仍只发送一次，展示优先级为演员、标签、媒体库。
- 不发送年份、媒体库名称、标签值、评分、时长、简介或海报；可安全使用时允许附详情链接。

### 隐私通知

- 只显示“你订阅的演员/标签/媒体库有新内容”，按类型区分但不显示具体订阅名称。
- 不发送标题、演员、媒体库、标签、图片或链接。

通知内容模式保存在通知渠道上。Web UI 只显示“标准通知”和“隐私通知”两个层级；旧 `HighlyPrivate` 枚举值按隐私通知处理，仅用于兼容已有记录，不再作为独立选项。
渠道“连接测试”固定使用不含媒体信息的安全文本，仅验证凭据和网络，不代表该隐私层级的真实通知正文。用户必须先保存隐私等级，并以渠道列表的等级徽标确认当前生效值。

## 9. 事件、解析与匹配

- V1 只处理新媒体入库 `ItemAdded`。
- Movie 与 Episode 必做，其他类型忽略。
- EventCollector 收到事件后写入有界队列，不直接通知。
- MetadataResolver 在可配置延迟后重新从 Jellyfin 读取完整元数据，默认延迟 45 秒。
- Episode 自身演员数据不足时回退到 Series.People；回退行为必须有测试。
- RuleMatcher 同时匹配 Actor、Library、Tag。
- Actor / Tag 规则受订阅 scope 限制。
- 同一 `UserId + ItemId` 的全部命中原因先聚合成一条逻辑通知。

## 10. 批量聚合

- 电影库默认可以单影片通知。
- 同批大量导入在短时间窗口内允许合并。
- 同一次扫描进入的 Episode 必须按 Series 聚合，禁止 20 集产生 20 条通知。
- 聚合窗口默认 60 秒，可由管理员设置合理范围。
- Aggregator 输出稳定的 `aggregate_key`，Provider 只能消费聚合结果。

## 11. 去重、投递与重试

必须有 `deliveries` 表，并在发送前持久化计划投递。

推荐幂等维度：

```text
UserId + AggregateKey + ChannelId + EventType
```

电影默认 `AggregateKey = item:<ItemId>`；剧集批次使用包含 Series ID 与批次标识的稳定键。每条投递记录保存匹配的订阅 ID、状态、尝试次数、创建时间、发送时间和最后错误摘要。

- 最大尝试次数必须有限，默认 3 次。
- 使用带抖动的指数退避。
- 永久性 4xx 错误不无限重试。
- Token、完整 Webhook URL、消息正文不能写入错误日志。

## 12. 权限与安全

以下为发布阻断项：

1. 订阅对象、搜索结果、标签、演员和媒体库都必须受当前用户媒体访问权限约束。
2. API 不接收或信任请求体、Query、Header 中的 `UserId`；用户 ID 从 Jellyfin 已认证 Principal 获取。
3. 创建订阅时检查 target 和 scope 是否属于用户可访问范围。
4. 发送每个通知前再次调用 `CanUserAccessItem` 或在目标 Jellyfin 版本中验证过的等价权限路径。
5. 已知 ActorId、标签值或 API 路径不能绕过媒体库权限。
6. 用户失去媒体库权限后，历史订阅不能成为泄露通道。
7. Generic Webhook 与其他可配置 URL Provider 必须有 SSRF 防护策略和超时、响应体上限。
8. Provider 密钥使用受保护存储；任何 API 响应和日志只能返回脱敏配置。

管理员配置项：总开关、允许用户范围、允许订阅类型、允许 Provider、单用户最大订阅数、元数据延迟、聚合窗口、最大重试次数。

## 13. 数据模型

### subscriptions

`id, user_id, target_type, target_id, target_name, normalized_name, provider_ids_json, scope_type, scope_library_id, enabled, created_at, updated_at`

约束：用户、target、scope 的组合唯一；Library target 不使用额外 library scope。

### notification_channels

`id, user_id, name, provider, protected_config, config_hint, privacy_level, enabled, is_default, created_at, updated_at, last_test_at, last_success_at, last_failure_at, last_error_code`

`protected_config` 存受保护密文；`config_hint` 仅存可安全显示的尾号或主机名摘要。

### subscription_channels

`subscription_id, channel_id`，联合主键。没有行表示继承用户默认渠道集合。

### deliveries

`id, user_id, item_id, aggregate_key, event_type, channel_id, matched_subscriptions_json, status, attempt_count, created_at, sent_at, next_attempt_at, error_summary`

唯一约束：`user_id, aggregate_key, channel_id, event_type`。

## 14. 管理员配置

- 默认启用功能，但在权限适配未通过集成测试前发行构建应保持实验性标记。
- 可允许所有有库权限的用户或指定用户。
- 可分别启用 Actor、Library、Tag。
- 可限制可用 Provider。
- 可设置单用户最大订阅数，默认 250。
- 管理员配置 API 与普通用户 API 路由和授权策略分开。

## 15. 前端架构与兼容性

Jellyfin 服务端插件不能被假定为可稳定地向所有普通用户页面原生插入按钮。因此 Web UI enhancer 是独立兼容层：

- 一次安装为目标，不要求最终用户安装浏览器扩展。
- 尽量不要求管理员手工复制 JavaScript。
- DOM、路由和版本探测代码不得进入后端领域逻辑。
- enhancer 在运行时检测 Jellyfin Web 版本；不在支持矩阵内时停止注入并给管理员可诊断状态。
- enhancer 失败不能影响后端队列与投递。
- 只有在真实 Jellyfin Web 实例上验证演员、媒体库、标签和用户菜单四类入口后，才能把版本加入兼容矩阵。

## 16. 非目标

- 播放或开播提醒
- 元数据更新提醒
- 导演、类型、评分、关键词等更多规则
- Android TV、Roku、Kodi 原生 UI
- 非官方个人微信机器人协议
- 复杂条件 DSL

## 17. V1 验收标准

### 订阅体验

- 有默认渠道的用户可以从演员、媒体库或标签入口一次点击完成订阅。
- 演员和标签默认 scope 为当前媒体库。
- 已订阅入口打开编辑，不产生重复数据。
- 我的订阅能管理三类订阅和通知渠道。

### 匹配与聚合

- 新 Movie 入库后延迟解析并正确匹配三类规则。
- Episode 缺少 People 时可用 Series.People 匹配。
- 同一媒体命中三条规则只创建一条逻辑通知。
- 同批 20 集最多为每个用户/Series/渠道产生一条聚合通知。

### 隐私与安全

- HighlyPrivate 的所有 Provider 输出中都不存在敏感字段。
- 创建订阅和投递前权限检查都有集成测试。
- 伪造 UserId、越权 ActorId、不可见标签和失权后的旧订阅测试均返回拒绝或静默跳过。
- 测试通知始终使用固定无敏感内容。
- 日志扫描不出现 Secret 或完整 Webhook URL。

### 稳定性

- ItemAdded 峰值不会创建无限任务或无限内存队列。
- 投递幂等唯一约束生效。
- 重试次数有上限，重启后可恢复未完成投递。
- Web enhancer 失败时后端继续工作。
