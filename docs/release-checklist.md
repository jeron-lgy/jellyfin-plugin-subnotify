# Beta 2 multi-ABI release checklist

## Automated and local release gates

- [x] Public name is `Jellyfin SubNotify`; GUID remains `f171de1e-4bc4-4e12-9f95-4579284c5095`.
- [x] Jellyfin 10.9.0, 10.10.0 and 10.11.0 API floors compile separately; manifest minimum ABIs are `10.9.0.0`, `10.10.0.0` and `10.11.0.0`.
- [x] CI installs .NET 8 and .NET 9; NuGet uses a separate lock file for every ABI and npm is locked.
- [x] All three Release builds, 192 tests per ABI, Web enhancer typecheck and package allowlist pass with zero warnings.
- [x] Each ABI ZIP contains only `Jellyfin.Plugin.Subscriptions.dll`; MD5 is generated for Jellyfin and SHA-256 for administrators.
- [x] Repository scan contains no real webhook URL, token, NAS address, SSH alias or user media/person name.
- [x] Authentication, media access, SSRF, encryption fail-closed, log redaction, event/delivery idempotency and concurrent leasing are covered.
- [x] Plugin-owned key ring, Web exact-hash injection and safe restore have automated tests.
- [x] The plugin ZIP does not ship a native SQLite library; tests and the offline migration tool use `SQLitePCLRaw.bundle_e_sqlite3` 2.1.12 or later.
- [x] Exact known host-only vulnerability entries are tracked in `build.host-vulnerabilities.json`; any non-allowlisted finding still fails CI.

## Real Jellyfin gates

- [x] Jellyfin 10.11.11 / Unraid loads 0.2.0.1, initializes schema 8 and remains healthy after container restarts.
- [x] Pre-Beta test subscriptions/channels were migrated offline, re-encrypted and decrypted with the new persistent key ring.
- [x] Actor/tag/library UI, classified list, inline editor, channel bulk application and recent delivery UI were exercised in Jellyfin Web.
- [ ] Trigger one final Movie ItemAdded with the exact release candidate and verify standard + private messages on at least ntfy and ServerChan.
- [ ] Trigger multiple episodes of one series inside the batch window and verify one aggregated notification.
- [ ] Switch between two Jellyfin users and perform SPA route round-trips; verify UI/data isolation and no stale menu state.
- [ ] Restart Jellyfin with a pending event/delivery and verify recovery without duplicate notification.
- [ ] Run **Prepare uninstall**, verify the original Web index hash, repeat for idempotency, reinstall and confirm data/key reuse.
- [ ] Install from the final public `manifest.json` on one 10.9.x, one 10.10.x and one 10.11.x instance; confirm each downloads its matching ABI ZIP.

## Publication gates

- [x] Select public repository `jeron-lgy/jellyfin-plugin-subnotify`.
- [ ] Seed the first public repository from a clean/squashed release snapshot. Do not push the private development history, which contains obsolete test and local operations context.
- [x] Build matrix and manifest generator use the real `jeron-lgy/jellyfin-plugin-subnotify` release layout without placeholder asset URLs.
- [ ] Publish all three verified ZIPs and `.sha256` files as GitHub Release assets; do not rebuild between checksum generation and upload.
- [ ] Validate the raw `manifest.json` URL from outside the maintainer session and install from it.
- [ ] Create signed/annotated tag `v0.2.0-beta.2` only after all required checks pass.
- [ ] Publish Beta limitations: 10.9/10.10 are new test candidates; Web injection only supports exact registered hashes; administrator-first install/uninstall; no UI promise for other clients.

## Known host dependency risk

SubNotify deliberately packages only its own DLL and cannot safely replace Jellyfin's process-wide framework or native SQLite libraries. The 10.9.0 API floor resolves host `System.Text.Json` 8.0.3, which is affected by `GHSA-hh2w-p6rv-4g7w` and `GHSA-8g4q-xg66-9fp4`; the 10.9 plugin package does not contain that assembly. Administrators who intentionally remain on old Jellyfin patches accept the host's security state and should prefer the latest patch within their chosen major version.
