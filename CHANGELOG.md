# Changelog

All notable public changes to Jellyfin SubNotify are recorded here. Plugin catalog versions use four numeric components; Git tags may additionally carry the Beta label.

## 0.2.0.1 Beta 1 - 2026-08-11

- Add current-user actor, tag and library subscriptions with Jellyfin media-access checks.
- Add durable ItemAdded capture, metadata compensation, restart recovery, delivery history and manual retry.
- Add Generic Webhook, Feishu Webhook, ServerChan, PushPlus, WxPusher QR pairing and self-hosted ntfy channels.
- Add standard and private natural-language notification modes with per-channel notification names and previews.
- Add classified subscription management, inline editing, bulk pause/enable and applying a channel to all existing subscriptions.
- Add plugin-owned persistent Data Protection keys below Jellyfin's data path; no extra ASP.NET key mount is required.
- Add fail-closed Jellyfin Web injection and a hash-verified "Prepare uninstall" restore flow.
- Add a fail-closed offline tool for the one-time migration of pre-Beta test data; the tool is not included in the plugin ZIP.
