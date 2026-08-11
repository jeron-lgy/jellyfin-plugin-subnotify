# Jellyfin SubNotify

**订阅通知增强**。Jellyfin SubNotify 是一个面向 Jellyfin 普通用户的 Follow / Subscription System。用户在 Jellyfin Web 中关注演员、媒体库或标签；服务端在新电影或新剧集入库后完成延迟解析、权限复核、匹配、聚合、去重，并通过用户自己的通知渠道发送消息。

> 当前状态：正在准备 **0.2.0 Beta 2 多 ABI 小范围测试版**。同一份源码分别编译 Jellyfin 10.9、10.10 和 10.11 安装包，不能跨版本混装。10.11.11 / Unraid 已完成主要实机验证；10.9 和 10.10 包先作为兼容性测试候选。Generic Webhook、飞书 Webhook、Server酱、PushPlus、WxPusher 和自建 ntfy 均接入统一投递管线。

插件仓库地址：`https://raw.githubusercontent.com/jeron-lgy/jellyfin-plugin-subnotify/main/manifest.json`

## 不可稀释的 V1 决策

1. 演员和标签订阅默认限定当前媒体库；高级设置才允许改成所有当前用户可访问的媒体库。
2. 通知内容按渠道保存两个用户可见等级：标准通知按演员/标签/媒体库使用自然语言模板展示标题和演员；隐私通知不包含媒体详情。旧内部枚举值只作兼容，不再出现在界面。
3. 有默认通知渠道时一键订阅，只显示 Toast；复杂选项进入高级设置。
4. 服务端永远从 Jellyfin 登录身份确定用户，不接受客户端指定 `UserId`。
5. 创建订阅和真正发送通知前都必须做媒体访问权限检查。
6. 同一个媒体命中多个规则只产生一条逻辑通知；剧集按 Series 聚合。

完整定义见 [PRD.md](PRD.md)，技术边界见 [ARCHITECTURE.md](ARCHITECTURE.md)。

## 仓库结构

```text
src/
  Jellyfin.Plugin.Subscriptions/   Jellyfin 服务端插件
  WebEnhancer/                     独立的 Jellyfin Web 兼容层
tests/
  Jellyfin.Plugin.Subscriptions.Tests/
docs/
  compatibility.md
  security.md
```

## 兼容目标

| 组件 | 基线 |
|---|---|
| Jellyfin Server / API 包 | 10.9.0、10.10.0、10.11.0 分别编译，覆盖各自 10.x 补丁系列 |
| .NET | 10.9/10.10 使用 `net8.0`；10.11 使用 `net9.0` |
| Jellyfin Web UI enhancer | 只对已登记的官方 `index.html` 精确哈希注入；未知 Web 构建保持后端可用并拒绝修改页面 |
| 数据库 | SQLite，插件私有数据库 |

Jellyfin 插件 ABI 不适合用一个 DLL 覆盖多个大版本。本项目生成三个 ZIP，manifest 通过 `targetAbi` 让 Jellyfin 选择对应包。升级 Jellyfin 大版本后也应随仓库升级插件，不能把旧 ZIP 复制到新宿主。

## 构建

```powershell
dotnet restore Jellyfin.Subscription.slnx
dotnet build Jellyfin.Subscription.slnx --no-restore
dotnet test Jellyfin.Subscription.slnx --no-build
```

生成并校验全部兼容目标的 Beta 包：

```powershell
pwsh ./scripts/Build-AllPluginPackages.ps1
```

也可以用 `Build-PluginPackage.ps1 -JellyfinAbi 10.9|10.10|10.11` 单独构建。

Beta 分发、仓库安装与卸载见 [docs/beta-release.md](docs/beta-release.md)，手动安装与冒烟检查见 [docs/testing.md](docs/testing.md)。

CI 同时安装 .NET 8 和 .NET 9 SDK；三个目标都必须以 0 警告、0 错误通过，并使用各自 lock file 做漏洞审计。权限、SQLite 事件箱、并发租约、日志脱敏、投递重试、Web 安装/恢复以及六种 Provider 的协议和网络边界均纳入自动化检查。插件 ZIP 不携带原生 SQLite，宿主运行库风险单独记录在发布清单中。完整发布门槛见 [docs/release-checklist.md](docs/release-checklist.md)，ntfy 部署与 ACL 见 [docs/ntfy.md](docs/ntfy.md)。

## 安全说明

- 仓库不得保存真实 Token、Webhook URL 或用户媒体数据。
- Provider 配置必须以受保护的密文保存，日志只能出现脱敏标识。
- 测试通知使用固定无敏感文本，禁止取真实媒体作为测试内容。
- Generic Webhook 只允许解析为公网地址的 HTTP(S) 目标；关闭自动重定向，并将连接固定到校验后的 IP。内网 NAS/Webhook 暂不开放。
- WxPusher `appToken` 是管理员拥有的服务器级凭据，使用独立 Data Protection purpose 加密；用户渠道只保存扫码获得的 UID，API 不回显两者。
- 插件自有密钥环固定保存在 Jellyfin `DataPath/jellyfin-subscriptions/data-protection-keys/`，只需持久化 Jellyfin 原有 config/data 卷，不再要求额外挂载 `/root/.aspnet/DataProtection-Keys`。密钥缺失或损坏时解密操作 fail closed，不回退到明文。
- ntfy 发布 Token 在服务端加密保存，按当前运维策略只向已提升权限的管理员配置页面明文回填。

## 许可证

采用 GPL-3.0-only，与 Jellyfin 官方插件模板的默认策略一致。详见 `LICENSE`。
