# 兼容矩阵

| 层 | 版本 | 状态 | 说明 |
|---|---|---|---|
| Jellyfin Server | 10.11.x | `10.11.0.2` / `net9.0` | 以 10.11.0 API 编译；10.11.11 / Unraid 已完成主要实机验收 |
| Jellyfin Server | 10.10.x | `10.10.0.2` / `net8.0` 测试候选 | 以 10.10.0 API 编译，自动化测试通过；仍需真实宿主冒烟测试 |
| Jellyfin Server | 10.9.x | `10.9.0.2` / `net8.0` 测试候选 | 以 10.9.0 API 编译，自动化测试通过；仍需真实宿主冒烟测试 |
| Jellyfin Server | 12.x | 不支持 | API/插件 ABI 可能变化 |
| Jellyfin Web | 10.11.11（index SHA-256 `d06008c68ab65…`） | 四类入口/安全恢复实机通过 | exact-hash loader、同源脚本、全局订阅入口、演员/媒体库原生菜单、Tag 入口、“我的订阅”面板、订阅/取消和关闭→恢复原始 hash→重开注入均已在真实页面验证；登录切换与 SPA 路由往返仍需专项验收 |
| Jellyfin Web | 10.10.7（index SHA-256 `e73934ffd4cd…`） | Beta 2 测试候选 | 两个 Jellyfin 官方镜像发行包交叉校验一致；自动化安装/恢复通过，仍需真实页面验收 |
| Jellyfin Web | 10.9.10（index SHA-256 `8904f0e98e0c…`） | Beta 2 测试候选 | 两个 Jellyfin 官方镜像发行包交叉校验一致；自动化安装/恢复通过，仍需真实页面验收 |
| Jellyfin Web | 其他构建 | 后端兼容，Web 注入默认关闭 | 必须先取得官方构建的 original/patched SHA-256 并验收；未知或被第三方修改的 `index.html` 一律 fail closed |
| 独立客户端 | 任意 | 无 UI 承诺 | 后端已有订阅仍可发送 |

> 安全边界：每个 ZIP 只用于文件名标注的 Jellyfin 大版本。插件 ZIP 不携带或替换 Jellyfin 的原生 SQLite；宿主依赖风险不是插件清理自己的 NuGet 图就能修复的问题，详见发布检查清单。

## 加入支持范围的门槛

一个 Jellyfin Web 版本只有通过以下真实实例验收后才能标记支持：演员详情按钮、媒体库菜单、标签浮层、用户菜单入口、SPA 路由往返、登录切换、无权限用户、enhancer 禁用/失败回退。

enhancer 只修改当前 ABI 已登记 profile 中 SHA-256 完全匹配的原始 `index.html`，并在旁边保存 `.jellyfin-subscriptions.original` 备份。已带插件 marker 的页面允许幂等重启；其他 hash 一律 fail closed，不做模糊注入。支持的 Web 构建之间升级时，也只有旧备份和新页面分别匹配白名单原始哈希才会轮换备份。管理页“准备卸载”、关闭 enhancer 或 Jellyfin 卸载回调都复用同一安全恢复流程；仅当当前文件与备份匹配同一个 profile 才原子恢复。

服务器版本只有通过插件加载、数据库初始化、身份提取、库/Item 权限复核、ItemAdded、重启恢复和卸载不破坏 Jellyfin 的测试后才能标记支持。
