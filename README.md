# Jellyfin SubNotify

**订阅通知增强**。Jellyfin SubNotify 是一个面向 Jellyfin 普通用户的 Follow / Subscription System。用户在 Jellyfin Web 中关注演员、媒体库或标签；服务端在新电影或新剧集入库后完成延迟解析、权限复核、匹配、聚合、去重，并通过用户自己的通知渠道发送消息。

> 当前状态：**0.2.0.1 Beta 1 小范围公开测试版**。已在 Jellyfin 10.11.11 / Unraid 完成部署、数据迁移、持久化密钥环、容器重启、真实通知、Web 注入和主要用户交互验证。Generic Webhook、飞书 Webhook、Server酱、PushPlus、WxPusher 和自建 ntfy 均接入统一投递管线。Beta 阶段可能继续调整交互和兼容细节，建议先在非关键 Jellyfin 实例试用。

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

## 首个验证目标

| 组件 | 基线 |
|---|---|
| Jellyfin Server / API 包 | 10.11.11（精确编译目标） |
| .NET | `net9.0`，SDK 9.x |
| Jellyfin Web UI enhancer | 10.11.11 精确 index hash；媒体库/Actor/Tag/用户菜单、渠道和高级编辑实机通过 |
| 数据库 | SQLite，插件私有数据库 |

Jellyfin 官方模板要求插件引用版本与目标服务器版本匹配。升级 Jellyfin 前必须重新编译并运行兼容性测试；当前不承诺 10.10、12.0 或任意 10.11.x 都二进制兼容。

## 构建

```powershell
dotnet restore Jellyfin.Subscription.slnx
dotnet build Jellyfin.Subscription.slnx --no-restore
dotnet test Jellyfin.Subscription.slnx --no-build
```

生成经过内容校验的 Jellyfin 10.11.11 Beta 包：

```powershell
pwsh ./scripts/Build-PluginPackage.ps1
```

Beta 分发、仓库安装与卸载见 [docs/beta-release.md](docs/beta-release.md)，手动安装与冒烟检查见 [docs/testing.md](docs/testing.md)。

当前基线锁定 .NET SDK 9.0.316：插件与测试项目必须以 0 警告、0 错误通过；NuGet 依赖使用 lock file 并执行漏洞审计；权限、SQLite 事件箱、并发租约、日志脱敏、投递重试、Web 安装/恢复以及六种 Provider 的协议和网络边界均纳入自动化检查。插件 ZIP 不携带原生 SQLite，Jellyfin 10.11.11 宿主运行库的已知风险单独记录在发布清单中。完整发布门槛见 [docs/release-checklist.md](docs/release-checklist.md)，ntfy 部署与 ACL 见 [docs/ntfy.md](docs/ntfy.md)。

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
