# Changelog

All notable public changes to Jellyfin SubNotify are recorded here. Plugin catalog versions use four numeric components; Git tags may additionally carry the Beta label.

## 0.2.0 Beta 2 - 2026-08-11

- Add separately compiled Jellyfin 10.9 (`net8.0`), 10.10 (`net8.0`) and 10.11 (`net9.0`) packages with per-target lock files and manifest entries.
- Keep the plugin GUID and data layout stable while adapting moved Jellyfin user entities and legacy person metadata APIs at compile time.
- Make Jellyfin Web compatibility profile based: unknown or modified builds remain fail closed, while exact supported upgrades may rotate a verified original backup safely.
- Add matrix packaging, dependency auditing and CI coverage for all three ABI targets.

## 0.2.0.1 Beta 1 - 2026-08-11

- Add current-user actor, tag and library subscriptions with Jellyfin media-access checks.
- Add durable ItemAdded capture, metadata compensation, restart recovery, delivery history and manual retry.
- Add Generic Webhook, Feishu Webhook, ServerChan, PushPlus, WxPusher QR pairing and self-hosted ntfy channels.
- Add standard and private natural-language notification modes with per-channel notification names and previews.
- Add classified subscription management, inline editing, bulk pause/enable and applying a channel to all existing subscriptions.
- Add plugin-owned persistent Data Protection keys below Jellyfin's data path; no extra ASP.NET key mount is required.
- Add fail-closed Jellyfin Web injection and a hash-verified "Prepare uninstall" restore flow.
- Add a fail-closed offline tool for the one-time migration of pre-Beta test data; the tool is not included in the plugin ZIP.
