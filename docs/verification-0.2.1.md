# 0.2.1 主题更新验证记录

2026-12-21 在 Linux x64 开发机检查。此次更新给桌面、Android 和浏览器增加六套主题，保留原有明暗偏好。音频协议、编码器、默认码率与缓冲档位沿用 0.2.0。历次测试可查看 [0.2.0 音频与性能测试](verification-0.2.0.md) 和 [0.1.0 基础功能测试](verification-0.1.0.md)。

## 自动化测试

.NET SDK 11.0.100 的 43 项测试和 Node.js 的 16 项测试通过。运行方式见[构建说明](build.md)。本地验证日志、实录和截图放在 `artifacts/verification/0.2.1/`。

| Requirement | Evidence |
| --- | --- |
| 旧配置与六个颜色选项可以往返保存，保留明暗、音质、音量、缓冲和设备身份 | `ThemesRoundTripWithoutChangingOlderAudioPreferences` |
| 空值和未知名称回退到薄荷青 | `UnrecognizedThemesUseTheBuiltInDefault` |
| 深浅两种模式下，主题强调文字与选中底色、页面背景的对比度达到 4.5:1，辅助色与页面背景同样达标 | `ThemeTextKeepsContrastInBothModes` |
| 浏览器重载保留外观，存储不可用或格式错误时仍可换色，音质设置互不干扰 | `AppearanceSurvivesReloadAndFallsBackWhenStorageIsInvalidOrBlocked` |

## 界面实测

- **桌面** 在隔离的 X11 虚拟显示器上运行 Linux NativeAOT 构建，切换六个颜色与深浅模式，检查控件、导航、标志、波形、雷达和选择标记。以 60 fps 录制切换过程，录制帧率仅表示视频采样率。额外检查 390 × 520、701 × 563、770 × 615 和 1100 × 744 的布局及中英文文案。打开「减少动态效果」后，换色后短间隔截图与稳定截图逐像素相同。
- **Android** 使用 API 37 系列 x86_64 模拟器，从 0.2.0 覆盖安装。之前选用的浅色模式保留，默认颜色为薄荷青。测试重启、横竖屏切换与连续换色。横屏下色卡单行排列，竖屏恢复两行。确认浅色模式的状态栏图标使用深色，反向切换后恢复。
- **浏览器** 用 Chromium 运行 WebAssembly AOT 版，测试语言、明暗、颜色、减少动态效果和页面重载。检查 320 像素宽、常规手机和 780 × 360 横屏时的两列、三列及六列布局。核对字体子集包含新增中文词条。
- **适用范围** 本次未用实体手机、Windows 真机、Safari 或 Firefox 复测主题。Android 模拟器使用软件渲染，实体机默认使用 GPU。窗口管理器、系统对动态效果的限制和高刷新率显示器都会影响实际观感。

[查看设置页](images/themes.png) · [查看配色与绘制说明](architecture.md#主题与动效)
