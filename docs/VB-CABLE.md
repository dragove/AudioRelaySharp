# Windows 虚拟音频线

**VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 开发，采用 Donationware 模式。欢迎通过[原厂许可与捐赠页面](https://vb-audio.com/Services/licensing.htm)支持作者。**

VB-CABLE is donationware by VB-Audio, available at [www.vb-cable.com](https://www.vb-cable.com/). All contributions are welcome. Please [donate or buy a license](https://vb-audio.com/Services/licensing.htm) if you find it useful.

AudioRelaySharp 自身采用 MIT 许可证。VB-CABLE 是独立的可选组件，适用原厂许可。请在部署前了解[原厂分发条件](https://vb-audio.com/Services/licensing.htm)。公司、机构等环境中，若最终用户无法独立识别或支持 VB-CABLE，分发者须购买相应数量的许可。A+B 和 C+D 等附加产品不包含在内。

## 用手机做 Windows 麦克风

1. 已有虚拟音频线可直接使用。只把电脑声音传给手机时，不用装驱动。
2. 如需 VB-CABLE，打开「音频路由」中的「配置 Windows 虚拟音频线」。含原厂包的版本会打开随附 ZIP，其他版本打开[原厂下载页](https://vb-audio.com/Cable/)。
3. 自行解压到独立文件夹，核对原厂数字签名和系统架构。按 [VB-Audio 的安装说明](https://vb-audio.com/Cable/)以管理员身份运行对应的驱动安装程序并重启。AudioRelaySharp 的安装器只安装应用，不会提权安装或改动驱动。
4. 在电脑「其他设备连接我」中，把「接收对方的音频到」设为 **CABLE Input**。在会议、录音或语音应用中选 **CABLE Output** 作为麦克风。
5. 手机连接电脑时选择「默认麦克风」。只用麦克风时把手机接收端设为「关闭」。要同时听电脑声音，在电脑上选「系统播放声音」，手机选「默认扬声器」，建议佩戴耳机。

## 只转发指定程序

将该程序的播放设备改为 **CABLE Input**，电脑采集源选 **监听 · CABLE Input** 或 **CABLE Output**。其他程序保留原来的播放设备。不要让同一音频线同时接收远端麦克风又作为回传给对方的播放源，以免回声。需要多个独立端点时使用不同的现有虚拟线。

## 附带文件

标准 Windows 包中是[未经改动的 VB-CABLE 基础包](https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip)。打包时校验 SHA-256，文件名为 `VBCABLE_Driver_Pack46.zip`。

```text
bc44e8974191a5a2427d6c979e2dab08dbb09925f3f435dfa2f0ba3e45b6eb90
```

使用 `scripts/release.py win-x64 --no-vbcable` 可生成不含该包的版本。
