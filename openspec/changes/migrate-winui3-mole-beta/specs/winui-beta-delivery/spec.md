# WinUI Beta 交付

## Purpose

提供独立的 WinUI 测试包与升级路径，保护已安装正式版的启动、恢复配置和更新能力，并为本地软件验证、净机安装和发布决策提供可核对的证据。

## ADDED Requirements

### Requirement: 唯一客户端入口

仓库 SHALL 仅包含 WinUI 3 客户端，默认构建、发布与打包统一使用该入口。离屏绘图库不提供独立窗口。

#### Scenario: 生成 Windows 客户端

- **WHEN** 使用默认脚本生成发布目录
- **THEN** 客户端入口为 UsbDisplayHost.WinUI.exe，包含 WinUI 资源索引和应用图标

### Requirement: 正式与 Beta 安装和数据隔离

Beta SHALL 使用独立安装身份、自启项、单实例标识、配置、素材、日志和更新缓存。兼容验证 SHALL 使用明确提供的旧数据副本。追踪 FR-14、FR-17，TC-24、TC-25、TC-33。

#### Scenario: 同时保留两套安装

- **WHEN** 在隔离 Windows 环境安装并分别启动正式版和 Beta
- **THEN** 两个窗口、托盘入口及用户数据按产品归属，Beta 的设置和卸载操作仅作用于 Beta

#### Scenario: 第二套程序打开已有占用的设备接口

- **WHEN** 一套程序持有设备接口，Beta 尝试连接该接口
- **THEN** Beta 显示占用状态和诊断编号，原有会话保持有效

### Requirement: 独立的 Beta 更新选择与交接

Beta SHALL 只选择同设备架构、同产品及通道并高于安装版本的 Beta 完整包。在线 Beta SHALL 使用独立的 GitHub Release 仓库，未指定仓库时通过完整安装包手动更新。正式客户端 SHALL 继续使用现有正式仓库，并选用同正式身份的稳定包。安装前 SHALL 校验包并完成保存和会话释放。追踪 FR-17，TC-34、TC-36～TC-38。

#### Scenario: 预发布和正式索引混合存在

- **WHEN** 更新源同时包含正式与 Beta 版本，或索引出现其他身份、通道或错误包名
- **THEN** 两种客户端仅选择各自兼容的升级，遇到无有效目标时保留当前版本；面向旧正式客户端的正式更新仍可发现

#### Scenario: 本地 Beta 未配置独立更新仓库

- **WHEN** 已安装的 Beta 在打包时未指定独立仓库，或配置指向正式仓库
- **THEN** 不请求正式仓库，更新页保留当前版本并提示使用完整安装包

#### Scenario: Beta 下载后重启安装

- **WHEN** 用户确认安装已验证的 Beta 完整包
- **THEN** 先处理未保存内容和资源释放，再启动更新器；新版本运行且核对实际版本后显示更新结果

### Requirement: Beta 产物与公开发布分开

Beta 构建 SHALL 产生包含运行库、应用资源及许可的自包含 x64 包和独立索引。开发分支上的打包 SHALL 仅生成构建产物。批准发布时 SHALL 标记为预发布并保持正式 Latest。追踪 FR-14、FR-17，TC-24、TC-36、TC-38。

#### Scenario: 构建并检查候选包

- **WHEN** 开发人员生成 Beta 安装包
- **THEN** 安装包及索引可用校验值核对，包含 WinUI 的编译资源和离屏渲染依赖，打包过程不执行应用入口
