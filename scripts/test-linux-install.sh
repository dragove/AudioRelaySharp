#!/usr/bin/env bash
# Run the binary from each layout without touching the user's installed packages.
set -euo pipefail
folder="$(realpath "$1")"
d="$(mktemp -d)"
trap 'rm -rf "$d"' EXIT
tar -xzf "$folder"/*.tar.gz -C "$d"
dpkg-deb -x "$folder"/*.deb "$d/deb"
desktop-file-validate "$d/deb/usr/share/applications/AudioRelaySharp.desktop"
"$d"/AudioRelaySharp-*-linux-*/AudioRelaySharp --check-local
"$d/deb/usr/bin/audiorelaysharp" --check-local
"$folder"/*.AppImage --appimage-extract-and-run --check-local
echo 'Verified portable, Debian and AppImage audio loopback.'
