#!/usr/bin/env bash
# Here x86_64 and aarch64 select different release inputs. No cross-compiler is required.
set -euo pipefail
version=$1
revision=$2
(cd recipe && makepkg --printsrcinfo > .SRCINFO)
for arch in x86_64 aarch64; do
    if [[ $arch == x86_64 ]]; then rid=x64; machine=62; else rid=arm64; machine=183; fi
    mkdir "$arch"
    (
        cd "$arch"
        cp ../recipe/{PKGBUILD,AudioRelaySharp.desktop} .
        archive="AudioRelaySharp-$version-linux-$rid.tar.gz"
        cp "../archives/$archive" .
        cp /etc/makepkg.conf makepkg.conf
        printf '\nCARCH=%s\nPKGEXT=.pkg.tar.zst\n' "$arch" >> makepkg.conf
        PACKAGER='AudioRelaySharp <95456790+mysteriousmy@users.noreply.github.com>' \
            makepkg --config "$PWD/makepkg.conf" --nodeps --noconfirm
        file="audiorelaysharp-bin-$version-$revision-$arch.pkg.tar.zst"
        mkdir package
        bsdtar -xf "$file" -C package
        app=package/usr/lib/audiorelaysharp
        exe=$app/AudioRelaySharp
        original="src/${archive%.tar.gz}"
        grep -Fxq "arch = $arch" package/.PKGINFO
        test -x package/usr/bin/audiorelaysharp
        test package/usr/bin/audiorelaysharp -ef "$exe"
        test "$(od -An -tu2 -j18 -N2 "$exe" | tr -d ' ')" = "$machine"
        cmp "$original/AudioRelaySharp" "$exe"
        diff -qr "$original/Web" "$app/Web"
        cmp AudioRelaySharp.desktop package/usr/share/applications/AudioRelaySharp.desktop
        cmp "$original/LICENSE" package/usr/share/licenses/audiorelaysharp-bin/LICENSE
        test -s package/usr/share/icons/hicolor/scalable/apps/AudioRelaySharp.svg
        test -s package/usr/share/icons/hicolor/128x128/apps/AudioRelaySharp.png
        test -s package/usr/share/doc/audiorelaysharp-bin/README.zh-CN.md
        test -z "$(find package/usr -xtype l -print -quit)"
        mv "$file" ../
        echo "Verified $file"
    )
done
