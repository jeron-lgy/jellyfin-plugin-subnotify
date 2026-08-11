# Jellyfin SubNotify

**订阅通知增强**：让 Jellyfin 用户订阅演员、标签或媒体库，并在匹配的新电影、剧集入库后，通过自己的通知渠道收到消息。

[![Release](https://img.shields.io/github/v/release/jeron-lgy/jellyfin-plugin-subnotify?include_prereleases&label=release)](https://github.com/jeron-lgy/jellyfin-plugin-subnotify/releases)
[![CI](https://github.com/jeron-lgy/jellyfin-plugin-subnotify/actions/workflows/ci.yml/badge.svg)](https://github.com/jeron-lgy/jellyfin-plugin-subnotify/actions/workflows/ci.yml)
[![License](https://img.shields.io/github/license/jeron-lgy/jellyfin-plugin-subnotify)](LICENSE)

> 当前版本：**0.2.0 Beta 2**。Jellyfin 10.11.11 / Unraid 已完成主要实机验证；10.9 和 10.10 为新增兼容测试目标，建议先在非关键实例试用。

## 功能

- 订阅演员、标签和整个媒体库。
- 演员与标签默认限定当前媒体库，也可以切换为全部有权限的媒体库。
- 新媒体入库后延迟等待刮削结果，再进行匹配、权限复核、聚合和去重。
- 同一媒体命中多个订阅时只生成一条逻辑通知；同一剧集的多集可按 Series 聚合。
- 提供标准通知与隐私通知两种内容等级。
- 每位用户管理自己的渠道、默认渠道、订阅范围和启停状态。
- 提供最近投递记录、失败原因和手动重试。
- 事件与投递持久化，Jellyfin 重启后可以继续处理。
- Jellyfin Web 原生菜单入口与“我的订阅”管理页面。
- 安全的“准备卸载”流程，精确校验后恢复原始 `index.html`。

## 通知渠道

| 渠道 | 配置方式 |
|---|---|
| Generic Webhook | 用户填写公网 HTTP(S) Webhook |
| 飞书 Webhook | 用户填写飞书群机器人 Webhook |
| Server酱 | 用户填写 SendKey |
| PushPlus | 用户填写 Token |
| WxPusher | 管理员配置应用，用户扫码绑定 UID |
| ntfy | 管理员配置自建服务，插件为用户生成随机 Topic |

渠道凭据会使用插件自己的 Data Protection 密钥环加密保存。密钥位于 Jellyfin `DataPath/jellyfin-subscriptions/data-protection-keys/`，只需保证 Jellyfin 原有 config/data 卷持久化，不需要额外挂载 ASP.NET 密钥目录。

## 兼容性

Jellyfin 不同大版本使用不同的插件 ABI，因此本项目为每个大版本分别构建 DLL。插件仓库会根据 `targetAbi` 自动选择正确安装包，不能跨版本手动混装。

| Jellyfin Server | 插件包 | 运行时 | Jellyfin Web 注入 |
|---|---|---|---|
| 10.9.x | `jf10.9` | .NET 8 | 精确支持 Web 10.9.10；其他哈希安全拒绝注入 |
| 10.10.x | `jf10.10` | .NET 8 | 精确支持 Web 10.10.7；其他哈希安全拒绝注入 |
| 10.11.x | `jf10.11` | .NET 9 | 精确支持 Web 10.11.11；其他哈希安全拒绝注入 |

未知或被其他组件修改过的 `index.html` 不会被模糊匹配或覆盖。此时后端订阅、匹配和通知仍可运行，但 Jellyfin Web 不显示增强菜单。详细状态见 [兼容矩阵](docs/compatibility.md)。

## 通过插件仓库安装

1. 以管理员身份打开 Jellyfin 控制台。
2. 进入“插件 → 存储库”，添加：

   ```text
   https://raw.githubusercontent.com/jeron-lgy/jellyfin-plugin-subnotify/main/manifest.json
   ```

3. 在插件目录中安装 **Jellyfin SubNotify**。
4. 重启 Jellyfin。
5. 打开插件配置页，启用订阅功能和 Jellyfin Web 增强。
6. 完整刷新 Jellyfin Web。普通用户可以从用户菜单进入“我的订阅”。

插件仓库会自动选择与当前 Jellyfin 大版本对应的 ZIP。升级 Jellyfin 大版本后，也应从插件仓库升级 SubNotify。

## 手动安装

从 [GitHub Releases](https://github.com/jeron-lgy/jellyfin-plugin-subnotify/releases) 下载与服务器版本一致的 ZIP 和 `.sha256`：

| 服务器 | 文件名标识 |
|---|---|
| Jellyfin 10.9.x | `Jellyfin.SubNotify_*_jf10.9.zip` |
| Jellyfin 10.10.x | `Jellyfin.SubNotify_*_jf10.10.zip` |
| Jellyfin 10.11.x | `Jellyfin.SubNotify_*_jf10.11.zip` |

停止 Jellyfin，把 ZIP 中的 `Jellyfin.Plugin.Subscriptions.dll` 解压到独立插件目录，然后重新启动。ZIP 只包含插件 DLL，不携带或替换 Jellyfin 的框架、原生 SQLite 或其他宿主组件。

## 升级与卸载

正常升级可以直接通过插件仓库完成，插件 GUID 和数据目录保持不变。

卸载前必须先进入插件配置页点击“准备卸载”：

1. 页面显示“已恢复，可以安全卸载”或“无需恢复，可以安全卸载”。
2. 再从插件仓库或插件目录卸载。
3. 重启 Jellyfin。

如果页面报告备份缺失、哈希不匹配或第三方修改，请保留插件和现场文件，不要直接删除 DLL。“准备卸载”只恢复 Jellyfin Web 文件，不删除订阅数据库、渠道配置或密钥。

## 安全与权限边界

- 服务端从 Jellyfin 登录身份确定用户，不接受客户端指定 `UserId`。
- 创建订阅和真正投递前都会重新检查媒体访问权限。
- Generic Webhook 默认阻止 localhost、私网、链路本地、保留地址、DNS 混合解析和 HTTP 重定向。
- API 不回显用户渠道密钥；日志不记录 Token、完整 Webhook、通知正文或媒体标题。
- 密钥缺失或损坏时解密会 fail closed，不回退为明文。
- 插件私有数据库、配置和密钥应随 Jellyfin config/data 一起备份。

安全问题请通过 GitHub Security Advisory 私下报告，详见 [SECURITY.md](SECURITY.md)。

## Beta 限制

- Jellyfin 10.9/10.10 已通过编译、自动化测试和官方 Web 包哈希验证，但仍需要更多真实服务器回归。
- Web 增强只覆盖上表登记的精确 Jellyfin Web 构建；桌面、电视和移动客户端没有订阅管理 UI 承诺。
- Generic Webhook 暂不允许直接连接局域网 NAS 地址。
- 当前版本适合小范围试用，不建议未经备份直接部署到关键生产实例。

## 开发与构建

需要 .NET 8、.NET 9、Node.js/npm 和 PowerShell 7。

```powershell
npm --prefix ./src/WebEnhancer ci
pwsh ./scripts/Build-AllPluginPackages.ps1
```

也可以单独构建一个 ABI：

```powershell
pwsh ./scripts/Build-PluginPackage.ps1 -JellyfinAbi 10.11
```

三个目标均需通过 0 警告 Release build、完整测试、NuGet 审计、Web typecheck、ZIP 内容白名单和 manifest 路由检查。

## 文档

- [产品需求](PRD.md)
- [架构与安全边界](ARCHITECTURE.md)
- [Beta 发布与安装](docs/beta-release.md)
- [兼容矩阵](docs/compatibility.md)
- [测试说明](docs/testing.md)
- [发布检查清单](docs/release-checklist.md)
- [ntfy 部署与 ACL](docs/ntfy.md)

## 许可证

[GPL-3.0-only](LICENSE)
