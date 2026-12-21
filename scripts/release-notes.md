## AudioRelaySharp

Stream audio between your computer, phone and browser on a local network. Microphone use and all quality settings are free.

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/README.zh-CN.md)

| Platform / 平台 | Download / 下载 |
| --- | --- |
| Windows x64 / ARM64 | `-setup.exe` for installation, `.zip` for portable use |
| Linux x64 / ARM64 | `.deb` for Debian and Ubuntu, `.AppImage` or `.tar.gz` for other PipeWire desktops |
| Arch Linux | `audiorelaysharp-bin-…-x86_64.pkg.tar.zst` or `…-aarch64.pkg.tar.zst` · [pacman and AUR instructions / 安装指南](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/docs/aur.md) |
| macOS 15+ | Universal `.dmg` or `.zip` for Apple Silicon and Intel |
| Android 8+ | `android.apk` for arm64-v8a and x86_64 |
| Web | Included with desktop builds. The standalone client is in `web.zip`. |
| Source | `source.zip` includes build scripts and workflows. |

Download the matching CPU architecture. Verify the file against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). The installer does not install a driver.

Windows 请按处理器架构选择安装版或便携版。Linux 支持 Wayland 和 X11，需要 PipeWire。Mac 通用版可打开 DMG 后拖入「应用程序」。Windows 程序未签名，Mac 仅有临时签名，未通过 Apple 公证。请按系统安全策略核验。

Android uses a dedicated release key starting with v0.2.5. Development-signed versions require a fresh install. 卸载旧测试版会删除本地设置和配对记录。
