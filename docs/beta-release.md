# Jellyfin SubNotify Beta 发布与安装

当前公开测试版本规划为 `0.2.0.1`（Beta 1），Git 标签为 `v0.2.0-beta.1`。插件 GUID 始终保持 `f171de1e-4bc4-4e12-9f95-4579284c5095`，因此 Beta 和未来正式版属于同一个 Jellyfin 插件升级链。

## 分发结构

- 正式版和 Beta 使用同一个 GitHub 仓库和同一个 `manifest.json`。
- `manifest.json` 的 `versions` 数组按新到旧保留历史版本，不覆盖旧记录。
- 首选通过 Jellyfin 插件仓库安装；GitHub Release ZIP 作为手动安装备用。
- ZIP 只包含 `Jellyfin.Plugin.Subscriptions.dll`，同时发布 `.sha256` 文件。
- Jellyfin manifest 的 `checksum` 使用发布 ZIP 的 MD5；SHA-256 供管理员手动校验下载文件。

仓库尚未配置 Git remote 时，使用根目录的 `manifest.template.json`。发布前必须替换以下占位符，不能把模板 URL 直接添加到 Jellyfin：

- `__GITHUB_OWNER__`
- `__SOURCE_URL__`：指向真实 GitHub Release ZIP 的 HTTPS 地址

模板故意保留 owner、URL、MD5 和时间戳占位符；不能直接当作插件仓库使用。发布脚本会先验证 ZIP 内容和 GitHub Release 资产 URL，再计算 MD5 并生成无占位符的 `manifest.json`。

替换完成后保存为仓库根目录的 `manifest.json`。发布下一版本时在同一插件对象的 `versions` 数组顶部新增记录，保留所有历史项。

配置真实 GitHub Release 地址后可使用脚本生成或更新清单；脚本会计算 ZIP 的 MD5，并在已有 `manifest.json` 中保留其他历史版本：

```powershell
pwsh ./scripts/New-PluginManifest.ps1 `
  -Owner "<github-owner>" `
  -SourceUrl "https://github.com/<owner>/<repo>/releases/download/v0.2.0-beta.1/Jellyfin.SubNotify_0.2.0.1.zip"
```

## 管理员：插件仓库安装（首选）

1. 确认 Jellyfin Server 为 `10.11.11`。
2. 打开“控制台 → 插件 → 存储库”，添加发布后的真实 `manifest.json` HTTPS 地址。
3. 在目录中安装 `Jellyfin SubNotify` 并重启 Jellyfin。
4. 进入插件配置页，确认副标题“订阅通知增强”，配置允许用户和通知提供方。
5. 只需保持 Jellyfin 原有 config/data 卷持久化；不要额外挂载 `/root/.aspnet/DataProtection-Keys`。
6. 完整刷新 Jellyfin Web。普通用户随后可在“我的订阅”中配置自己的渠道和订阅。

## 管理员：Release ZIP 手动安装（备用）

1. 下载 `Jellyfin.SubNotify_0.2.0.1.zip` 和对应 `.sha256`。
2. 校验 SHA-256 后停止 Jellyfin。
3. 创建插件目录 `Jellyfin SubNotify_0.2.0.1`，把 ZIP 解压到目录根部。
4. 确认运行文件只有 `Jellyfin.Plugin.Subscriptions.dll`，然后启动 Jellyfin。

详细冒烟检查见 [testing.md](testing.md)。

## 普通用户

普通用户不安装 DLL、浏览器扩展或脚本。管理员安装一次并允许该用户后，用户登录受支持的 Jellyfin Web，通过“我的订阅”添加个人通知渠道，并订阅演员、标签或媒体库。

## 准备卸载

1. 管理员先进入插件配置页点击“准备卸载”。
2. 只有页面显示“已恢复，可以安全卸载”或“无需恢复，可以安全卸载”时才继续。
3. 被阻断时保留插件和 Web 文件，按页面状态及 Jellyfin 日志排查；不要直接删除 DLL。
4. 从插件仓库或插件目录卸载，随后重启 Jellyfin。

“准备卸载”只对 Jellyfin Web `index.html` 执行精确哈希校验和原子恢复，不删除数据库、密钥环或插件配置。

## 测试数据重置

Beta 前需要全新数据时，必须先停止 Jellyfin，并在确认 `IApplicationPaths.DataPath` 后处理以下插件专属路径：

- `<DataPath>/jellyfin-subscriptions/`
- Jellyfin 插件配置目录中的 `Jellyfin.Plugin.Subscriptions.xml`
- 旧版插件目录

先复制到带时间戳的备份目录，再删除原位置。不得删除 Jellyfin 核心数据库、媒体、元数据或其他插件目录。产品代码不会自动删除任何数据。
