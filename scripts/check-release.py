#!/usr/bin/env python3
"""Check a local package set against its hashes, expected assets and ABI."""
import hashlib
import struct
import sys
import tarfile
import zipfile
from pathlib import Path, PurePosixPath

sys.dont_write_bytecode = True
from release import CABLE, CABLE_HASH, MAC_MINIMUM, NAME, ROOT, VERSION, digest, macos, source_files


def require(valid, message):
    if not valid:
        raise SystemExit(message)


def check_files(names):
    require(len(names) == len(set(names)), "Duplicate archive entries")
    for name in names:
        p = PurePosixPath(name)
        require(not p.is_absolute() and ".." not in p.parts and "\\" not in name and ":" not in name,
                f"Unexpected path {name}")
        require(p.suffix.lower() not in {".keystore", ".jks", ".pfx", ".p12", ".key", ".pem", ".pdb", ".dbg"}
                and p.name not in {"settings.json", "instance.lock", ".env"}, f"Private or debug file {name}")


def check_windows_icons(exe):
    # The Win32 shell uses the ICO resources in the PE. AwAUI creates both HWND
    # icons from a separate embedded bitmap when the application opens.
    require((ROOT / "assets/relay-128.png").read_bytes() in exe, "Missing or outdated window icon")
    ico = (ROOT / "assets/relay.ico").read_bytes()
    reserved, kind, count = struct.unpack_from("<HHH", ico)
    require((reserved, kind) == (0, 1) and 6 + count * 16 <= len(ico), "Invalid application icon")
    sizes = set()
    for index in range(count):
        width, height, length, start = struct.unpack_from("<BB6xII", ico, 6 + index * 16)
        require(width == height and length > 0 and start + length <= len(ico), "Invalid ICO image")
        require(ico[start:start + length] in exe, f"Missing or outdated {width or 256}px application icon")
        sizes.add(width or 256)
    require({16, 32, 256} <= sizes, "Incomplete application icon")


def verify(path):
    prefix = path.name.removesuffix(".tar.gz").removesuffix(".zip") + "/"
    if path.name.endswith(".tar.gz"):
        with tarfile.open(path, "r:gz") as archive:
            items = archive.getmembers()
            require(all(i.isfile() or i.isdir() for i in items), "Unexpected link or special file")
            check_files([i.name for i in items])
            data = {i.name: archive.extractfile(i).read() for i in items if i.isfile()}
            exe = prefix + "AudioRelaySharp"
            require(archive.getmember(exe).mode & 0o111 and data[exe].startswith(b"\x7fELF\x02"),
                    "Expected executable ELF64")
            require((ROOT / "assets/relay-128.png").read_bytes() in data[exe],
                    "Missing or outdated Linux window icon")
    else:
        with zipfile.ZipFile(path) as archive:
            check_files(archive.namelist())
            data = {n: archive.read(n) for n in archive.namelist() if not n.endswith("/")}
            if path.name.endswith("-osx-universal.zip"):
                contents = prefix + macos.BUNDLE + "/Contents/"
                exe = archive.getinfo(contents + "MacOS/" + macos.EXECUTABLE)
                require((exe.external_attr >> 16) & 0o111, "Missing macOS executable bit")
                macos.verify({k.removeprefix(contents): v for k, v in data.items() if k.startswith(contents)},
                             VERSION, MAC_MINIMUM)
                web_root = contents + "Resources/Web/"
                data.update({prefix + "Web/" + k.removeprefix(web_root): v for k, v in data.items()
                             if k.startswith(web_root)})
        if path.suffix == ".apk":
            for abi in ("arm64-v8a", "x86_64"):
                require(data[f"lib/{abi}/libRelay.Android.so"].startswith(b"\x7fELF\x02"), abi)
            require(not any(n.endswith(".dll") for n in data), "Unexpected managed Android DLL")
            require(any(n.endswith("/AudioRelaySharp.txt") for n in data), "Missing Android notices")
            return None
        if path.name.endswith("-source.zip"):
            expected = {prefix + f.relative_to(ROOT).as_posix() for f in source_files()}
            require(data.keys() == expected, "Source archive does not match this checkout's file list")
            for f in source_files():
                require(data[prefix + f.relative_to(ROOT).as_posix()] == f.read_bytes(), f"Outdated source {f}")
            return None
        if path.name.endswith("-win-x64.zip"):
            for name in ("AudioRelaySharp.exe", "datachannel.dll"):
                require(data[prefix+name].startswith(b"MZ"), f"Missing Windows PE {name}")
            check_windows_icons(data[prefix+"AudioRelaySharp.exe"])
            if prefix + CABLE in data:
                require(hashlib.sha256(data[prefix+CABLE]).hexdigest() == CABLE_HASH, "VB-CABLE ZIP changed")
                require(prefix+"VB-CABLE.md" in data, "Missing VB-Audio notice")
    for name in ["LICENSE", "README.md", "THIRD_PARTY.md", "licenses/AwAUI.txt",
                 "Web/index.html", "Web/processor.js", "Web/audio.js", "Web/transport.js",
                 "licenses/Opus.txt", "Web/opus.js", "Web/opus.wasm"]:
        require(prefix+name in data, f"Missing {name}")
    for asset in (ROOT / "src/Browser/wwwroot").iterdir():
        if asset.is_file():
            require(data.get(prefix+"Web/"+asset.name) == asset.read_bytes(),
                    f"Missing or outdated Web asset {asset.name}")
    framework = prefix + "Web/_framework/"
    boot = data[framework + "dotnet.js"]
    modules = [n for n in data if n.startswith(framework) and n.endswith(".wasm")]
    require(sum(n.startswith(framework + "dotnet.native") for n in modules) == 1, "Expected one WebAssembly runtime")
    for name in modules:
        require(data[name].startswith(b"\x00asm") and name.removeprefix(framework).encode() in boot,
                f"Broken or stale WebAssembly module {name}")
    return {n.removeprefix(prefix): hashlib.sha256(body).digest() for n, body in data.items()
            if n.startswith(prefix + "Web/")}


def main():
    directory = Path(sys.argv[1]) if len(sys.argv)>1 else ROOT / "artifacts/release"
    hashes = (directory / "SHA256SUMS").read_text(encoding="ascii").splitlines()
    present = {p.name for p in directory.glob(NAME+"-*") if p.is_file()}
    require(hashes and len(hashes) == len(present), "Incorrect checksum file count")
    expected_web = None
    for line in hashes:
        digest_hex, name = line.split("  ",1)
        require(name in present, f"Unexpected file {name}")
        present.remove(name)
        package = directory / name
        require(digest(package) == digest_hex, f"Digest mismatch for {name}")
        web = verify(package)
        if web:
            require(expected_web is None or web == expected_web, "Web client differs between packages")
            expected_web = web
        print(f"OK  {name}")


if __name__ == "__main__":
    main()
