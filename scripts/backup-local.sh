#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
. scripts/local-env.sh
umask 077
container_name="supabase_db_$(python3 scripts/local_config.py project)"
mkdir -p .local/backups
case "${1:-}" in
    backup)
        backup_file=".local/backups/local-$(date -u +%Y%m%dT%H%M%SZ)-$$.dump"
        docker exec "$container_name" pg_dump -U postgres -d postgres --format=custom > "$backup_file"
        printf '%s\n' "$backup_file" > .local/backups/latest.txt
        printf 'backup_ready\n' > .local/backups/state.txt
        printf 'Yerel PostgreSQL yedegi Git disindaki %s dosyasina kaydedildi.\n' "$backup_file"
        ;;
    restore-check)
        backup_file=$(cat .local/backups/latest.txt)
        case "$backup_file" in .local/backups/local-*.dump) ;; *) exit 1 ;; esac
        target_database="erp_restore_$(date -u +%Y%m%d%H%M%S)_$$"
        printf 'restore_started:%s\n' "$target_database" > .local/backups/state.txt
        # A new isolated database is required; this never overwrites or drops the working database.
        docker exec "$container_name" createdb -U postgres "$target_database"
        # Supabase extension-owned tables require its existing maintenance superuser during restore.
        # Preserve original owners so the ERP migration account can inspect its restored tables.
        docker exec -i "$container_name" pg_restore -U supabase_admin --dbname="$target_database" --single-transaction --no-acl < "$backup_file"
        dotnet_cmd=dotnet
        if ! command -v "$dotnet_cmd" >/dev/null 2>&1; then dotnet_cmd=/usr/local/share/dotnet/dotnet; fi
        ASPNETCORE_ENVIRONMENT=Development "$dotnet_cmd" run --project backend/src/YusufErp.Api --no-launch-profile -- --integrity --restore-target "$target_database"
        printf 'restore_ready:%s\n' "$target_database" > .local/backups/state.txt
        printf 'Yedek ayri %s veritabaninda acildi ve tutarliligi denetlendi. Inceleme icin korundu.\n' "$target_database"
        ;;
    *) printf 'Kullanim: backup-local.sh backup|restore-check\n' >&2; exit 1 ;;
esac
