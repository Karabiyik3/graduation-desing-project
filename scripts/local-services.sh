#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
. scripts/local-env.sh

if ! command -v docker >/dev/null 2>&1 || ! docker info >/dev/null 2>&1; then
    printf 'Docker kurulu ve calisir durumda olmali. Backend B00 icin F5 kullanabilirsin.\n' >&2
    exit 1
fi
if [ ! -x .tools/supabase ]; then
    printf 'Once VS Code gorevini calistir: Yerel: Supabase CLI hazirla\n' >&2
    exit 1
fi

case "${1:-}" in
    start)
        mkdir -p .local
        printf 'starting\n' > .local/supabase-state.txt
        network=yusuf-erp-local
        if docker network inspect "$network" >/dev/null 2>&1; then
            binding=$(docker network inspect --format '{{index .Options "com.docker.network.bridge.host_binding_ipv4"}}' "$network")
            if [ "$binding" != '127.0.0.1' ]; then
                printf 'Yerel ag 127.0.0.1 baglantisina ayarli degil; baslatma durduruldu.\n' >&2
                exit 1
            fi
        else
            docker network create --opt com.docker.network.bridge.host_binding_ipv4=127.0.0.1 "$network" >/dev/null
        fi
        # CLI stdout contains local credentials; do not write it to the terminal or a log file.
        # Docker Desktop can restore the existing database before its health check is ready.
        project_id=$(python3 scripts/local_config.py project)
        for attempt in {1..30}; do
            state=$(docker inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{end}}' "supabase_db_${project_id}" 2>/dev/null || true)
            [ "$state" = starting ] || break
            sleep 2
        done
        .tools/supabase start --network-id "$network" >/dev/null
        if ! python3 scripts/check-local-bindings.py; then
            .tools/supabase stop >/dev/null
            printf 'binding_blocked\n' > .local/supabase-state.txt
            exit 1
        fi
        printf 'ready\n' > .local/supabase-state.txt
        printf 'Yerel Supabase baslatildi. Yerel ayarlar ve ERP migration gorevleri kullanilabilir.\n'
        ;;
    stop)
        .tools/supabase stop >/dev/null
        printf 'stopped\n' > .local/supabase-state.txt
        printf 'Yerel Supabase durduruldu; veri silen reset/no-backup islemi uygulanmadi.\n'
        ;;
    *) printf 'Kullanim: local-services.sh start|stop\n' >&2; exit 1 ;;
esac
