# Jellyfin SubNotify one-time migration tool

This console tool is an operator-only bridge from the pre-Beta Jellyfin host Data Protection key ring to the plugin-owned Beta key ring. It is not included in the plugin ZIP and must not run during normal Jellyfin startup.

The tool fails closed unless:

- both databases use schema 8;
- source subscription, active-channel and active-link counts match explicit expectations;
- every active source channel and enabled provider integration decrypts with one exact old application discriminator;
- every referenced Jellyfin user, actor, library target and scoped library still exists;
- the destination contains no subscriptions, channels, links, deliveries or queued events;
- every channel can be decrypted again with the new key ring after re-encryption;
- migrated ntfy channels use the same server origin as the preserved destination ntfy integration;
- SQLite integrity and foreign-key checks pass.

Deleted channels, delivery history, event inbox rows and provider integrations are intentionally not migrated. `HighlyPrivate` active channels are normalized to the Beta UI's `Private` value. The destination's current provider integrations always win.

Example read-only probe:

```powershell
dotnet run --project tools/Jellyfin.SubNotify.Migration -- probe `
  --old-db C:\secure-temp\old.db `
  --old-keys C:\secure-temp\old-keys `
  --expect-subscriptions 12 `
  --expect-channels 3 `
  --expect-links 2
```

Run `migrate` only against offline database and key-ring copies. Back up the live destination first, validate the migrated copy, and replace the live database atomically while Jellyfin is stopped.
