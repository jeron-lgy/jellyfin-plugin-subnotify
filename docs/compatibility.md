# 兼容矩阵

| 层 | 版本 | 状态 | 说明 |
|---|---|---|---|
| Jellyfin Server | 10.11.11 | 0.2.0.1 Beta 1 发布候选 | 已在 Unraid 完成 schema 8、旧测试数据重加密迁移、插件自有密钥环、渠道解密、容器重启和并发租约自动化验证；最终发布包的 Episode 聚合、账号切换与准备卸载仍待实机验收 |
| Jellyfin Server | 10.10.x | 不支持 | 未编译、未测试 |
| Jellyfin Server | 12.x | 不支持 | API/插件 ABI 可能变化 |
| Jellyfin Web | 10.11.11（index SHA-256 `d06008c68ab65…`） | 四类入口/安全恢复实机通过 | exact-hash loader、同源脚本、全局订阅入口、演员/媒体库原生菜单、Tag 入口、“我的订阅”面板、订阅/取消和关闭→恢复原始 hash→重开注入均已在真实页面验证；登录切换与 SPA 路由往返仍需专项验收 |
| 独立客户端 | 任意 | 无 UI 承诺 | 后端已有订阅仍可发送 |

> 安全边界：插件 ZIP 不携带或替换 Jellyfin 的原生 SQLite。Jellyfin 10.11.11 的宿主依赖当前命中 `GHSA-2m69-gcr7-jv3q`；这不是插件清理自己的 NuGet 图就能修复的问题，详见发布检查清单。

## 加入支持范围的门槛

一个 Jellyfin Web 版本只有通过以下真实实例验收后才能标记支持：演员详情按钮、媒体库菜单、标签浮层、用户菜单入口、SPA 路由往返、登录切换、无权限用户、enhancer 禁用/失败回退。

enhancer 只修改与上述 SHA-256 完全相同的原始 `index.html`，并在旁边保存 `.jellyfin-subscriptions.original` 备份。已带插件 marker 的页面允许幂等重启；其他 hash 一律 fail closed，不做模糊注入。管理页“准备卸载”、关闭 enhancer 或 Jellyfin 卸载回调都复用同一安全恢复流程；仅当当前文件匹配已知 patched hash 且备份匹配原始 hash 才原子恢复，第三方修改、备份缺失或无效均返回阻断状态并保留现场。

服务器版本只有通过插件加载、数据库初始化、身份提取、库/Item 权限复核、ItemAdded、重启恢复和卸载不破坏 Jellyfin 的测试后才能标记支持。
