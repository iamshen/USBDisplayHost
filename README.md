# USB Display

Windows USB 显示屏上位机。编辑和预览主题、显示实时监测数据，并管理设备设置。

[历史正式版](https://github.com/iamshen/USBDisplayHost/releases/latest) · [Beta 7 下载](https://github.com/iamshen/USBDisplayHost/releases/tag/0.2.0-beta.7) · [反馈问题](https://github.com/iamshen/USBDisplayHost/issues)

## 构建与运行

唯一客户端为 WinUI 3。使用 global.json 指定的 .NET SDK，在仓库根目录运行 ./build.ps1 -Action Build，通过 dotnet run --project src/UsbDisplayHost.WinUI 启动。无设备调试时在命令末尾加 -- --ui-only。

发布与打包使用 ./build.ps1 -Action Publish 或 ./build.ps1 -Action Package，详见 [交付说明](docs/release/github-release.md)。

![WinUI 3 Beta 深蓝外观的薄暮山湖主题编辑器](docs/images/winui-beta-theme-editor.jpg)
