#!/usr/bin/env bash
# Publish only the recipe. Never source the PKGBUILD or build packages in this job.
set -euo pipefail
shopt -s inherit_errexit
export LC_ALL=C
umask 077
recipe=${1:?usage: publish.sh RECIPE vX.Y.Z PKGREL}
tag=${2:?missing tag}
revision=${3:?missing pkgrel}
[[ $tag =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ && $revision =~ ^[1-9][0-9]*$ ]]
pkg=audiorelaysharp-bin
version=${tag#v}-$revision
files=(PKGBUILD .SRCINFO AudioRelaySharp.desktop LICENSE)
for file in "${files[@]}"; do
    [[ -f $recipe/$file && -s $recipe/$file && ! -L $recipe/$file ]]
done
recipe=$(realpath "$recipe")
# Parse only the fields used here, never shell code from the remote repository.
read_version() {
    local info=$1 ver rel
    grep -Fxq "pkgbase = $pkg" "$info"
    grep -Fxq "pkgname = $pkg" "$info"
    grep -Eq '^[[:space:]]+url = https://github\.com/mysteriousmy/AudioRelaySharp$' "$info"
    if grep -Eq '^[[:space:]]*epoch =' "$info"; then return 1; fi
    ver=$(awk '$1=="pkgver" {print $3}' "$info")
    rel=$(awk '$1=="pkgrel" {print $3}' "$info")
    [[ $ver =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && $rel =~ ^[1-9][0-9]*$ ]]
    echo "$ver-$rel"
}
incoming=$(read_version "$recipe/.SRCINFO")
[[ $incoming == "$version" ]]
grep -Fxq "pkgver=${tag#v}" "$recipe/PKGBUILD"
grep -Fxq "pkgrel=$revision" "$recipe/PKGBUILD"

: "${AUR_SSH_KEY:?set the AUR environment secret first}"
tmp=$(mktemp -d)
trap 'rm -r -- "$tmp"' EXIT
printf '%s\n' "$AUR_SSH_KEY" > "$tmp/key"
unset AUR_SSH_KEY
# ED25519 fingerprint on https://aur.archlinux.org/ (verified 2026-12-21).
echo 'aur.archlinux.org ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIEuBKrPzbawxA/k2g6NcyV5jmqwJ2s+zpgZGZ7tpLIcN' > "$tmp/hosts"
export GIT_SSH_COMMAND="ssh -F /dev/null -o BatchMode=yes -o IdentitiesOnly=yes -o IdentityAgent=none \
    -o StrictHostKeyChecking=yes -o GlobalKnownHostsFile=/dev/null -o HostKeyAlgorithms=ssh-ed25519 \
    -o UserKnownHostsFile='$tmp/hosts' -o ConnectTimeout=20 -i '$tmp/key'"
git -c init.defaultBranch=master clone --no-checkout "ssh://aur@aur.archlinux.org/$pkg.git" "$tmp/repo"
cd "$tmp/repo"
if git rev-parse --verify --quiet HEAD >/dev/null; then
    [[ $(git branch --show-current) == master ]]
    diff -u <(printf '%s\n' "${files[@]}" | sort) <(git ls-tree -r --name-only HEAD | sort) \
        || { echo 'Unexpected AUR tree. Review upstream before publishing.' >&2; exit 1; }
    git show HEAD:.SRCINFO > "$tmp/previous"
    old=$(read_version "$tmp/previous")
else
    [[ -z $(git ls-remote --heads origin) ]]
    old=''
fi
for file in "${files[@]}"; do install -m644 "$recipe/$file" "$file"; done
git add -- "${files[@]}"
if git diff --cached --quiet; then
    echo "AUR already contains $pkg $version."
    exit 0
fi
if [[ -n $old && ( $old == "$version" || $(printf '%s\n' "$old" "$version" | sort -V | tail -1) != "$version" ) ]]; then
    echo "Refusing to replace $old with $version. Increase pkgrel for packaging fixes." >&2
    exit 1
fi
git -c user.name=mysteriousmy -c user.email=95456790+mysteriousmy@users.noreply.github.com \
    commit -m "Update $pkg to $version"
git push origin HEAD:refs/heads/master
[[ $(git ls-remote origin refs/heads/master | cut -f1) == "$(git rev-parse HEAD)" ]]
echo "Published https://aur.archlinux.org/packages/$pkg ($version)"
