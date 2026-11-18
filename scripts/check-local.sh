#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
. scripts/local-env.sh

missing=0
if command -v dotnet >/dev/null 2>&1; then
    printf '.NET SDK: '
    dotnet --version
elif [ -x /usr/local/share/dotnet/dotnet ]; then
    printf '.NET SDK: '
    /usr/local/share/dotnet/dotnet --version
else
    printf '.NET 10 SDK bulunamadi.\n'
    missing=1
fi

if ! command -v docker >/dev/null 2>&1; then
    printf 'Docker bulunamadi. Yerel Supabase icin Docker kurulumu gerekiyor.\n'
    missing=1
elif ! docker info >/dev/null 2>&1; then
    printf 'Docker kurulu, ancak motoru calismiyor.\n'
    missing=1
else
    printf 'Docker motoru hazir.\n'
fi

if [ -x .tools/supabase ]; then
    printf 'Supabase CLI: '
    .tools/supabase --version
else
    printf 'Supabase CLI hazir degil. VS Code gorevi: Yerel: Supabase CLI hazirla\n'
    missing=1
fi

if [ "$missing" -ne 0 ]; then
    printf 'Backend B00 tek basina calisabilir; veritabani/kimlik altyapisi henuz hazir degil.\n'
    exit 1
fi
