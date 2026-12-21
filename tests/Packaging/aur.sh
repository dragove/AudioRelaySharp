#!/usr/bin/env bash
# Exercise first push, retry and update policies with a disposable file-only Git remote.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
trap 'rm -r -- "$work"' EXIT
recipe=$work/recipe
cp -R "${1:?usage: aur.sh RECIPE}" "$recipe"
remote=$work/audiorelaysharp-bin.git
export GIT_ALLOW_PROTOCOL=file GIT_CONFIG_NOSYSTEM=1 GIT_CONFIG_GLOBAL=/dev/null
export GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0="url.file://$work/.insteadOf" GIT_CONFIG_VALUE_0=ssh://aur@aur.archlinux.org/
export AUR_SSH_KEY=dummy
git init --bare -q -b master "$remote"

publish() {
    bash "$root/scripts/aur/publish.sh" "$recipe" "$1" "$2" > "$work/log" 2>&1 || {
        cat "$work/log" >&2
        return 1
    }
}
reject() {
    if publish "$@" 2>/dev/null; then
        echo "Unexpectedly accepted $*" >&2
        exit 1
    fi
}
# Use fixed test versions regardless of which release is under test.
set_version() {
    sed -i "s/^pkgver=.*/pkgver=$1/;s/^pkgrel=.*/pkgrel=$2/" "$recipe/PKGBUILD"
    sed -i "s/pkgver = .*/pkgver = $1/;s/pkgrel = .*/pkgrel = $2/" "$recipe/.SRCINFO"
}
set_version 1.0.9 1
publish v1.0.9 1
publish v1.0.9 1
reject v1.0.10 1
echo '# packaging change' >> "$recipe/PKGBUILD"
reject v1.0.9 1
set_version 1.0.9 2
publish v1.0.9 2
set_version 1.0.10 1
publish v1.0.10 1
set_version 1.0.9 3
reject v1.0.9 3
set_version 1.0.11 1
sed -i 's#url = .*#url = https://example.invalid/#' "$recipe/.SRCINFO"
reject v1.0.11 1
[[ $(git --git-dir="$remote" rev-list --count master) == 3 ]]
[[ $(git --git-dir="$remote" ls-tree --name-only master | wc -l) == 4 ]]
echo 'Verified first push, retry, version ordering, packaging revisions and metadata checks.'
