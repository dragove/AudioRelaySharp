# 0.2.0 预览版验证记录

2026-12-21 在 Linux x64 开发机完成。原生音频通过隔离的 PipeWire、WirePlumber、虚拟设备和本机网络回环测试。网页测试使用 Chromium，移动端使用 Android 模拟器，Windows 测试使用 Wine。文中的时间是这台主机上特定条件下的观测值。真实声卡、扬声器、麦克风、路由器和蓝牙的延迟仍需实测。[上一版记录](verification-0.1.0.md)单独保留。

## 自动化验证

.NET SDK 11.0.100，40 项 .NET 测试和 15 项 Node.js 测试通过，无跳过。运行方式见[构建说明](build.md)。本地测试日志和截图保存在 `artifacts/verification/0.2.0/`，不随源码包发布。

| Requirement | Evidence |
| --- | --- |
| 默认 128 kbps、低缓冲、旧设置与协议兼容 | `NewProfilesDefaultTo128AndLowBufferInBothDirections`、`OldProfileAndWireNumbersRetainTheirMeaning`、`WebPreferencesSurviveReconnectAndHandleMissingStorage` |
| 双向的音质选择、各接收端的独立缓冲、设备覆盖 | `InitiatorChoosesDuplexQualityButReceiversOwnTheirBuffers`、`RouteOverrideSurvivesReconnectWithoutChangingOtherHosts`、`ControlsTrackLiveDirectionAndLocalOwnershipIncludingMixedSessions` |
| 九档 Opus 与 PCM 的实际编解码 | `SpeechAndMusicTiersProduceDistinctDecodablePayloadRates`、`SpeechGroupsFourDeviceBlocksPerPacketOverUdp`、`WasmOpusPreservesThePacketClockAndDecodesEveryBitrate` |
| 自动、电影游戏、普通、听音乐和自定义，播放中切换 | `PresetsAndCustomChoicesPrimeTheRequestedNumberOfPackets`、`AllCustomAndPresetQueuesRespectTheirPreroll`、`ChangingBufferReprimesTrimsAndReturnsToAutoWithoutResettingThePort` |
| 成批到包、声卡块长变化、时钟偏差 | `AlternatingCallbackSizesKeepTheirLargerFloorAndRecoverAfterStarvation`、`RepeatedLargeCaptureBatchesPlayContinuouslyAndTheFloorExpires`、`DriftTracksClockSkewWithoutCrossChannelLeakage` |
| Android 写入余量与计数回绕 | `AndroidWaitsOnlyWhenThePlaybackHeadLeavesRoomForAnotherWrite` |
| 浏览器麦克风分帧和授权前的传输边界 | `MicrophonePacketsPreserveFiveMillisecondFramingAcrossRenderQuanta`、`WorkerWaitsForApprovalAndBoundsBackpressureOnBothTransports` |
| 配对、断线重连、共享输入和 UDP 回退 | `PermissionIsScopedToTheSelectedInputAndOutput`、`ReconnectPinsExistingIdentityAndReleasesEndpoints`、`SamePhysicalCaptureFansOutWithoutSharingBackpressure`、`MissingUdpReplyNegotiatesTcpAtBothEnds` |

## Linux NativeAOT 音频回环

用 48 kHz、1 kHz 正弦测试音驱动虚拟设备，记录预热后第一次读到信号的时间、连续低电平时间、丢包和播放读取不足。测试覆盖编码、网络、解码、缓冲和软件设备。首个信号到达时间与稳态声学延迟是两种指标。

| 测试 | 条件 | 结果 |
| --- | --- | --- |
| 音质和协议，11 轮 | UDP 的 9 个 Opus 档和 PCM，另测 TCP 128 kbps，每轮 15 秒 | 均无缺包、迟到、跳帧或播放期重新缓冲。常规档首个信号为 14.88–20.33 ms。10 kbps 语音每包 20 ms，实际目标 40 ms，首个信号为 50.55 ms。 |
| 缓冲，6 轮 | 自动及 5、10、25、100、200 ms，每轮 14 秒 | 播放期间均无重新缓冲或读取不足。5 ms 在预热阶段重新缓冲 1 次。 |
| 设备回调，14 轮 | 128、256、512、1,024、1,088、2,048、4,096 帧分别测 10 与 128 kbps，每轮 12 秒 | 持续播放期间均无缺包、跳帧、重新缓冲或读取不足。4,096 帧一次交付约 85 ms，128 kbps 实际目标升至 95 ms，10 kbps 升至 120 ms。 |

默认 Opus 128 kbps、电影游戏 10 ms，在 128 帧的虚拟设备上另跑两次 5 分钟。CPU 统计包含收发两端、测试信号发生器与录制器，按单核容量计算。

| 场景 | 发送 / 接收包数 | 首个信号 | 重新缓冲 / 读取不足 | 最长连续低电平 | CPU | 第 0 代 GC |
| --- | --- | --- | --- | --- | --- | --- |
| 较轻负载 | 60,229 / 60,229 | 13.67 ms | 0 / 0 | 0.02 ms | 5.5% | 0 |
| 并行编译和多平台测试 | 60,231 / 60,231 | 16.85 ms | 1 / 1 | 2.12 ms | 3.8% | 0 |

两轮均没有网络缺包、迟到或跳帧。即使网络没有丢包，解码和设备写入也有调度期限。开发中把缓冲压到 5 ms 并并行施加负载时，曾测得约 12 ms 的低电平间隔。默认从 10 ms 起步，有明显卡顿时建议试用自动或普通模式。

## 浏览器

- 在 Chromium 中使用真实 WebRTC DataChannel，另行强制走 WSS。两条路径各测 10 档双向、128 kbps 单独收听和单独回传，共 24 组。测试使用合成麦克风和虚拟声卡，确认连接状态和非零音频电平。
- 对发布构建的桌面程序及其内置网页直接操作，完成电脑端确认。WebRTC 下把低缓冲从 10 ms 调至自定义 95 ms，重载保留。WSS 下改为 450 kbps，重新打开后保留。两次桌面接收统计分别为 5,094 和 5,017 包，均无缺帧、迟到、丢弃或重新缓冲。
- 对 2,048 和 4,096 帧的成批回调额外记录浏览器音频线程的诊断计数，两种传输均无播放耗尽、缺包或积压裁剪。2,048 帧约同时产生 8–9 个常规包，修复了把单次新提交的包误当作旧积压而丢弃的问题。诊断计数仅用于测试构建。
- 覆盖中文、英文、窄屏、连接中音质锁定、只发送麦克风时隐藏本地播放参数。查看[音质](images/quality.png)、[播放缓冲](images/buffers.png)和[自定义](images/custom.png)。

## 桌面与 Android

- **Linux** 在 Xvfb 与 Niri 下，分别验证强制 X11、强制 Wayland、纯 Wayland 环境的自动选择，以及无服务端窗口装饰且有 `DISPLAY` 时的自动回退。原生 Wayland 路径使用 libwayland-client，X11 使用 libX11。没有使用 GTK 窗口。可在设置页底部核对后端。检查 390 × 520 窗口的滚动、滑条、底部导航与悬停状态。
- **动画** 用启用绘制统计的桌面测试构建采样。稳定后的约两秒内，X11 为 60.0 fps，Wayland 为 59.5 fps，单帧 UI 耗时分别为 0.99 和 1.04 ms。Android 通过 SurfaceFlinger 取最终 APK 的连续 64 帧，有效间隔均值 16.66 ms，95 分位 17.47 ms，约 60.03 fps。采样窗口较短，尚未验证 90、120 或 144 Hz 真机。
- **Android** 在 x86_64 的 API 37 系列模拟器测试启动、转屏、前后台切换、保存路由和双向连接。排查到模拟器原生窗口软件渲染长时间阻塞的问题。模拟器改用可复用 Bitmap 后，测试构建持续运行约 15 分钟，累计绘制 49,452 帧，期间未再观测到应用无响应。实体设备保留原有 GPU 路径。
- **Android 音频** 在 1,088 帧写入块、3,264 帧设备缓冲下，根据播放位置增加有上限的等待。最终 APK 默认 128 kbps、电影游戏 10 ms，设备实际目标为 30 ms。连续双向连接超过 2 分钟，模拟器端缺帧、迟到、丢弃、重新缓冲、播放欠载和传输错误均为 0。电脑收到 25,987 个回传包时未报告缺包。模拟器关闭了真实麦克风输入，回传为静音，此项验证连接与调度。APK 包含 ARM64 和 x86_64 两种 NativeAOT 库，测试签名与 0.1.0 相同。
- **Windows** 从 Linux 交叉生成 x64 NativeAOT 可执行文件，在 Wine 下运行 WASAPI Loopback 测试，990 个块中 989 个检测到信号，测得 998.99 Hz。Wine 的证书加载存在差异，界面检查使用了临时测试证书。未在 Windows 真机上验证首次证书生成、安装虚拟线、签名或长期运行。预览版 EXE 未签名。

## 复查与适用范围

按[构建和校验说明](build.md)可运行测试、复核包内容与 SHA-256。桌面包内的 Web 文件应和单独 Web 包一致，且与当前浏览器静态资源逐字节匹配。独立的网页压缩包用于更新配套桌面服务器中的 Web 目录。

这次没有覆盖 Safari、Firefox、实体 Windows 和 Android 设备、全部厂商后台策略、真实无线拥塞和声学往返延迟。浏览器回调大小、系统输出和蓝牙链路会额外影响听感。排查时可同时记录音质、缓冲预设、实际目标、播放设备欠载和网络缺帧，便于判断应调整哪一环。
