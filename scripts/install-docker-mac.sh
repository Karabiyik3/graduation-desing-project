#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
if [ "$(uname -s)" != Darwin ]; then printf 'Bu kurulum gorevi macOS icindir.\n' >&2; exit 1; fi
if [ -d /Applications/Docker.app ]; then printf 'Docker Desktop zaten mevcut.\n'; exit 0; fi
case "$(uname -m)" in arm64) architecture=arm64 ;; x86_64) architecture=amd64 ;; *) exit 1 ;; esac
mkdir -p .tools
curl --fail --show-error --location --retry 2 --output .tools/Docker.dmg "https://desktop.docker.com/mac/main/$architecture/Docker.dmg"
hdiutil verify .tools/Docker.dmg >/dev/null
mount_point="$PWD/.tools/docker-installer"
mkdir -p "$mount_point"
hdiutil attach .tools/Docker.dmg -nobrowse -mountpoint "$mount_point" >/dev/null
trap 'hdiutil detach "$mount_point" >/dev/null' EXIT
codesign --verify --deep --strict "$mount_point/Docker.app"
spctl --assess --type execute "$mount_point/Docker.app"
ditto "$mount_point/Docker.app" /Applications/Docker.app
printf 'Resmi Docker Desktop uygulamasi hazirlandi. Ilk acilista lisans kosullarini kullanicinin incelemesi gerekir.\n'
