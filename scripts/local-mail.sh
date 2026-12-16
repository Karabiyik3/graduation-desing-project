#!/usr/bin/env bash
# Local test mailbox (Mailpit). Mail sent by the ERP lands here and never leaves the machine.
# SMTP 127.0.0.1:1025 · web inbox http://127.0.0.1:8025
set -eu
cd "$(dirname "$0")/.."
. scripts/local-env.sh
name=erp-mailpit
case "${1:-}" in
    start)
        if docker ps -a --format '{{.Names}}' | grep -qx "$name"; then docker start "$name" >/dev/null
        else docker run -d --name "$name" --restart unless-stopped -p 127.0.0.1:1025:1025 -p 127.0.0.1:8025:8025 axllent/mailpit:v1.21.0 >/dev/null
        fi
        printf 'Yerel posta kutusu hazir: http://127.0.0.1:8025 (SMTP 127.0.0.1:1025)\n'
        ;;
    stop) docker stop "$name" >/dev/null && printf 'Yerel posta kutusu durduruldu.\n' ;;
    *) printf 'Kullanim: %s start|stop\n' "$0" >&2; exit 2 ;;
esac
