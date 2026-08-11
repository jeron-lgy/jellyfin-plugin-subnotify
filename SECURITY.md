# Security policy

## Supported versions

Until a stable release exists, only the latest published Jellyfin SubNotify Beta receives security fixes. Internal `0.1.x` builds are unsupported.

## Reporting a vulnerability

Use the GitHub repository's **Security → Advisories → Report a vulnerability** flow. Do not open a public issue containing webhook URLs, tokens, ntfy topics, WxPusher identifiers, media names, logs with personal data, or a reproducible exploit.

Include the Jellyfin version, SubNotify version, installation type, affected provider and minimal redacted reproduction steps. Replace every credential and private URL with an explicit placeholder. Maintainers will confirm receipt, assess impact and coordinate a fixed release before public disclosure.

## Operational boundary

Jellyfin administrators are responsible for protecting the persistent Jellyfin config/data volume and the plugin database/key ring below `DataPath/jellyfin-subscriptions/`. Missing or damaged encryption keys fail closed; support requests must never ask users to publish those keys or encrypted databases.

Every release ZIP contains only `Jellyfin.Plugin.Subscriptions.dll`; it does not replace Jellyfin's process-wide .NET or native SQLite runtime. Security advisories inherited from an old host remain host risks even when SubNotify's package is clean. Exact accepted host-only findings are versioned in `build.host-vulnerabilities.json`; any other NuGet advisory fails CI. Administrators should run the latest patch available within their Jellyfin major version.
