# USB Display

Windows x64 USB 副屏客户端，内置 28 款横竖屏主题，支持实时监测、自由排版和本地视频循环播放。

[下载 v0.2.2 正式版](https://github.com/iamshen/USBDisplayHost/releases/download/v0.2.2/USBDisplayHost-win-x64-Setup.exe) · [更新记录](https://github.com/iamshen/USBDisplayHost/releases) · [反馈问题](https://github.com/iamshen/USBDisplayHost/issues)

![动态主题库，横屏下的九款动态壁纸](docs/images/studio-motion.png)

## 使用

- **连接副屏**　接入 USB，单台设备自动连接，多台设备点选连接。
- **更换主题**　在「主题」中选择横屏或竖屏，打开主题后点「应用」。
- **循环播放**　在「主题 → 动态 → 导入视频」中选择片段，最长 60 秒，静音播放，支持 1～5 帧/秒。
- **编辑布局**　添加时间、日期、图片或监测数据，拖动调整位置，点「保存副本」存入「我的主题」。

![主题编辑器，调整时钟图层的位置、字号与颜色](docs/images/studio-editor.png)

![竖屏主题库](docs/images/studio-portrait.png)

## 从源码运行

安装 [global.json](global.json) 指定的 .NET SDK、Git 和 Go（1.27.3 或允许自动获取该工具链）。首次构建 WinUI 会下载固定版本的 [Cove](https://github.com/murongg/cove/tree/b6899130750c553d02b74e67cd14a56b7bc8564e) 及其 Go 模块，编译随应用分发的 AgentQuota.exe。使用应用无需安装 Go 或 Cove。在 Windows PowerShell 中执行以下命令。

```powershell
./build.ps1 -Action Build
dotnet run --project src/UsbDisplayHost.WinUI
```

[打包与升级](docs/release/github-release.md) · [数据接入](docs/08_组件数据契约.md) · [配置恢复](docs/07_配置与自动恢复.md)
