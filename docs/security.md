# 安全基线

## 发布阻断清单

- [x] API DTO 不含 UserId，所有用户数据查询都以认证 Principal 的 user ID 过滤。
- [x] Actor、Tag、Library 订阅创建均验证库访问权；搜索 API 尚未实现。
- [x] 投递器发送前重新读取媒体、重新匹配仍存在的订阅，并再次验证 item 访问权；Movie ItemAdded 已完成真实服务器端到端验收。
- [x] 无法完成权限判断时 fail closed。
- [x] 渠道配置加密保存；读 API 只返回 provider、名称、origin hint、隐私等级和状态。
- [x] 固定测试消息不引用真实媒体。
- [x] 所有 Webhook 发送前校验 DNS/IP，拒绝任何非公网或混合解析结果，固定已校验 IP，关闭重定向/代理/Cookie/解压并限制超时；响应正文最多读取 64 KiB，仅供 Provider 解析业务码，不记录、不回显。
- [x] Server酱 SendKey、PushPlus Token、飞书 URL 和 Generic Webhook 凭据均由用户独立加密保存；WxPusher appToken 与 ntfy 发布 Token 使用独立 purpose 作为管理员级凭据保存，用户 UID/Topic 仍保存在各自加密渠道中；普通 API 只返回脱敏提示与安全错误码，ntfy 完整发布 Token 仅按当前运维策略向已提升权限的管理员配置 API 回显。
- [x] WxPusher 参数二维码只携带随机 opaque extra，不包含 Jellyfin UserId；会话按当前登录用户隔离，服务端与浏览器均限制轮询频率，离开 UI 后停止浏览器轮询。
- [x] ntfy Topic 使用 192-bit CSPRNG 生成，只通过 `no-store` 的当前用户专用接口显式返回；二维码在浏览器本地生成，不把 Topic 发送给第三方服务。管理员更换服务器地址时旧渠道 fail closed，要求重新开通。
- [x] 日志仅记录固定错误码/异常类型；投递异常中的 Token、Provider 响应和正文不进入日志，延迟事件工作器也不再传递原始异常对象。
- [x] deliveries 唯一约束、立即事务租约、过期恢复、有限重试和多租约者并发不重复投递已通过数据库测试。
- [x] HighlyPrivate 输出测试确认不含标题、图片、详情链接、媒体库和命中规则。
- [x] Web enhancer 安装和恢复均校验原始/已注入文件的精确 SHA-256；配置关闭或卸载只原子恢复可信备份，修改冲突时 fail closed。

## 威胁模型摘要

主要威胁包括：伪造 UserId 的水平越权、用已知 PersonId/Tag 探测不可见媒体、权限撤销后的延迟投递、Webhook 配置导致 SSRF、Token 经日志或 API 泄露、批量扫描造成通知风暴、重启或并发造成重复投递，以及 DOM 注入带来的 XSS/会话边界混淆。

对应控制分别落在身份边界、`IUserMediaAccessPolicy`、投递前复核、Provider 网络策略、受保护配置与脱敏、Aggregator、数据库幂等，以及 enhancer 的无内联不可信 HTML 和版本 allowlist。
