# Beta 1 release checklist

## Automated and local release gates

- [x] Public name is `Jellyfin SubNotify`; GUID remains `f171de1e-4bc4-4e12-9f95-4579284c5095`.
- [x] Jellyfin Server/API packages and `targetAbi` are pinned to `10.11.11`.
- [x] .NET SDK is pinned to `9.0.316`; NuGet and npm dependency graphs are locked.
- [x] Release build, Web enhancer typecheck, package allowlist and full automated tests pass with zero warnings.
- [x] ZIP contains only `Jellyfin.Plugin.Subscriptions.dll`; MD5 is generated for Jellyfin and SHA-256 for administrators.
- [x] Repository scan contains no real webhook URL, token, NAS address, SSH alias or user media/person name.
- [x] Authentication, media access, SSRF, encryption fail-closed, log redaction, event/delivery idempotency and concurrent leasing are covered.
- [x] Plugin-owned key ring, Web exact-hash injection and safe restore have automated tests.
- [x] The plugin ZIP does not ship a native SQLite library; tests and the offline migration tool use `SQLitePCLRaw.bundle_e_sqlite3` 2.1.12 or later.
- [ ] Resolve or explicitly accept the inherited Jellyfin 10.11.11 host risk from `SQLitePCLRaw.lib.e_sqlite3` 2.1.10 (`GHSA-2m69-gcr7-jv3q`). Do not claim this is fixed by the plugin's clean package graph.

## Real Jellyfin gates

- [x] Jellyfin 10.11.11 / Unraid loads 0.2.0.1, initializes schema 8 and remains healthy after container restarts.
- [x] Pre-Beta test subscriptions/channels were migrated offline, re-encrypted and decrypted with the new persistent key ring.
- [x] Actor/tag/library UI, classified list, inline editor, channel bulk application and recent delivery UI were exercised in Jellyfin Web.
- [ ] Trigger one final Movie ItemAdded with the exact release candidate and verify standard + private messages on at least ntfy and ServerChan.
- [ ] Trigger multiple episodes of one series inside the batch window and verify one aggregated notification.
- [ ] Switch between two Jellyfin users and perform SPA route round-trips; verify UI/data isolation and no stale menu state.
- [ ] Restart Jellyfin with a pending event/delivery and verify recovery without duplicate notification.
- [ ] Run **Prepare uninstall**, verify the original Web index hash, repeat for idempotency, reinstall and confirm data/key reuse.
- [ ] Install from the final public `manifest.json` on an empty Jellyfin 10.11.11 instance, then test one repository upgrade/reinstall cycle.

## Publication gates

- [x] Select public repository `jeron-lgy/jellyfin-plugin-subnotify`.
- [ ] Seed the first public repository from a clean/squashed release snapshot. Do not push the private development history, which contains obsolete test and local operations context.
- [ ] Replace `__GITHUB_OWNER__` in `build.yaml` and generate a real `manifest.json` using the final GitHub Release asset URL.
- [ ] Publish the verified ZIP and `.sha256` as GitHub Release assets; do not rebuild between checksum generation and upload.
- [ ] Validate the raw `manifest.json` URL from outside the maintainer session and install from it.
- [ ] Create signed/annotated tag `v0.2.0-beta.1` only after all required checks pass.
- [ ] Publish Beta limitations: Jellyfin 10.11.11 Web only, exact supported Web hash, administrator-first install/uninstall, and no support promise for other clients.

## Known host dependency risk

Jellyfin 10.11.11 pins `Microsoft.Data.Sqlite` 9.0.11, whose host runtime resolves `SQLitePCLRaw.lib.e_sqlite3` 2.1.10. GitHub classifies versions through 2.1.11 as affected by `GHSA-2m69-gcr7-jv3q` (SQLite before 3.50.2 memory corruption). SubNotify deliberately packages only its own DLL and therefore cannot replace Jellyfin's process-wide native SQLite safely. Public Beta publication must either wait for a supported Jellyfin host with a corrected runtime or record an explicit maintainer risk acceptance and disclose the inherited limitation.
