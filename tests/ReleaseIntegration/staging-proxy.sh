#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
export KIAN_ADMIN_ORIGIN=https://admin.example.test KIAN_MEDIA_ORIGIN=https://media.example.test KIAN_LEARNING_ORIGIN=https://learning.example.test
for host in admin.example.test media.example.test learning.example.test; do
  mkdir -p "$tmp/certs/$host"
  openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj "/CN=$host" -keyout "$tmp/certs/$host/privkey.pem" -out "$tmp/certs/$host/fullchain.pem" >/dev/null 2>&1
done
python3 deploy/staging/render-proxy.py --cert-root /fixture/certs > "$tmp/default.conf"
docker run --rm --network none -v "$tmp:/fixture:ro" -v "$tmp/default.conf:/etc/nginx/conf.d/default.conf:ro" nginx:1.28-alpine nginx -t
echo "Generated HTTPS proxy syntax validated with fixture certificates."
