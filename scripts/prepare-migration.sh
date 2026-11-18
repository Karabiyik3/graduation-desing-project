#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
dotnet_cmd=dotnet
if ! command -v "$dotnet_cmd" >/dev/null 2>&1; then dotnet_cmd=/usr/local/share/dotnet/dotnet; fi
mkdir -p .local
"$dotnet_cmd" tool restore > .local/migration-generation.log 2>&1
"$dotnet_cmd" ef migrations add InitialErp --project backend/src/YusufErp.Api --output-dir Persistence/Migrations >> .local/migration-generation.log 2>&1
printf 'EF migration dosyasi hazirlandi.\n'
