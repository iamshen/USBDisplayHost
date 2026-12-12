# WinUI 打包与应用更新

唯一客户端为 UsbDisplayHost.WinUI。使用 Windows x64 自包含构建，安装身份为 USBDisplayHost.Beta，更新通道为 win-x64-beta。版本读取 src/UsbDisplayHost.WinUI/UsbDisplayHost.WinUI.csproj 中的 Version。已安装的历史正式版及其数据不会被自动替换。

## 用户操作

从 [Releases](https://github.com/iamshen/USBDisplayHost/releases) 选择匹配版本的 WinUI Beta Setup。安装或升级前保存编辑并退出应用。配置和日志保存在 %LOCALAPPDATA%\UsbDisplayHost.Beta.Data。

源码构建和便携版不支持应用内更新。安装版只有在打包时通过 -BetaUpdateRepository 指定独立更新仓库后才能检查该源。检查不自动下载，下载不自动安装。更新交接前关闭设备与发现句柄，交接期间跳过模式切换。

## 构建和发布

- ./build.ps1 -Action Build 执行锁定还原与 Release 构建。
- ./build.ps1 -Action Publish 输出到 .artifacts/publish/win-x64-beta/。
- ./build.ps1 -Action Package 生成安装包、更新索引和 SHA256SUMS.txt，位于 .artifacts/installers/win-x64-beta/对应版本/。打包不会启动应用。
- 主分支推送生成安装包。与工程版本完全一致的 0.x.y-beta.N 标签触发 GitHub 预发布，先上传到草稿，再公开。发布前核对版本和目标提交，禁止覆盖已有版本。

## 交付边界

当前发布链路没有代码签名证书，产物为未签名构建，SHA-256 仅确认完整性，不证明发布者身份。正式 V1 仍需签名、Windows 兼容性及更新故障场景验收；没有声明自动回滚。修复时先备份独立数据目录、明确退出应用，再使用同仓库可信的完整 Setup；旧版读取新配置的兼容性未验证。

实现依据：[Velopack GitHub 源](https://docs.velopack.io/integrating/update-sources)、[更新生命周期](https://docs.velopack.io/integrating/overview)。SDK 行为已按仓库锁定版本源码核对。
