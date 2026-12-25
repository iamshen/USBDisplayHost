# 项目交接要点

## 信息主题采集与渲染

- 工作概览的主题绑定和自动启用授权分开保存。退出释放采集器时不要删除授权，只有用户停用才移除。验证自动恢复须正常退出后重新启动，直接检查屏幕页读数和 USB 帧，先打开主题编辑器会干扰验证。

- 豆包工作轨迹只用于判断近期工具活动。窗口标题会随选中对话变化，不能直接用于所有任务。按 .sessions 目录编号匹配聊天 IndexedDB 的会话 name 字段。用同一选中会话比对标题是否相等，再回放缺失、已结束和过期事件。索引格式与压缩会变化，无法识别时保留短编号。

- GPU 显存容量读取 Win32_VideoController.AdapterRAM 时，虚拟显示适配器可能返回 DBNull。先排除空容量，不能确定总量时显示专用用量。通过 Windows 性能计数器和实际画面复核 GPU、显存均有读数。
- Codex 在 Windows 上持续写入的 rollout 文件，修改时间可能落后于事件时间。多会话动态先查 threads.updated_at，再核对事件时间与结束事件。WorkBuddy 5.13 实测执行时为 working，完成后变为 completed。执行期间 last_activity_at 可能不更新，长任务需核对近期事件。active 包含旧会话，不能直接视作执行中。验证时对照状态和时间，避免记录标题与正文。

- 旋转后的工作概览必须按 SceneCanvas.FromPanel 选择布局和字号。原生 600 × 1600 面板横放时，RenderRequest 仍是 600 × 1600，直接判断宽高会导致编辑预览与发送帧字号不同。核对屏幕页主机画面与主题预览的两栏间距、额度行高和重置时间。

- Open-Meteo 地名搜索对“深圳市、广州市、北京市”实测返回空结果，去掉末尾的“市”后均可查到。只规范化搜索词，保留原绑定键。验证同时覆盖城市未命中、服务端 503 后自动恢复和同一城市手动刷新，避免只验证首次成功。

- Cove 的查询器位于 Go 的 internal/agent，直接在仓库外编译入口会被 Go 拒绝。tools/AgentQuota/build.ps1 将入口复制到固定提交的独立检出目录，在该模块内编译。更新版本时核对 quotaReader 的来源清单、许可证及 WinUI 输出目录的 AgentQuota.exe，编译通过不代表登录查询可用。

- 本机普通权限读 root/wmi 的 MSAcpi_ThermalZoneTemperature 被拒，改用 root/cimv2 的 Win32_PerfFormattedData_Counters_ThermalZoneInformation.HighPrecisionTemperature，按 0.1 K 换算后与系统计数器核对。读数只代表系统温区，不能当作 CPU 或副屏温度。直接动态访问 zone.HighPrecisionTemperature 首次成功、后续报 COM 0x80004005，改用 zone.Properties_.Item("HighPrecisionTemperature").Value 按名称读取。核对时覆盖至少两个 10 秒刷新周期。
- 视频趋势至少需要两个未过期的连续采样。核对横屏实际离屏帧底部，主值字号过大时，采样有效但剩余高度不足会跳过画线。主题库示例和 JPEG 编码成功都不能证明趋势可见。

## 工作室配置兼容

- 新配置使用独立的 `*.studio.json`，只改写入路径会让素材清理误判引用。调整版本或文件名时，同时核对 AtomicJsonStorage 的主文件、临时文件与备份选择，ConfigurationCodec 的版本判断，以及 AssetReferenceScanner 对新旧文件和备份的识别。

## WinUI 3 构建

- 本机 WinUI Beta 7 锁屏验收（2026-12-12）：用 WTSInfoEx 的 SessionFlags 在操作前后核对当前会话（0 锁定、1 解锁），跨解锁的步骤重新验证。UIA 可选页、连接 F101、双向切换模式。PrintWindow 返回成功仍可能得到无效小图，须核对窗口尺寸、实际图像和页面状态。锁屏启动的 Beta 7 已取得设备页与诊断页有效截图，USB 发送以当前会话日志为准。

- `global.json` 禁止 SDK 前滚。本机只有 10.0.403 时，可从 Microsoft 下载并校验 10.0.401 Windows x64 便携包，解压到独立目录，把该目录临时加入本次构建的 PATH。先在仓库目录核对 `dotnet --version`，再运行 `./build.ps1 -Action Build`。
- WinUI 非 MSIX 自包含需分别设置 `SelfContained` 和 `WindowsAppSDKSelfContained`。构建后可用输出目录的 `coreclr.dll` 和 `Microsoft.UI.Xaml.dll` 核对依赖是否随应用输出。安装、更新和净机运行分别验证。

- 唯一启动入口为 UsbDisplayHost.WinUI.exe。WinUI 默认收集工程内的图标，迁入 Assets 后用 Content Update 设置复制属性，重复 Include 会触发 PRI277。构建并核对发布目录中的应用 PRI 和 Assets/Branding/app.ico。

## WinUI Beta 打包与离屏编码

- 长时间运行后若 DeviceJpegDecode 报 Win32 错误 8，先看堆栈是否停在 Dispatcher 构造。逐帧新建 STA 会反复分配 WPF 窗口资源。复用专用解码线程并保留完整像素校验。恢复首帧失败后，状态采样和亮度操作也要允许空闲通道接收首次应用。复查时对照同一进程的 ApplyContentCompleted、连续 UsbFrameCompleted 和错误日志。

- WinUI 非 MSIX 自包含编译会生成应用 PRI，发布输出可能遗漏。用 `IncludeWinUiResourceIndex` 显式加入发布清单。用 MakePri dump 核对 App、主窗口、五页 XBF，再检查完整 nupkg 中有 `lib/app/UsbDisplayHost.WinUI.pri`。
- WIC 写 JPEG 时可能吞掉写入预算异常并留下零字节。编码器返回后检查输出长度，再决定成功、降质重试或报告超出预算。用 1 字节预算及正常预览覆盖两类结果。
- WinUI `ComboBox.SelectedValue` 绑定托管枚举可能让默认值或撤销后的值显示为空。用选项对象同步选中项和枚举值。在实际窗口核对图片适配「完整显示」和设备设置「0°」。
- Beta 的入口版本独立于 Windows 适配程序集。用宿主 InformationalVersion 初始化诊断，ZIP 摘要沿用日志记录的版本。核对应用设置、日志和 ZIP 的 Beta 后缀。
- 本机验收用 Velopack `Setup.exe --installto` 指向专用测试目录并使用本地完整包索引。已验证 Beta 1 到 2 的应用内确认、Beta 2 到 3 的更新服务交接及重启，以及 Beta 3 卸载移除独立自启和保留测试配置。验证正式配置 SHA-256 和正式安装版本；测试通过后归档独立 Beta 数据。未配置在线源时，用新 Setup 对同一测试目录覆盖升级。Beta 3 到 4 已实测版本切换、原生窗口、运行库和原偏好校验值，卸载后再核对正式安装清单和偏好校验值。

- 深色验收在默认 1024×768 客体发现主题首屏的模板名被滚动视口截断。预览高度应先给预览标题和完整一行模板留空间。Beta 5 在同环境复拍确认三模板名称完整，并用键盘焦点复核堆叠布局下的属性与更新设置。

## WinUI Figma 工作区

- 设备恢复配置可能在主题编辑器打开时替换 `EditorContent`。页面需同步元素属性、选中状态与预览，并清除旧主题的撤销和保存目标。回归时用不同主题的两个设备会话，切换后修改一个属性，确认更改以新设备主题为基准；同一页面的普通编辑仍应保留撤销。
- 维护 WinUI 时从最新 `main` 创建特性分支，Beta 发布入口见 [README](README.md)。原始设计查阅 [五页工作区](https://www.figma.com/design/WsB55xFyTYMa1oFtPkzFru?node-id=1-773)、[主题编辑画板](https://www.figma.com/design/WsB55xFyTYMa1oFtPkzFru?node-id=1-910) 和 [Design Tokens](https://www.figma.com/design/WsB55xFyTYMa1oFtPkzFru?node-id=1-2652)。核对当前实现时，窗口配色和控件资源见 [WinUI Resources](src/UsbDisplayHost.WinUI/Resources/)，设备插图和八款预设缩略图见 [Workspace 素材](src/UsbDisplayHost.WinUI/Assets/Workspace/)。
- WinUI 构建使用 `./build.ps1 -Action Build`。历史窗口及交互记录见 [Figma 工作区验收](openspec/changes/archive/2026-11-17-redesign-winui3-figma-workspace/acceptance.md)；真实 USB 和独立 Beta 在线更新仍由 [迁移任务 6.3、6.4](openspec/changes/migrate-winui3-mole-beta/tasks.md) 追踪。
- WinUI 的 `ContentDialog` 在弹出层可能采用系统浅色，即使窗口根指定了深色。给对话框指定 `RequestedTheme=Dark` 并在暖棕窗口实际打开保存对话框，核对弹出层和窗口使用同套语义资源。
- WinUI `--ui-only` 默认每次启动创建临时数据根。跨进程验证外观与主题回读时，在两个启动命令中设置相同的 `USB_DISPLAY_HOST_UI_ONLY_DATA_ROOT`，指向本机忽略的验收目录，先确认前一进程已退出。构建、入口版本、预览修订与窗口证据见本轮 OpenSpec 验收记录。
- 预设缩略图含设计演示值。设备 JPEG 和本地预览使用独立的背景、元素和时间／监测快照。加入组合主题类型时，设备恢复、编辑、应用候选、活动帧、本地主题库与清理引用清单均须识别同一素材标识。回归需核对导入图片、旧配置和含图片主题的回读。

## Issue 机器人标签

- 表单齐全不代表信息足以复现。机器人仅维护 `form-incomplete`，不能移除维护者用于索要日志或澄清的 `needs-info`；自动修复遇到任一标签都先等待。验证覆盖缺项添加、重复检查不刷屏、补齐移除和人工标签保留。

## GitHub Release 更新

- 正式更新源是公开的 `iamshen/USBDisplayHost`，通道 `win-x64`。Beta 用 `-BetaUpdateRepository owner/repository` 指定独立仓库。未指定独立仓库的 Beta 包停用在线检查，使用完整 Setup 覆盖升级。旧正式客户端仅查询最近 10 条 Release，向同仓库累积预发布会挤出旧正式版。vpk 1.2.161 的完整包名包含通道：`USBDisplayHost-<Version>-win-x64-full.nupkg`；不要凭示例省略中间字段。
- SDK 的 `DownloadUpdatesAsync` 遇到已有文件会直接返回，必须自行复核缓存的大小、SHA-256 和包内身份；待安装记录保存在独立数据目录，恢复及安装前仍需复核。启动保持 `SetAutoApplyOnStartup(false)`。
- 安装复用退出保存决策；先关闭设备及探测句柄，再启动等待退出的更新器。交接失败只有确认所有者已释放才恢复新建会话；更新重启参数禁止自动切换模式。不能将启动更新器当作更新成功。
- `main` 推送保存 Actions 产物；与项目版本一致的 `vX.Y.Z` 标签才发布 Release。草稿完整上传后转公开，同版本不覆盖。v0.1.2 已完成无设备下的 GitHub 下载、确认退出、安装重启及 Setup 覆盖安装；签名和实物会话验证仍待完成。见 `docs/verification/upgrade-v0.1.2-2026-10-23.md`。
- 递增 `Directory.Build.props/Version` 后也要重新评估锁文件：Desktop 锁文件包含项目引用的最低版本，本地增量还原可能继续使用旧值。用 `dotnet restore ... --force-evaluate -p:RestoreLockedMode=false` 更新，再以 `--force --locked-mode` 确认版本一致，避免云端全新还原与本机结果不同。
- 更新进度是只读派生属性，`ProgressBar.Value` 必须显式 `Mode=OneWay`。v0.1.1 安装后在 `MainWindow.Show` 触发 `PropertyPathWorker.CheckReadOnly`，导致主窗口打不开；仅编译打包无法发现。修复后需实际启动安装版，并从低版本测试基线下载正式包，确认旧进程退出、新版本窗口打开及“已更新”状态。原正式 v0.1.1 无法打开更新入口，恢复须手动安装新 Setup。

## 主题重枚举与 WinUSB 接口发现

- F101 ht093skq 的 HID Feature 声明 `0x14F`，旧上位机只接受 `0x15F`，会在发送切换命令前报 `SourceProtocolMismatch`。初次连接和模式切换均先查询 HID 状态，必须共用能力位判断。Theme 初始化、模式目标、渲染和帧队列须接受固件配置尺寸，并保留 EDID 与实际 JPEG 尺寸校验。F101 的 Input 标志位 2 和字节 5～9 可非零，按 AD102 保留字段校验会导致 V2StatusUnconfirmed。恢复时发送硬件旋转 0x34 会导致 DisplayCommandRejected，F101 只在主机旋转。WinUI 实机已验证双向切换、600×1600 和连续 USB 发送，面板显示需目视核对。参数见 [主题数据面契约](docs/contracts/data-plane.md)。

- 主题首帧完整发送并提交活动配置后，成功核验为 Theme／On 时，应将主机推流状态从 Stopped 转为 Running；否则每秒状态查询会保持帧通道暂停，下一次应用报 `CandidateChannelUnavailable`，尚未进入保存阶段。保留 Paused／Faulted／Off 和观察失败，不将 Running 当作设备呈现反馈。回归应串联“首帧应用→状态查询→再次应用”，不能只验证首帧发送。
- 显式模式切换在旧会话结束前捕获 PowerIntent，正常目标连接与超时后核验都传递同一值；普通连接／重连不覆盖原有恢复规则。重枚举后的 DisplayEnabled 不能替代切换前的电源意图，HID／EP0 背光一致性检查仍须保留。
- Windows 支持 `DeviceInterfaceGUID`（字符串）与 `DeviceInterfaceGUIDs`（多字符串）两种 WinUSB 注册方式。只读后者会漏掉已安装的数据接口；两者合并去重后仍须按实际描述符区分 Display 与 Maintenance。
- 模式切换的 HID 受理和目标连接分属两个阶段。日志中的毫秒级 `ModeTargetPending` 不是八秒等待已结束；PID 从 AD11 变成 ADA0 也不能证明 Display 通道可用。目标接口缺失／歧义应在打开 HID 前拦截，超时核验不选中残缺接口。
- 发生在协调器前的连接错误也必须记录，协议最终结果沿用页面错误编号，避免录屏中的错误无法在 JSONL 找到。核对方式：检查两种 GUID 注册、同设备接口数量、最终 `DeviceProtocol.*` 事件及错误编号。2026-10-23 的源码修复、编译与尚待同事机器确认的项目见 [调试记录分析](docs/verification/theme-interface-debug-2026-10-23.md)。

## 系统 DPI 变化与托盘注册

- `TaskbarCreated` 也可能随系统 DPI 变化触发，不能假定原图标已经消失。仅调用 `NIM_ADD` 会将已有图标的重复注册误报为托盘不可用。
- `NotificationAreaIcon.Add` 先添加，失败后以相同 HWND／Id 更新；两者均失败仍报告错误，保留版本初始化和失败清理。
- 验证方法：在本地桌面实际切换系统缩放，再恢复原值，检查同一实例的诊断日志。2026-10-15 已完成 125% → 150% → 200% → 100%，修复后无新增 Tray／Error 事件；托盘点击及 Explorer 重建尚未覆盖。详见 [高 DPI 复核](docs/verification/dpi-native-review-2026-10-15.md)。

## 导航菜单的当前页勾选

- WPF 菜单项仅设置 `IsChecked` 不足以显示勾选，需要启用 `IsCheckable`；重复点击当前页也必须重新同步选中状态。
- 验证方法：实际打开更多菜单，点击当前页后再次展开，再切至另一页，确认只勾选当前页且按钮的可访问名称同步。证据见 [真实窗口复核](docs/verification/native-window-review-2026-10-15.md)。

## 导航布局选项的键盘切换

- 导航 `RadioButton` 的 `GroupName` 只维护选中互斥；现有滚动容器内还需显式处理方向键切换与焦点。将 `PreviewKeyDown` 限定在该选项组，使用 `SetCurrentValue` 保留双向绑定，并聚焦目标选项，沿用预览与撤销流程。
- 2026-10-23 在默认打开大小实际复核四个方向键、Tab／Shift+Tab 和撤销，选中、焦点与布局同步，磁盘配置未改写。原始截图和运行记录仅在本机忽略目录归档；此处为历史验证摘要，不代表当前版本重新验收。其他尺寸与 DPI 按 AGENTS.md 的当前任务范围处理。

## 真实窗口与渲染证据

- 系统显示设置可能禁止远程会话修改缩放，应使用可实际调整缩放的本地桌面。先记录原值，完成后恢复并确认。
- `RenderTargetBitmap` 只验证进程内布局；真实点击、滚动和 DPI 变化必须操作实际窗口。桌面工具返回逻辑尺寸图像时，不能用图片宽高推断 DPI 或原始物理像素清晰度。
- 截图前确认窗口处于稳定、未被遮挡的状态；不要将过渡帧、其他窗口或含账户信息的系统设置截图归档为应用证据。
- Computer Use 报 `GetCursorPos` 拒绝访问且捕获全黑时，即使能读取可访问树，也不能认定真实窗口可交互或视觉检查通过。停止输入，确认用户桌面已解锁且会话可交互后重新获取窗口；不操作锁屏、不用进程内渲染替代。2026-10-22 原始运行记录仅在本机忽略目录归档。

- 宿主锁屏时可用断网客体验证净机和键盘。QEMU 6.2／WSL 在 Windows PE 阶段复现蓝屏；校验 Windows 原生 QEMU 11.1 后，用相同 LTSC 镜像完成安装。在客体内先检查系统级运行库、框架包和应用数据，再启动安装版并核对已加载模块路径。

## 离线安装打包

- `dotnet publish -r win-x64` 会向引用工程传播运行时标识。仅在 Desktop 声明 RID 会使其他工程在锁定还原时出现 NU1004；四工程统一在 `Directory.Build.props` 声明 `RuntimeIdentifiers`，各锁文件同时保留常规与 win-x64 目标。Core 仍保持 `net10.0`，不引入 Windows API 依赖。
- Velopack 的 `vpk pack` 默认会执行主程序核验入口。当前 `Package` 使用 `--skipVeloAppCheck`，避免打包执行应用；不得将这一跳过的检查报告为通过。用户禁止测试时，不运行安装包、主程序或安装回调。
- Velopack 默认允许启动时应用缓存更新；入口必须保持 `SetAutoApplyOnStartup(false)`，安装回调先于单实例锁和设备服务。
- .NET 自包含发布未自动复制运行时许可文本。`licenses/dotnet-runtime`、`licenses/dotnet-desktop` 来自 10.0.12 原包；更新 SDK／运行时后同步核对并更新原始声明。
- `Package` 生成的 `.nupkg` 和索引是打包器产物；上传 Release 后才可被更新源发现。当前 Setup 未签名，不代表安装、卸载或硬件验收通过。

当前用法与版本见 `docs/release/offline-installation.md`，实际验证证据见 `docs/verification/offline-installer-2026-10-22.md`。

## 界面精简与运行核对

- 状态查询会短暂占用设备操作。若恰在此时打开主题，查询完成后的相同快照会走精简刷新路径。该路径需按可用性变化刷新应用命令，避免按钮持续置灰或每帧刷新整个页面。核对时在已连接的主题模式打开预设，等待一次查询完成，检查编辑器和卡片应用入口。

- 主题页对齐设计稿时，勿用受预览高度限制的宽度反向收窄整个工作区；右侧属性列需独立分配空间。280px 属性列下须同步核对复选框内边距与六色色板间距，否则会出现中文标签和末个色块换行。2026-10-30 已在默认窗口以 `--ui-only` 核对三模板、色板展开／键盘收起和撤销；不代表真实设备验证。
- 顶部设备候选与设备设置的当前会话归属可能不同。精简时可移除装饰徽章，但应保留当前设备标识；主机预览、实际读回和禁用原因也不是重复说明。
- XAML 中的分组尺寸要与页面 `SizeChanged` 处理一起核对；移除容器内边距后仍需保留窄窗口堆叠间距。目标编译只能核验 XAML 与代码，不能证明视觉效果。
- 主题页主预览受高度约束缩小时，三模板选择区也应使用 `frameWidth + 12`（补偿两侧缩略图边距），不能在堆叠或短视口下回退为整列宽度，否则缩略图比主预览更宽并增加滚动高度。此约束已按布局代码核对，实际窗口对齐效果仍需运行验收。
- 主题颜色入口的 Expander 与内部 ToggleButton 都需显式 Stretch，否则库默认对齐会使按钮只包住内容；微型模板文字需覆盖正文的固定行高，否则放大缩略图仍会截断底行。核对真实窗口中的颜色列边缘、展开后的 HEX／六色色板及缩略图四项指标，不能只检查 XAML 编译。
- 2026-10-27 主题页改版已在默认窗口以 `--ui-only` 核对三种模板、图片导入及两种适配、12／24 小时制、四项仪表盘和颜色展开／键盘收起，临时编辑已撤销。时钟与仪表盘排版已同步共享渲染；默认配色、指标选择和导航保持原值。Desktop Release 编译与 OpenSpec 严格校验通过；未运行测试，宽窄窗口、高对比度及真实设备仍待后续验证，截图仅保存在本机忽略目录。
- Beta 7 的 `Program.cs` 对 `--ui-only` 使用独立的 `.UiOnly` 实例标识，已实测普通与隔离窗口可共存。同模式仍可能唤起旧实例。按进程路径、参数、版本和 PID 限定 UIA 根窗口，切页、滚动或弹窗后按名称和模式重新定位，滚动条和弹出层会改变控件序号。不得为截图终止有未确认会话或编辑的实例。
- WinUI Beta 固定顶部导航，旧配置的 `navigationLayout` 由共享配置读写以兼容既有客户端。验证旧侧边配置时，用同一隔离数据启动、保存配色、重开，并从顶部实际切页。
- WinUI 顶部 `SelectorBar` 的标签高 36 DIP，内部上下各留 4 DIP 供焦点轮廓使用。48 DIP 的外层胶囊上下各留 2 DIP，即可容纳完整标签。复拍时对比选中胶囊上下圆角，并检查方向键切页时的焦点轮廓。
- WinUI InfoBar 关闭时须折叠控件，否则其外边距仍会参与布局。诊断列表项与表头要共用列宽和内边距。对照画板时分别量上沿、列分隔线与距窗口底边的距离，复拍操作提示关闭前后。

## 调试产物入库

- 原始调试输出曾放在未忽略的 docs/verification 下，容易被批量暂存。今后写入 .artifacts/<task>/，文档只保留有维护价值的结论；提交前检查暂存文件列表及新增内容。忽略规则不影响已跟踪文件，历史清理须单独核对引用。
