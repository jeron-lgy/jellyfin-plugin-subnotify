# Self-hosted ntfy deployment template

This directory is a reference template for a dedicated Jellyfin SubNotify ntfy
endpoint. Replace every `ntfy.example.com` value and deployment path with values
for your own server before applying it. Do not commit SSH aliases, private key
paths, public IPs, access tokens or a live publisher topic.

## Runtime

- Container: `ntfy-jellyfin`
- Image: `binwiederhier/ntfy:v2.27.0`
- Published port: `127.0.0.1:8081 -> 80` only
- Restart policy: `unless-stopped`
- Configuration: `/opt/1panel/docker/compose/ntfy/config/server.yml`
- Persistent data: `/opt/1panel/docker/compose/ntfy/data`
- OpenResty vhost: `/opt/1panel/www/conf.d/ntfy.example.com.conf`
- Android client files: `/opt/1panel/www/sites/ntfy.example.com/downloads`

Useful commands:

```bash
docker ps --filter name=ntfy-jellyfin
docker logs --tail 100 ntfy-jellyfin
docker restart ntfy-jellyfin
curl -fsS https://ntfy.example.com/v1/health
curl -fsSI https://ntfy.example.com/download/ntfy-android.apk
```

## Android client download

The stable public URL is `https://ntfy.example.com/download/ntfy-android.apk`.
It serves an unchanged F-Droid-signed ntfy APK mirrored from the trusted TUNA
F-Droid repository. Keep the public URL stable when replacing the versioned APK,
and regenerate the adjacent `.sha256` file after every update. Do not mix this
F-Droid signing track with GitHub or Google Play builds on existing phones.

Before enabling a new APK, verify its filename/version against the F-Droid package
API or signed repository index, calculate SHA-256, test the OpenResty configuration,
and retain the previous APK as a rollback file outside the public URL.

## Certificate

- Certificate directory: `/opt/1panel/www/sites/ntfy.example.com/ssl`
- Renewal script: `/opt/1panel/docker/compose/ntfy/renew-cert.sh`
- Cron: `/etc/cron.d/ntfy-cert-renew`
- Schedule: daily at 03:17; acme.sh renews only when due

Manual validation:

```bash
/opt/1panel/docker/compose/ntfy/renew-cert.sh
openssl x509 \
  -in /opt/1panel/www/sites/ntfy.example.com/ssl/fullchain.pem \
  -noout -subject -issuer -dates
```

## Access model

- `jellyfin-publisher` has write-only access to `jfs-*`.
- Anonymous clients have read-only access to `jfs-*`.
- All other access is denied by default.
- The publisher token is stored encrypted by the Jellyfin plugin; no plaintext
  token is retained in temporary files on either server.
- The public ntfy web shell does not enumerate topics. Per-user topics are
  randomly generated capability secrets and must not be shared.
- OpenResty adds HSTS, no-sniff, no-referrer, frame-deny, restricted browser
  permissions, and `noindex` response headers. ntfy's built-in per-visitor
  connection and request limits remain enabled.
