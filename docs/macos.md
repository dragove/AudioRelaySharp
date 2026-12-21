# macOS 预览版

支持 macOS 15 及以上的 Apple Silicon 和 Intel Mac。打开 `osx-universal.dmg`，将 `AudioRelaySharp.app` 拖到 `Applications`，然后推出磁盘映像。也可以解压 `osx-universal.zip`，保留完整的 `AudioRelaySharp.app`。界面使用 AwAUI 的 AppKit 和 Metal 后端。程序和网页都在包内，无需安装 .NET。

**自动构建使用 ad-hoc 签名，尚未用 Developer ID 签名或经过 Apple 公证。** 下载后的应用可能被 Gatekeeper 拦截。工作流在 macOS 上挂载 DMG，验证签名和双架构，再运行本地音频回环。这些检查不能替代对发布者身份、真实麦克风和系统授权的验证。请保留系统安全设置，必要时从可信源码在 Mac 上自行构建。

## 先试哪条音频路径

| 需要的功能 | 在 Mac 上设置 | 在另一端设置 |
| --- | --- | --- |
| 收听电脑或手机 | 连接对方，在「接收音频到」选择默认扬声器或耳机 | 将发送源设为系统声音或麦克风，开启共享 |
| 共享 Mac 播放声音 | 在「其他设备连接我」选择「系统播放声音」，开启共享 | 发现 Mac 或输入 IPv4 地址，核对配对码 |
| 共享 Mac 麦克风 | 选择「默认麦克风」或指定的音频输入设备 | 打开接收，优先使用耳机以免声学反馈 |
| 手机当会议麦克风 | 另行安装 [BlackHole 2ch](https://github.com/ExistentialAudio/BlackHole)，刷新设备，将接收端和会议软件的输入都设为 BlackHole 2ch。保持系统输出为耳机或扬声器 | 发送手机麦克风，若只用麦克风就关闭接收 |
| 浏览器 | 用「浏览器连接」启用网页，核对地址和指纹 | 从同一局域网访问。当前包不附带 libdatachannel，预期使用 WSS |

Mac 的系统声音走私有 Core Audio Tap，混合其他进程的播放，排除 AudioRelaySharp 自己的回放，保留本地声音。无需安装虚拟声卡。应用没有附带或自动安装 BlackHole。设备选择按 UID 保存，指定设备不可用时请刷新并重新选择。改动路由后请重新连接。

## 首次授权

在「系统设置 → 隐私与安全性」按实际用途检查权限。不同系统版本的名称可能略有不同。

- **本地网络**用于发现、连接和局域网网页。网络受限时可先核对权限与防火墙，再尝试手动输入地址。
- **屏幕与系统音频录制**用于系统播放声音。应用只请求系统音频。首次实际启动采集时可能弹窗。系统拒绝授权和没有播放内容时都可能得到静音。检查权限后重新打开应用，再用其他应用播放普通音频。
- **麦克风**用于选中的音频输入。单纯接收播放、枚举设备或分享系统声音无需麦克风权限。

配对和音频偏好通常保存在 `~/Library/Application Support/AudioRelaySharp`。不要分享身份文件。网页资源位于 `Contents/Resources/Web`，替换包内文件后需要重新签名。

## 在 Mac 上检查构建

启动后先检查左上角系统红黄绿按钮与应用标志之间的留白，拖动顶栏空白区域移动窗口。切换全屏、退回普通窗口、调整到最小尺寸和切换明暗时，检查按钮位置、焦点和导航是否正常。双击顶栏应遵循系统偏好。

安装 Xcode 命令行工具、.NET 11 SDK、Python 3.10+，在仓库根目录运行以下命令。也可以使用 [Linux 交叉打包](build.md)生成的预览包进行静态检查。

```sh
dotnet workload install wasm-tools
python3 scripts/release.py osx-universal --installers
python3 scripts/check-release.py
```

进入解压目录，运行下列检查。前两条检查文件和签名，后两条执行受信任的本机程序。`--check-local` 创建临时身份，只在回环接口完成配对和合成音频传输，检查 AUHAL 加载和设备枚举，不开启麦克风或扬声器。

```sh
app=AudioRelaySharp.app
lipo -archs "$app/Contents/MacOS/AudioRelaySharp"
codesign --verify --deep --strict --verbose=2 "$app"
"$app/Contents/MacOS/AudioRelaySharp" --devices
"$app/Contents/MacOS/AudioRelaySharp" --check-local
```

建议记录系统版本、CPU、设备采样率和应用内渲染器。真机验收时依次测试播放、麦克风、系统声音和双向通话。确认共享静音超过一分钟后可以恢复、切换输出后有明确反馈，并检查睡眠唤醒、耳机拔插、浏览器扫码和菜单栏退出。遇到图形异常可以用 `--software` 对照。请勿在诊断记录中附带私钥、配对码或真实录音。

## 公开分发

在有本地签名身份的 Mac 上，打包命令可以加 `--mac-identity "Developer ID Application: …"`，使用加固运行时和安全时间戳。脚本不会自动提交公证。公开发布还应完成 [Apple 公证流程](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)，装订票据后重新压缩并更新校验值。在另一台 Mac 上验证带下载隔离标记的安装和首次启动。Apple 芯片和 Intel 的运行测试需要分别记录。
