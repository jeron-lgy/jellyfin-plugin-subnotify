#!/usr/bin/env bash
set -euo pipefail

domain="ntfy.example.com"
deploy_root="/opt/1panel/docker/compose/ntfy"
acme_root="$deploy_root/acme"
cert_root="/opt/1panel/www/sites/$domain/ssl"
web_root="/opt/1panel/apps/openresty/openresty/root"
acme_client="$acme_root/acme.sh"

set +e
"$acme_client" --home "$acme_root" --config-home "$acme_root" \
  --renew --server letsencrypt -d "$domain" --webroot "$web_root" --ecc
renew_status=$?
set -e

# acme.sh returns 2 when the certificate is healthy and renewal is not due.
if [[ "$renew_status" -eq 2 ]]; then
  exit 0
fi
if [[ "$renew_status" -ne 0 ]]; then
  exit "$renew_status"
fi

"$acme_client" --home "$acme_root" --config-home "$acme_root" \
  --install-cert -d "$domain" --ecc \
  --key-file "$cert_root/privkey.pem" \
  --fullchain-file "$cert_root/fullchain.pem"

chmod 600 "$cert_root/privkey.pem"
openresty_container="$(docker ps --format '{{.Names}}' | grep '^1Panel-openresty-' | head -1)"
test -n "$openresty_container"
docker exec "$openresty_container" nginx -t
docker exec "$openresty_container" nginx -s reload
