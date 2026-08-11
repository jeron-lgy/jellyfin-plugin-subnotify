# ntfy 自建部署与 Jellyfin SubNotify 接入

ntfy 必须作为独立服务部署。Jellyfin 插件只保存服务器地址、发布 Token 和用户随机 Topic，不管理 ntfy 容器、账号数据库或 ACL。

## 1. 服务端基线

`server.yml` 最小建议：

```yaml
base-url: "https://push.example.com"
listen-http: ":80"
cache-file: "/var/lib/ntfy/cache.db"
auth-file: "/var/lib/ntfy/auth.db"
auth-default-access: "deny-all"
behind-proxy: true
keepalive-interval: "45s"

# iPhone 自建即时通知需要；上游只承担唤醒，正文仍从本服务器读取。
upstream-base-url: "https://ntfy.sh"
```

将配置和 `/var/lib/ntfy` 映射到持久化目录。反向代理必须提供有效 HTTPS 证书并启用 WebSocket；外部地址必须与 `base-url` 完全一致。

## 2. 发布账号与 ACL

以下命令需要在 ntfy 容器中执行，容器名按实际环境替换：

```bash
docker exec -it ntfy ntfy user add jellyfin-publisher
docker exec ntfy ntfy access jellyfin-publisher "jfs-*" write-only
docker exec ntfy ntfy access everyone "jfs-*" read-only
docker exec ntfy ntfy token add --label="Jellyfin SubNotify" jellyfin-publisher
```

安全目标：

- `auth-default-access` 必须是 `deny-all`。
- `jellyfin-publisher` 只能向 `jfs-*` 发布，不能订阅读取。
- 匿名客户端只能订阅 `jfs-*`，不能发布。
- 不要向插件填写 admin Token。
- Topic 是接收能力密钥；不要记录、分享或提交到仓库。

## 3. Jellyfin 管理员配置

在 Jellyfin 插件设置的“ntfy 自建推送”中填写：

1. `https://push.example.com` 形式的根地址，不能带子路径；当前网络安全边界要求 DNS 只解析到公网地址。
2. 上一步为 `jellyfin-publisher` 创建的完整 `tk_...` Token。

服务器地址和 Token 被保存到 `provider_integrations`，Token 使用 `<DataPath>/jellyfin-subscriptions/data-protection-keys/` 中的插件自有 Data Protection 密钥环加密；按当前运维策略，只有已提升权限的管理员配置 API 和页面会解密回显完整 Token，普通用户 API、日志与诊断仍不回显。轮换同一服务器的 Token 不影响用户 Topic；更换服务器地址会要求用户重新开通。

## 4. 普通用户开通

用户在“我的订阅 → 添加渠道 → ntfy”中创建渠道。插件会：

1. 生成 `jfs-` 开头的 192-bit 随机 Topic。
2. 将 Topic 和创建时的服务器地址加密保存。
3. 在浏览器本地分别生成管理员配置的 Android 与 iPhone 安装二维码，不调用第三方二维码服务。
4. 默认 Android 地址是 ntfy 根地址下的 `/download/ntfy-android.apk`，默认 iPhone 地址是中国区 App Store；管理员可以分别覆盖。
5. 在浏览器本地生成 Android `ntfy://` 一键订阅二维码。
6. 为 iPhone 显示可复制的服务器地址和 Topic。
7. 等用户完成订阅后，由用户主动发送固定无媒体信息的测试消息。

生产环境在自有 ntfy 域名的固定路径提供未经修改的 F-Droid 签名版 APK，安装包从可信 F-Droid 镜像取得并保留 SHA-256。固定公开 URL 与实际 APK 版本解耦，升级时只替换服务器文件。不要混用 F-Droid、GitHub 或 Google Play 的不同签名轨道，也不要内置或推荐无法验证来源的 APK 加速站。直接安装 APK 不提供应用商店式自动更新，因此下载页或运维记录必须明确当前版本并定期检查更新。

普通渠道列表只显示服务器域名和 Topic 尾部提示。只有当前 Jellyfin 用户显式打开“订阅信息”时，API 才返回完整 Topic。

## 5. 实机验收

- Android 扫码后自动添加正确服务器和 Topic。
- iPhone 添加自建服务器与 Topic 后可在锁屏状态及时收到测试消息。
- 匿名客户端能够读取 Topic，但发布返回 403。
- 发布账号能够发布 `jfs-*`，但不能读取 Topic 历史。
- A 用户的渠道列表和订阅信息接口无法读取 B 用户 Topic。
- 轮换 Token 后旧渠道继续投递。
- 更换 `base-url` 后旧渠道返回 `ntfy_server_changed_reprovision_required`。
- 401/403 不重试，429、超时和 5xx 进入现有有限重试管线。
- 日志、诊断、投递历史和普通渠道响应不出现完整 Topic 或 Token。
