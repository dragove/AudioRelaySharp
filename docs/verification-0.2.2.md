# 0.2.2 渲染器验证记录

2026-12-21 在 Linux x64 开发机检查。本次更新让原生客户端在启动时优先使用 Vulkan。音频协议、默认音质、缓冲档位和浏览器图形后端保持不变。往期记录包括 [0.2.1 主题](verification-0.2.1.md)、[0.2.0 音频与性能](verification-0.2.0.md)和 [0.1.0 基础功能](verification-0.1.0.md)。

## 自动化测试

.NET SDK 11.0.100 构建通过。50 项 .NET 测试和 16 项浏览器音频及设置测试通过。设置 `AWAUI_RENDERER=software` 后单独重跑 7 项渲染器测试，全部通过。运行方式见[构建说明](build.md)，本地日志和截图放在 `artifacts/verification/0.2.2/`。

| 检查内容 | 对应测试 |
| --- | --- |
| 默认优先 Vulkan，保留手动设置 | `VulkanIsTheDefaultAndNoDriverIsProbedUntilThereIsAWindow`、`ManualRendererOverridesDoNotProbeVulkan` |
| 无可用窗口或加载器时只回退一次，保留平台 GPU，其他异常继续抛出 | `NoPresentationSurfaceFallsBackOnceAndReportsTheActiveBackend`、`MissingLoaderUsesPlatformButAnApplicationErrorIsNotHidden` |
| Android 等待有效窗口，旋转、切换窗口或恢复后重新绑定并完整重绘 | `AndroidWaitsForWindowAndRecreatesOnlyTheTargetOnRotationAndResume` |
| 空白样本判定、目标与设备释放顺序、缓存预算及事件转发 | `OnlyUniformBlackWhiteOrTransparentSamplesAreBlank`、`RejectedSurfaceSwitchesOnNextPaintAndPreservesCacheBudgetAndEvents` |

## 原生客户端实测

| 平台和条件 | 观察结果 |
| --- | --- |
| Linux，原生 Wayland，Gamescope 无头合成器 | AMD Radeon RX 9070 XT 和 Intel Graphics (ARL) 分别初始化 Vulkan。Wayland 协议记录中可见 Mesa Vulkan 队列持续提交缓冲区，合成器持续释放缓冲区。 |
| Linux，X11 窗口接入 XWayland | 两块显卡均显示 `GPU (Vulkan)`。打开设置，滚动页面，缩小再恢复窗口，确认内容和渲染器名称。 |
| Linux，缺少可用 Vulkan 驱动，或使用无匹配 Vulkan 设备的 Xvfb 显示器 | 自动使用 `GPU (OpenGL ES)`。手动指定 `gles`、`software` 和 `--software` 的结果与预期一致。 |
| Windows x64，Wine 独立前缀与临时身份文件 | 默认显示 `GPU (Vulkan)`。禁用 Vulkan 驱动后自动使用 `GPU (Direct3D 11)`。手动指定 `d3d11` 和 `--software` 也已验证。 |
| Android 37.1 x86_64 模拟器，宿主显卡加速 | 模拟器偶尔报告 Vulkan 提交成功但显示整屏白色。连续四轮冷启动和后台恢复中，三轮保留 Vulkan，一轮自动采用软件绘制。四轮均能操作设置页。另在 Vulkan 和软件路径分别检查连续横竖屏切换，恢复竖屏后可正常绘制整页。 |

这些测试核对启动、窗口呈现和回退行为，未测量显示器端的帧率或输入延迟。Windows 实机、Android 实体机和其他显卡驱动仍需验证。浏览器继续通过原有 WebAssembly AOT 客户端绘制。

## 音频回归

Linux NativeAOT 构建使用独立的 PipeWire、虚拟声卡和本机回环运行 30 秒。采用默认 Opus 128 kbps、UDP、48 kHz、5 ms 帧和 10 ms 播放缓冲。发送和接收各 6229 包，缺包、迟到、播放中重新缓冲和播放读取不足均为 0。该命令单独运行音频链路，没有同时绘制窗口，也不反映物理麦克风或无线网络延迟。
