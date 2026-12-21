# AudioRelaySharp desktop preview

Send audio between Windows, Linux, macOS, Android and a browser on your LAN. The app supports multiple simultaneous devices, full duplex, per-device routes and an unlimited microphone mode. It is an independent MIT-licensed implementation with its own wire protocol. Both native peers must run AudioRelaySharp.

## Start listening

1. Extract the full desktop archive. Run `AudioRelaySharp.exe` on Windows x64 or `./AudioRelaySharp` on Linux x64 with PipeWire and WirePlumber. On Android 8 or later, install the ARM64/x86_64 APK. The preview APK uses a development certificate. The desktop EXE has no Authenticode signature.
2. Open the gear tab and select English. On the computer, set the outgoing shared source to system playback. Enable sharing in Studio.
3. Connect from the other device on the same network. Pick a nearby computer or enter its IPv4 address with the optional port. Use the default speaker to listen. Check the six digits and the requested directions before approving.
4. To send your microphone back, allow an incoming audio sink on the computer and select the microphone as your phone's source. Use headphones for duplex. Pause silences a connected route. Disconnect to release the stream.

Linux can create an independent speaker and microphone per connection. After connecting, select those virtual devices in individual applications. On Windows use an existing virtual cable. For example, send phone audio to **CABLE Input**, then choose **CABLE Output** as the input in your voice application. The standard Windows bundle includes an optional, unchanged copy of [VB-CABLE from VB-Audio](https://www.vb-cable.com/). It's donationware. Please [support the developer and review deployment terms](https://vb-audio.com/Services/licensing.htm). AudioRelaySharp does not install drivers automatically.

## Mac preview

Extract the complete `AudioRelaySharp.app` from the universal archive on macOS 15 or later. The app includes arm64 and x86_64 builds, uses AppKit and Metal and serves the web client over WSS by default. Allow local network access for discovery. System audio sharing uses a private Core Audio tap and needs recording permission. A microphone route needs microphone access. For use as a meeting microphone, install [BlackHole 2ch](https://github.com/ExistentialAudio/BlackHole) separately and use it as both the receiving output and the meeting app's input.

This preview was cross-built and ad-hoc signed on Linux. It has no Developer ID signature or notarization and Gatekeeper may block launch. Hardware and permission prompts still need validation on a Mac. Run `AudioRelaySharp.app/Contents/MacOS/AudioRelaySharp --check-local` for a local pairing and synthetic audio check that leaves the microphone and speakers closed.

## Appearance

Go to **Settings → Theme color** on desktop and Android, or use the colored bars beside the language button in the web player. Pick Mint, Ocean, Iris, Rose, Amber or Lime. Each color works in light and dark mode. Changes apply immediately and stay on the current device or browser origin. Turn on **Reduce motion** to skip the color transition and waveform pulse.

## Browser and mobile

Use the globe button on the desktop to enable browser access. Scan the QR code or visit the displayed HTTPS address. Verify the full SHA-256 fingerprint on the computer against the browser certificate before trusting the self-signed site. Confirm the requested session on the computer each time. If you cannot verify the certificate, use a native client. The standalone Web archive contains files for the desktop server's Web folder.

On Android 10 and later you can share eligible app playback after granting the system capture permission. Protected content and applications that opt out may be silent. For USB use Android USB tethering. The same network settings apply and USB debugging is unnecessary.

## Quality, buffering and ownership

**The connecting device picks the quality. Each listener controls its own playback buffer.** When a phone connects to a sharing computer, its quality applies to computer audio and the return microphone stream. A second phone or browser can select its own quality. Native per-device routes take priority over global defaults. Upgrades preserve existing settings.

- New profiles use **Opus 128 kbps** and **Movies & games (10 ms)**. Choose an Opus target of 10, 24, 32, 64, 96, 128, 160, 256 or 450 kbps, or 16-bit PCM at 1536 kbps per direction. Opus is variable bitrate. The three lowest tiers encode mono. At 10 kbps speech uses 20 ms packets with a minimum 40 ms buffer. Reconnect to change quality.
- Change the buffer while listening. Auto adapts to the stream. Movies & games, Normal and Music request 10, 25 and 100 ms respectively. Custom opens a slider from 5 to 200 ms in 5 ms steps. Packet length and hardware callback size can increase the effective minimum.
- The browser stores these choices locally for the desktop site's address. Playback controls disappear in microphone-only mode. Both WebRTC and the secure WebSocket fallback support every quality. Use the bundled Web folder from the same release as the desktop app.
- On native connections a TCP preference on either end takes priority. Otherwise a forced UDP preference requires UDP. With both ends on Auto the app tries UDP first and can fall back to TCP.

## Troubleshooting

- For dropouts try Auto or Normal buffering. For a stable wired network you can try PCM. A shorter jitter buffer cannot eliminate hardware or Bluetooth latency.
- Windows, Linux and Android clients try Vulkan on the actual window at startup. Check the bottom of Settings for the active renderer. If Vulkan cannot initialize, Windows tries Direct3D 11 and Linux and physical Android devices try OpenGL ES. Use `--software` on desktop to bypass GPU rendering. The web client leaves the graphics backend to the browser.
- Linux 0.2.4 shares the Windows title bar. Drag the app name or empty space to move the window, double-click to maximize or restore, and drag any edge or corner to resize. On native Wayland under niri, minimize hides the window. Launch the app again to bring it back and keep the same audio session.
- Linux prefers native Wayland even on desktops without server-side decorations. Use `AWAUI_LINUX_BACKEND=wayland ./AudioRelaySharp` or `AWAUI_LINUX_BACKEND=x11 ./AudioRelaySharp` to choose explicitly. The native app's Reduce motion switch turns off UI transitions and lowers the waveform refresh rate.
- Allow discovery on UDP 24831 and native connections on TCP/UDP 24832 only on trusted networks. HTTPS and WebSocket use TCP 24833. WebRTC negotiates additional LAN UDP ports. An isolated Wi-Fi network may prevent discovery and direct connections.
- Device and codec changes take effect on reconnect. The connection chart displays control round-trip time and queue depth. Neither equals acoustic end-to-end latency.
- Desktop settings and the private identity are stored under your local application data directory. Never distribute the private identity file.

## Development

Cross-build from Linux using `bash scripts/cross-win.sh` for Windows binaries or `bash scripts/cross-mac.sh` for the universal Mac archive. The desktop project restores AotAnywhere when cross-linking. Mac packaging also needs LLVM lipo, Python 3.10+ and the web client.

Install .NET SDK 11 and run `dotnet build -c Release`, `dotnet test tests/Relay.Tests -c Release` and `node --test tests/Browser/audio.test.mjs`. Install the wasm-tools workload for desktop packages. Run `python3 scripts/release.py linux-x64` on Linux or `python scripts/release.py win-x64` on Windows. Use the matching Android workload and `python3 scripts/release.py android` for mobile. See [build instructions](build.md), [test evidence](verification.md) and [notices](../THIRD_PARTY.md).
