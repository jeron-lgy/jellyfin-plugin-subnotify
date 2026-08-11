# WebEnhancer compatibility layer

This package is intentionally isolated from the server plugin's domain logic. It owns the Jellyfin Web route lifecycle, DOM adapter and bell interactions described in the PRD; exact build detection and index installation remain in the server plugin.

The JavaScript is built from ordered modules into one embedded script and served from the Jellyfin origin with authenticated API calls. The current UI mounts a user-menu entry, native actor/library subscribe actions, context actor/tag actions, declarative channel management, delivery history/retry, subscription filtering/bulk state controls and advanced routing. It accepts both Jellyfin's PascalCase JSON and camelCase test responses and never reads cookies or browser storage directly.

Only exact Jellyfin Web `index.html` hashes registered for the selected server ABI may be patched. Profiles currently cover official Web 10.9.10, 10.10.7 and 10.11.11 distribution files; only 10.11.11 has completed real-browser acceptance. Other builds keep all backend behavior and fail closed on Web injection. Maintainers can reproduce a distribution profile with `scripts/Get-JellyfinWebDistributionProfile.ps1` and derive a pair from an existing original index with `scripts/Get-WebEnhancerCompatibilityProfile.ps1`. Source changes require `npm run build`, and `npm run typecheck` fails if the generated embedded script is stale.

The administrator-facing "Prepare uninstall" action, disabling the enhancer and Jellyfin's uninstall callback all request the same atomic restore. Restoration proceeds only when the active index matches the exact known patched hash and the backup matches the exact original hash; otherwise it fails closed and leaves both files untouched for diagnosis.
