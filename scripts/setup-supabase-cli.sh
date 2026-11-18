#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."

version=3.0.0
if [ -x .tools/supabase ] && [ "$(.tools/supabase --version 2>/dev/null)" = "$version" ]; then
    printf 'Sabitlenmis Supabase CLI zaten hazir.\n'
    exit 0
fi
platform="$(uname -s)-$(uname -m)"
case "$platform" in
    Darwin-arm64) target=darwin_arm64; checksum=3b0bfc4602cd7d55ffc78a6b72443d3b8e5fdd856b777e75977978dceb3e44cc ;;
    Darwin-x86_64) target=darwin_amd64; checksum=d14cdb8536eb37b0f3b6d8c70fa5497b941f71005f0b2ac152b6e6c62864529c ;;
    Linux-aarch64) target=linux_arm64; checksum=243474fb5b491a0df04682fc1941cc5519559a1178ae01c225c633eda2e8acb8 ;;
    Linux-x86_64) target=linux_amd64; checksum=eeb61edcd59a4735fcb5e58596574f25d03d420efca779f43ddb307e1cc5c754 ;;
    *) printf 'Bu yardimci macOS/Linux icindir.\n' >&2; exit 1 ;;
esac

mkdir -p .tools
archive=".tools/supabase_${version}_${target}.tar.gz"
curl --fail --show-error --location --retry 2 \
    "https://github.com/supabase/cli/releases/download/v${version}/supabase_${version}_${target}.tar.gz" \
    --output "$archive"
if command -v shasum >/dev/null 2>&1; then
    actual=$(shasum -a 256 "$archive" | cut -d ' ' -f 1)
else
    actual=$(sha256sum "$archive" | cut -d ' ' -f 1)
fi
if [ "$actual" != "$checksum" ]; then
    printf 'Supabase CLI dosya butunlugu dogrulanamadi; kurulum durduruldu.\n' >&2
    exit 1
fi
tar -xzf "$archive" -C .tools supabase
chmod 755 .tools/supabase
.tools/supabase --version
