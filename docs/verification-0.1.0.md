# 0.1.0 预览版验证记录

验证日期为 2026-12-21（亚洲上海）。目标是检查真实程序能否建立连接、传输可识别波形，以及发生中断时是否按预期恢复。以下数据来自开发机上的隔离环境。请勿将这些数字当作所有路由器、手机和声卡都能达到的延迟或质量保证。

## 构建与自动测试

解压后的源码在 .NET SDK 11.0.100 下完成 Release 构建，0 警告、0 错误。25 个 .NET 测试和 4 个 Node.js 测试全部通过，无跳过。使用 `dotnet test tests/Relay.Tests -c Release` 和 `node --test tests/Browser/audio.test.mjs` 可复现。

| Requirement | Evidence |
| --- | --- |
| 多设备双向连接与独立路径 | `MutualPairingAndTwoIndependentDuplexRoutes`、`RouteOverrideSurvivesReconnectWithoutChangingOtherHosts`、`SamePhysicalCaptureFansOutWithoutSharingBackpressure` |
| 授权边界与身份校验 | `PermissionIsScopedToTheSelectedInputAndOutput`、`RejectionAndWrongPinNeverOpenAudio`、`ForgetAllCancelsInProgressApprovalAndRevokesSavedRoutes`、`ExplicitDenialCancelsPendingPromptAndNeverRedials` |
| 断线、静音和暂停 | `ReconnectPinsExistingIdentityAndReleasesEndpoints`、`PauseSilencesAudioWithoutChangingUserMuteOrTearingDownTheRoute`、`TcpDuplexCarriesAudioAndManualDisconnectDoesNotRedial` |
| 寻址、发现和配置恢复 | `DiscoveryRespondsOnlyToValidProbeWhileSharing`、`TargetValidatesHostsAndPorts`、`InvalidProfilesNeverStartSharingAndIdentitySurvivesRestart` |
| UDP 数据完整性、端口映射与 TCP 回退 | `DatagramAuthenticationAllowsReorderingButRejectsTamperAndReplay`、`AuthenticatedProbeFindsTranslatedPortWithoutConsumingAudioSequences`、`MissingUdpReplyNegotiatesTcpAtBothEnds` |
| 采样缓冲、增益和编码 | `AudioRingWrapsAndPadsWithoutOverwritingUnreadFrames`、`GainSaturatesAndMutes`、`CodecRoundTripsPcmAndOpusWithLossConcealment` |
| 队列、乱序、时钟和硬件处理块 | `PlayoutReordersConcealsAndBoundsLatency`、`DecoderPrefetchWaitsForOutOfOrderDataWithoutReportingFalseLoss`、`ChangingBufferReprimesAndTrimsWithoutWaitingForClockDrift`、`LargeDeviceBurstDoesNotTriggerBacklogTrimOrSkipIdleSequences`、`AdaptiveQueueGrowsOnStarvationAndShrinksAfterStability`、`DriftTracksClockSkewWithoutCrossChannelLeakage` |
| 浏览器工作线程和音频渲染 | `StereoPlayoutReordersAndRejectsLateFrames`、`LargeBacklogResumesAtLiveEdge`、`MicrophonePacketsPreserveFiveMillisecondFramingAcrossRenderQuanta`、`WorkerWaitsForApprovalAndBoundsBackpressureOnBothTransports` |

## Linux NativeAOT 实测

脚本启动隔离的 PipeWire、WirePlumber 和 D-Bus 会话。两个独立身份通过本机套接字配对。测试程序向虚拟扬声器写入立体声 1 kHz 正弦，在另一端虚拟麦克风读取，并在本地额外监听播放节点。只有此本机测试入口使用自动批准，常规程序必须人工确认。

```sh
exe="$PWD/artifacts/native-linux/AudioRelaySharp"
bash scripts/test-pipewire.sh "$exe" 120
bash scripts/test-pipewire.sh "$exe" 180 --opus
bash scripts/test-pipewire.sh "$exe" 300 --opus
bash scripts/test-pipewire.sh "$exe" 60 --tcp
for frames in 128 512 1024 2048 4096; do
    ARS_QUANTUM="$frames" bash scripts/test-pipewire.sh "$exe" 12
done
```

| 协议 | 时长 | 首个有效音块 | 测得频率 | 采样时发送 / 收到 | 单核 CPU 用量 | 托管分配 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| PCM / UDP | 120 s | 22.10 ms | 1000.03 Hz | 24229 / 24229 | 6.0% | 1.39 KiB/s |
| Opus 160 / UDP | 180 s | 18.99 ms | 1000.06 Hz | 36232 / 36231 | 6.3% | 2.13 KiB/s |
| 解压版 Opus 160 / UDP | 300 s | 20.02 ms | 1000.03 Hz | 60229 / 60229 | 6.8% | 1.67 KiB/s |
| PCM / TCP | 60 s | 19.54 ms | 1000.07 Hz | 12229 / 12229 | 8.9% | 21.18 KiB/s |

四轮均未记录缺帧、迟到、主动丢弃、重新缓冲或 Gen 0 回收。计数在传输过程中分开读取，包含预热时的音频包。180 秒 Opus 测试结束时两端相差一包，不能据此断言全程零丢包。CPU 和托管分配包含两端、信号源、监听和录音逻辑，不包含图形界面和外部系统服务。首次出声从预热后开始喂入测试信号算起，不包含应用启动、发现、配对、声卡或空气传播。

| 强制处理块 | 检测首音 | 测得频率 | 缺帧 / 迟到 / 主动丢弃 |
| ---: | ---: | ---: | ---: |
| 128 | 19.49 ms | 999.92 Hz | 0 / 0 / 0 |
| 512 | 21.84 ms | 999.67 Hz | 0 / 0 / 0 |
| 1024 | 44.06 ms | 1000.25 Hz | 0 / 0 / 0 |
| 2048 | 43.85 ms | 1001.09 Hz | 0 / 0 / 0 |
| 4096 | 129.35 ms | 1002.19 Hz | 0 / 0 / 0 |

各档各运行 12 秒，单次首音会受回调相位影响。4096 帧在 48 kHz 下单个处理块已约 85 ms，此类设备不适合极低延迟监听。Wayland 使用嵌套 Niri，X11 通过 Xvfb 实际打开窗口。两个环境均显示中文界面。30 次回环地址发现探测均返回正确的测试端口，中位响应 0.150 ms，最大 0.389 ms，未包含网卡广播和界面刷新。

## 浏览器

从解压的 Linux 包启动 HTTPS 服务，使用无头 Chromium、开发测试证书例外、合成麦克风和隔离音频设备。浏览器端用 Web Audio 采样，主机端在虚拟麦克风读取 240000 帧。

| 路径 | 电脑送 1000 Hz 到浏览器 | 浏览器送 440 Hz 到电脑 |
| --- | ---: | ---: |
| WebRTC 数据通道 | 1000 Hz | 438.88 Hz |
| 禁用 WebRTC 后的 WSS | 1000 Hz | 439.48 Hz |

结果来自过零估算，测试中两个页面均未记录脚本错误。两种连接都经过主机确认。ZBar 和 ZXing 从桌面原始截图读出一致的 HTTPS 地址。使用非同源 Origin 的 WebSocket 握手收到 403。没有测试所有移动浏览器、证书策略或后台标签页。

## Android

- 构建 Android 8 起可安装、目标 API 37 的双架构 APK，含 arm64-v8a 和 x86_64 的 NativeAOT 共享库。以 Android Debug 开发测试证书签名，`apksigner` 的 v2 和 v3 验证及 `zipalign -c -P 16 -v 4` 通过。
- 在 Android 17 x86_64 模拟器安装启动。验证了局域网发现、配对码、经模拟器端口映射的 UDP 双向连接、通知栏暂停、继续和停止全部。停止后前台服务消失。手动将手机发送静音后中断并重新启动测试主机，客户端重新连上并保持静音。
- 模拟器每次设备处理 1088 个音频帧。调节预填充后的一轮超过 60 秒，缺帧、迟到、主动丢弃、重新缓冲和播放设备欠载均为 0。重新安装打包 APK 后另一次启动出现 1 次重新缓冲。启动表现会受设备时序和调度影响。
- 使用独立的测试播放应用、系统播放捕获授权和测试端口转发，Linux 接收端在 TCP 路径检测到约 1000.88 Hz 的音频，3402 个有效音块。模拟器禁用了真实音频设备，没有验证实体麦克风、扬声器、蓝牙、USB 数据线和厂商的后台策略。

## Windows

Windows x64 可执行文件由 .NET 11 NativeAOT、Windows SDK/CRT 导入库与 lld-link 在 Linux 上生成。解压版经 Wine 和隔离的音频服务，在指定测试设备播放并通过 WASAPI Loopback 回采。5 秒内 995 / 996 个音块有效，测得 998.99 Hz。另用专用测试身份在 Wine 查看了中文窗口和发现列表。Wine 对新建 ECDSA 证书支持不足，界面检查预置了测试用 PFX，未覆盖 Windows 首次启动身份生成和 Schannel 配对。

没有在 Windows 真机安装驱动或完成语音软件测试。VB-CABLE 基础 ZIP 的 SHA-256 与原厂下载一致。驱动的安装、系统信任和重启后路由需要在目标 Windows 环境确认。

## 正式发布前

建议验证真实 Windows 首次启动和配对、ARM64 手机的长时录放和来电切换、USB 共享网络、网络切换与休眠恢复、不同浏览器的麦克风权限及实际局域网双向延迟。维护者还需准备长期 Android 发布签名和 Windows 应用签名。此预览没有对 AudioRelay 每个版本或全部硬件进行逐项等效认证。
