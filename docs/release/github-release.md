# WinUI 打包与应用更新

正式版采用 USBDisplayHost 身份和 win-x64 通道，沿用 %LOCALAPPDATA%\UsbDisplayHost.Data。Beta 使用 USBDisplayHost.Beta、win-x64-beta 和独立的 UsbDisplayHost.Beta.Data 目录。切换通道前请退出占用副屏的客户端。

## 用户操作

从 [Releases](https://github.com/iamshen/USBDisplayHost/releases) 下载对应通道的 Setup。升级前保存编辑并退出应用。正式安装版从本仓库检查更新。Beta 需在打包时通过 -BetaUpdateRepository 指定独立仓库。源码构建和便携版不支持应用内更新。检查不会自动下载，下载不会自动安装。

## 构建和发布

- ./build.ps1 -Action Build 执行锁定还原与 Release 构建。
- ./build.ps1 -Action Publish 输出到 .artifacts/publish/win-x64/。
- ./build.ps1 -Action Package 在 .artifacts/installers/win-x64/对应版本/ 生成安装包、更新索引和 SHA256SUMS.txt。打包不会启动应用。Beta 另传 -BetaVersion 0.2.1-beta.1，输出通道改为 win-x64-beta。
- 主分支推送生成正式版安装包。核对 WinUI 工程版本和合并提交，准备 docs/release/v版本号.md 后推送相同版本的 vX.Y.Z 标签。工作流把文件上传到草稿后公开发布。禁止覆盖已有版本。

## 交付边界

当前发布链路没有代码签名证书，产物为未签名构建，SHA-256 仅确认完整性，不证明发布者身份。正式 V1 仍需签名、Windows 兼容性及更新故障场景验收；没有声明自动回滚。修复时先备份独立数据目录、明确退出应用，再使用同仓库可信的完整 Setup；旧版读取新配置的兼容性未验证。

实现依据：[Velopack GitHub 源](https://docs.velopack.io/integrating/update-sources)、[更新生命周期](https://docs.velopack.io/integrating/overview)。SDK 行为已按仓库锁定版本源码核对。
