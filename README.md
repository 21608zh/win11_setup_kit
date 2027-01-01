# Win11 Setup Kit

**简体中文** · [English](README.en.md)

把每次重装 Windows 11 后都要找一遍的设置，整理成一份可重复使用的清单。重装前导出偏好，重装后先看差异，再确认修改。

**[下载 v1.0.0 · Windows 11 x64](https://github.com/21608zh/win11_setup_kit/releases/download/v1.0.0/Win11SetupKit-v1.0.0-win-x64.zip)** · [SHA-256 校验文件](https://github.com/21608zh/win11_setup_kit/releases/download/v1.0.0/Win11SetupKit-v1.0.0-win-x64.zip.sha256) · [发行说明](https://github.com/21608zh/win11_setup_kit/releases/tag/v1.0.0) · [兼容性矩阵](docs/COMPATIBILITY.md)

便携版包含 .NET 10 桌面运行时。解压后运行 `Win11SetupKit.exe`，日常使用无需管理员权限。**当前版本未签名**，首次运行前请[核对下载文件](#下载与校验)。

![浅色界面，使用模拟数据](docs/screenshots/light.png)

[深色界面](docs/screenshots/dark.png) · [快速使用](#快速使用) · [重装前检查](#重装前检查与离线备份) · [装机助手](#重装后使用装机助手) · [撤销与恢复](#数据与恢复) · [版本计划](ROADMAP.md)

## 能做什么

| 场景 | 使用方法 |
| --- | --- |
| 恢复日常偏好 | 46 个常规设置中有 7 个可在确认后自动应用。包括插电和电池电源模式、提高指针精确度、系统警告音、UAC 提示音、显示扩展名和显示隐藏项目。其余 39 个提供手动指引 |
| 准备重装 | 核对个人文件和恢复密钥，导出第三方驱动与软件清单。下载和音乐目录支持单独迁移 |
| 重装后补装 | 检查设备与官方驱动入口，合并多套 WinGet 软件清单，按需检查 VC++ 与旧版 DirectX 依赖 |
| 排查问题 | 查看电池容量、唤醒原因、无线断线报告及磁盘空间预览，导出前可检查脱敏报告 |

**清单和备份要分别保存。** 左侧「导出清单」保存设置目标与提醒。「重装前检查」生成 `SetupKit-backup.json` 和驱动目录，需一起保留。两者都不包含个人文件、软件授权或登录数据，请另行备份。

## 下载与校验

从 [v1.0.0 发行页](https://github.com/21608zh/win11_setup_kit/releases/tag/v1.0.0) 下载同一版本的 ZIP 和 `.zip.sha256` 文件，保留原文件名并放在同一目录。请使用发行页中的 Windows x64 便携包，源码压缩包需要自行编译。

首次运行前，在下载目录中使用 PowerShell 输出 ZIP 的 SHA-256，与可信发布页面上的值核对。若不一致，请勿运行。当前 EXE 未签名，摘要相同只能确认文件与校验值一致。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Win11SetupKit-v1.0.0-win-x64.zip
```

已有可信版本时，在「全部设置」或「系统诊断」搜索 `便携包`、`校验 SHA256`、`兼容性矩阵` 或 `ARM64 架构`。选择 ZIP 后会在本机读取校验文件，不解压或执行程序。版本卡片会分别显示系统和应用架构。以下截图使用模拟环境和示例 ZIP。

[中文 · 版本与校验](docs/screenshots/release.png) · [English · Verify a portable package](docs/screenshots/release-en.png)

## 快速使用

1. 在 Windows 11 x64 上解压发布包，运行 `Win11SetupKit.exe`。无需安装 .NET，通常不需要管理员权限。
2. 勾选右侧方框保存当前偏好，或在下拉框里选择目标值。工具不会立即更改系统。
3. 进入「我的清单」，点击「检查并预览」。确认框会列出所有分类下将要执行的项目，包括当前搜索或筛选隐藏的项。
4. 对于手动项目，点击「打开设置」并按说明检查，再勾选「我已手动确认」。「个人文件夹」可查看六个目录，下载和音乐另有独立的迁移向导。
5. 重装前导出 JSON 到不会被清空的位置。清单不包含个人文件，请另行备份。重装后导入，只会载入目标和提醒，需要再次确认才执行。

使用 Ctrl + F 搜索，Esc 清空搜索，F5 重新读入系统值。窗口关闭后不驻留。搜索范围是当前页，找不到时请切换到「全部设置」。

## 桌面、效率与隐私

[任务栏](docs/screenshots/taskbar.png) · [锁屏提示](docs/screenshots/lockscreen.png) · [Privacy and clipboard](docs/screenshots/privacy-en.png) · [Scheduled do not disturb](docs/screenshots/quiet-hours-en.png)

在「全部设置」中输入下表的编号，或用 `任务栏 alignment`、`定时勿扰`、`Win+V`、`麦克风 mic` 等关键词搜索。点击卡片展开步骤，勾选右侧方框即可添加提醒。有「清单目标」的项目也可以直接选择预期值。点击「打开设置」，在 Windows 中调整后回到工具，勾选「我已手动确认」。这些项目不会通过「检查并预览」批量执行。

| 搜索 | 所在分类 | 可以单独核对的内容 |
| --- | --- | --- |
| U01 | 桌面与通知 | [任务栏](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows)搜索框样式、任务视图、对齐方式和自动隐藏。小组件单独管理 |
| U02 | 文件与应用 | 资源管理器默认打开「此电脑」或「主页」，另行检查最近文件。保留固定目录和访问记录 |
| U03 | 桌面与通知 | [锁屏](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-lock-screen-in-windows)背景、提示与推荐、状态卡片。在「锁屏提示与推荐」中选择 Windows 当前使用的背景类型，查看对应说明 |
| U04 | 隐私与剪贴板 | [剪贴板历史与同步](https://support.microsoft.com/en-gb/windows/apps/using-the-clipboard)。仅需本机历史时只选择历史记录。工具不读取剪贴板 |
| U05 | 桌面与通知 | 游戏、全屏、定时[自动勿扰和优先通知](https://support.microsoft.com/en-us/windows/experience/notifications-and-do-not-disturb-in-windows)。输入 `22:00` 和 `07:00` 后点击「记录时段」，可保存跨午夜的开启目标 |
| U06 | 隐私与剪贴板 | 逐项检查相机、麦克风和位置的[应用权限](https://support.microsoft.com/en-us/windows/apps/app-permissions)，保留会议、录音和语音聊天所需的访问权限 |

清单目标会随导出文件及自定义预设保存。重新导入后需要再确认。工具会在启动及 F5 刷新时检查部分[设置页可见性策略](https://learn.microsoft.com/en-us/windows/configuration/settings/page-visibility)和剪贴板限制。系统版本、组织策略和登录账户可能影响可用选项。若入口未到达目标页，可按卡片里的路径手动查找。

## 系统诊断

[功能入口](docs/screenshots/diagnostics.png) · [电池趋势](docs/screenshots/battery.png) · [磁盘预览 · English](docs/screenshots/cleanup-en.png) · [兼容性报告 · English](docs/screenshots/compatibility-en.png)

进入「系统诊断」，或在「全部设置」搜索编号、中文、英文及混合关键词，如 `电池 batteryreport`、`睡眠 powercfg`、`断线 WLAN`。报告按需运行。诊断不会自动清理文件或修改系统偏好。

| 搜索 | 操作与结果 |
| --- | --- |
| T01 | 点击「生成容量报告」，从 Windows [电池报告](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options#option_batteryreport)读取设计、满充容量及最多 12 个有效时段。临时 XML 在处理后清除。少于两个有效时段时不计算趋势。 |
| T02 | 分别查看阻止睡眠的请求、上次唤醒和唤醒计时器。权限不足时可单独授权，在管理员窗口查看对应的 [powercfg 命令](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options)输出。原始结果可能含程序路径，请勿随意转发。 |
| T03 | 通过[搜索索引](https://support.microsoft.com/en-us/windows/experience/performance-optimization/search-indexing-in-windows)入口核对经典或增强模式，按需排除缓存与编译输出。等待索引更新后搜索常用文档验证。 |
| T04 | 分别检查[传递优化限速](https://support.microsoft.com/en-us/windows/deployment/updates-lifecycle/delivery-optimization-in-windows)、使用时段和计费连接。手动发起的更新下载不受传递优化限速约束，计费连接可能延迟同步。 |
| T05 | 点击生成并核对管理员授权。Windows 更新本机[无线网络报告](https://support.microsoft.com/en-us/windows/experience/connectivity-networking/analyze-the-wireless-network-report)后，点击「打开本机报告」，在 Wireless Sessions 中查看断线时间与原因。原始报告可能含网络名、计算机名和设备标识。 |
| T06 | 点击「扫描大小」，自行勾选分类估算总量。预览不删除文件，系统页不会接收勾选项。打开「清理建议」后请重新核对并备份下载内容。[删除以前的 Windows 安装](https://support.microsoft.com/en-us/windows/experience/storage-filemanagement/free-up-drive-space-in-windows)可能导致无法回退。 |

「常用系统工具」可打开任务管理器、设备管理器和系统信息。需要反馈问题时，选择「兼容性报告 → 预览脱敏内容」，查看将要保存的文本，再点击「导出预览文本」。文件不包含原始日志、个人路径、计算机名或无线报告。Windows 原生输出保留系统语言。

## 重装前检查与离线备份

[中文界面](docs/screenshots/backup.png) · [English · Dark](docs/screenshots/backup-en.png)

从左侧进入「重装前检查」。也可在「全部设置」搜索 `网卡`、`BitLocker`、`driver backup`、`便携软件`，或混合使用 `网卡 Bluetooth`。

1. **选择备份位置。** 确认待重装分区，选择其他本地盘或 U 盘。工具会创建独立子目录。若备份放在同一分区，重装可能清空资料。
2. **逐项核对。** 个人文件、游戏存档、浏览器资料请先自行备份。可查阅 [Windows 备份指南](https://support.microsoft.com/zh-cn/windows/experience/backup-recovery/back-up-and-restore-with-windows-backup) 和 [BitLocker 恢复密钥备份说明](https://support.microsoft.com/zh-cn/windows/security/encryption/back-up-your-bitlocker-recovery-key)。工具只保存核对状态，不读取密钥。单位设备请联系管理员。
3. **检查设备并备份驱动。** 点击「扫描设备」，关注[问题代码](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/device-manager-problem-codes)和连接状态。勾选网络、蓝牙等第三方驱动包，或导出全部。确认后调用系统 [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax)，可能逐包请求管理员权限。停止时会等当前一次导出结束。驱动安装、厂商控制软件需另行处理。
4. **导出软件清单。** 确认后执行 [WinGet 导出](https://learn.microsoft.com/en-us/windows/package-manager/winget/export)，可能访问软件源。工具核对本机卸载记录，将无法确认的项目列入手动补装。WinGet 缺失时仍可保留本机条目。可手动添加便携软件，选中后可移除提醒。清单不含安装包、许可证、登录状态或软件数据。
5. **保存并复查。** 核对后点击「保存清单」，保留整个目录。选择「打开离线清单」打开 `SetupKit-backup.json`。即使盘符改变，只要保留相对目录结构，也能核验 `Drivers` 下的 INF。查看缺失、校验失败及手动补装项目。INF 校验通过不保证其余驱动文件完整或兼容。

备份清单含设备硬件 ID、驱动和软件名称及版本，分享前请检查。进度和手工补充项保存在 `%LOCALAPPDATA%\Win11SetupKit\backup-checks.json`。左侧「导出清单」保存的是系统设置偏好，重装前请分别保存这两份清单。

## 重装后使用装机助手

[中文界面](docs/screenshots/setup.png) · [English · Dark](docs/screenshots/setup-en.png) · [软件补装预览](docs/screenshots/restore.png)

在「装机助手」或「全部设置」中搜索 `可选更新`、`official drivers`、`双显卡 GPU` 或 `restore apps`。设备和软件操作都独立于普通设置的批量应用。

1. **可选驱动。** 点击「可选更新」，在 Windows 中自行选择驱动。若未打开目标页，使用「高级选项 → 可选更新」。返回工具后会重新获取设备状态，也可点击「扫描设备」。工具使用 [Windows 设置入口](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings)，不会代选驱动。
2. **按机型找驱动。** 点击「识别机型」查看品牌、型号和显卡。优先访问整机厂商支持页，未识别时可复制型号在品牌官网查询。组件厂商入口包括 [Intel](https://www.intel.com/content/www/us/en/download-center/home.html)、[AMD](https://www.amd.com/en/support/download/drivers.html) 和 [NVIDIA](https://www.nvidia.com/en-us/drivers/)。识别时不读取序列号，打开官网时不提交机型信息。
3. **恢复软件。** 在「WinGet 软件补装」中打开 v0.4.0 起保存的 `SetupKit-backup.json`。清单中的设备数及异常数可与本机扫描结果对照。点击「检查软件」才会查询已配置的软件源。WinGet 缺失时请核对「应用安装程序」及执行别名。离线或源不可用时，恢复连接后重新检查。
4. **逐项确认。** 只勾选需要的项目，点击「安装所选」，核对 ID、来源和版本。工具按 [WinGet 精确包参数](https://learn.microsoft.com/en-us/windows/package-manager/winget/install) 执行，默认跳过已安装软件。未指定版本时使用最新可用版本，指定版本不可用则跳过。遇到许可要求需自行核对，程序不会自动接受。停止时等待当前安装完成。若安装未能确认，请检查系统状态后单项重试。

同名不同 ID 的软件会分别显示。便携软件、缺少来源或精确 ID 的项目仍需手动处理。重新导入会替换当前预览并清空选择，清单本身不会被修改。

### 组合多套软件清单

[中文 · 版本对比](docs/screenshots/lists.png) · [English · Dark](docs/screenshots/lists-en.png)

在「装机助手」或「全部设置」中搜索 `A03`、`软件组合` 或 `版本冲突 merge`。

1. 选择游戏、办公或开发。从 `SetupKit-backup.json` 挑选应用，或输入 WinGet 包 ID、来源和可选版本。便携软件及缺少确切包信息的应用需另行处理。
2. 勾选需要的软件，保存到上方选定的组合。编辑已有组合可用「载入草稿」。导入其他组合会将条目加入草稿，保存前请核对。若要从空白开始，先点「清空草稿」。
3. 下方勾选一套或多套已保存组合。比较页按来源及包 ID 去重，显示共用与独有项目。同一个包出现多个版本时，必须明确选择一个版本。未指定版本表示使用最新可用版本。
4. 点击「转到补装预览」替换当前补装清单。核对来源、ID、版本后点击「检查软件」，再勾选和确认安装。合并不会启动安装。

三套组合保存在 `%LOCALAPPDATA%\Win11SetupKit\SoftwareLists`。重装前请逐套「导出已保存组合」。组合文件仅接受支持的 JSON 字段，每套最多 2,000 条、4 MB。重装后在「软件组合」中逐套导入并保存。普通设置清单和驱动备份各自独立。

### 检查 VC++ 运行库

[中文界面](docs/screenshots/runtime.png) · [English · Dark](docs/screenshots/runtime-en.png)

搜索 `A04`、`运行库 x86` 或 `VCRUNTIME140`。根据应用架构选择 x86 或 x64 并点击「检查运行库」，也可以选择 EXE 检查文件头。工具不执行所选程序。若无法确认架构，请查软件发行方文档。

工具只读检查 [VC++ v14 注册信息](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files)。检测到运行库后仍需核对应用所需版本。下载按钮会打开[微软对应架构的官方链接](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist)，由你决定是否安装。保留旧版并行组件，完成后重新检查。

### 检查旧游戏的 DirectX 依赖

[旧版组件指引](docs/screenshots/directx.png) · [Legacy DirectX components](docs/screenshots/directx-en.png)

在「装机助手」搜索 `A05`、`旧游戏 DirectX` 或报错中的文件名，如 `xinput1_3.dll`。按报错选择 D3DX、XInput 1.3 或 XAudio 2.7。先验证游戏文件，优先使用游戏自带的安装程序。核对发行方要求并勾选确认后，可打开[微软旧版组件下载页](https://www.microsoft.com/en-us/download/details.aspx?id=35)。该页未列出 Windows 11，请先确认兼容性。工具不会自动安装。

这些组件与系统 DirectX 共存。遇到 DirectX 12 或显卡功能级别报错时，选择对应选项，按提示运行 `dxdiag` 核对显卡与驱动。

## 游戏与显示

[应用显卡偏好](docs/screenshots/graphics.png) · [多屏窗口位置](docs/screenshots/displays.png)

- **G01 应用显卡偏好**　展开卡片检查显卡，选择实际游戏 EXE。识别到多个正常 PCI 显卡设备时，可为应用记录节能或高性能目标。打开 [Windows 图形设置](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11) 选择同一程序，保存后重启游戏。重装或移动程序后重新核对路径。
- **G02 窗口化游戏优化**　在详情中为 DirectX 10/11 窗口或无边框游戏记录例外、原开关与体验。在 Windows 中修改后重启游戏，比较相同场景。如有异常，按原记录恢复全局和单游戏设置。
- **G03 多屏窗口位置**　分开检查[记忆窗口位置及断开时最小化](https://support.microsoft.com/en-us/windows/hardware/display-graphics/how-to-use-multiple-monitors-in-windows)。接入外接屏，按 Win + P 切换到扩展，按 F5 刷新。保存工作并安全弹出外接存储后，再断开和接回扩展坞验证。

### HDR 校准与 PowerToys 工作区

[HDR 校准](docs/screenshots/hdr.png) · [HDR calibration](docs/screenshots/hdr-en.png) · [工作区](docs/screenshots/workspaces.png) · [Workspaces](docs/screenshots/workspaces-en.png)

- **G04 HDR 校准**　在「游戏与显示」搜索 `校准 HDR`，展开后选择屏幕。打开 Windows 显示设置，用「标识」与型号核对目标屏幕，开启 HDR 后重新检测。若系统接口无法判断，需先手动核实。按[微软校准说明](https://support.microsoft.com/en-us/windows/hardware/display-graphics/calibrate-your-hdr-display-using-the-windows-hdr-calibration-app)将校准应用移至目标屏幕并全屏运行。逐屏保存配置，保留其他屏幕的配置。没有合适的显示器时可以跳过。
- **G05 PowerToys 工作区**　搜索 `工作区 layout`。若未检测到 PowerToys，可跳过，或将 `Microsoft.PowerToys` 加入软件组合草稿，核对后保存并按需安装。若使用自定义路径，请先启动 PowerToys 再重新检查。在 [Workspaces 编辑器](https://learn.microsoft.com/en-us/windows/powertoys/workspaces)中创建工作区，排列应用窗口，捕获桌面并命名保存，再从编辑器或快捷方式启动验证。窗口布局由 PowerToys 保存，设置清单只保留提醒。

游戏路径和体验记录仅保存在 `%LOCALAPPDATA%\Win11SetupKit\games.json`。普通清单可携带提醒和通用目标，具体图形及显示设置由你在 Windows 中完成并手动确认。

## 驱动恢复

[中文界面](docs/screenshots/drivers.png) · [更新前后对比](docs/screenshots/driver-compare.png) · [English · Offline check](docs/screenshots/driver-verify-en.png)

在「驱动恢复」或「全部设置」搜索 `还原点`、`driver rollback`、`网卡没驱动` 或 `离线 Wi-Fi`。此页的驱动操作独立于设置清单和批量应用。

1. **先准备恢复选项。** 另行备份个人文件。在「打开系统保护」中选择系统盘，检查保护状态，按需手动配置并创建还原点。还原点用于回退系统更改，格式化后不能靠它恢复原系统。详见微软的[系统保护说明](https://support.microsoft.com/zh-cn/windows/experience/backup-recovery/system-protection)。
2. **对比驱动。** 更新前点击「保存更新前记录」。更新或重启后点击「重新扫描并对比」，查看同一设备的提供商、版本、INF 和问题代码。仅保留最近一组对比数据，保存于 `%LOCALAPPDATA%\Win11SetupKit\Drivers\latest.json`。其中含设备名称、硬件 ID 和设备实例标识的哈希，请勿随意分享。
3. **需要回退时**，在[设备管理器](https://support.microsoft.com/zh-cn/windows/hardware/drivers/update-drivers-through-device-manager-in-windows)中找到对应设备，进入「属性 → 驱动程序 → 回退驱动程序」。若无可用旧版，点击「查找原厂驱动」进入装机助手，按机型查找受支持的版本。工具不会自动卸载驱动。
4. **离线核验。** 保留整个备份目录，选择备份盘的 `SetupKit-backup.json`。仅匹配本机已连接的 PCI 或 USB 网卡，需要备份记录中的硬件 ID 和架构一致。工具检查相对路径、INF 哈希、网络设备类别、[驱动目录签名](https://learn.microsoft.com/en-us/windows/win32/api/setupapi/nf-setupapi-setupverifyinffilew)及 Windows 兼容性。保留 CAT 和其他驱动文件，核验通过后仍须确认备份来源。

### 仅供可还原测试机验收

普通启动只核验驱动包，不显示安装按钮。真实安装与回退尚未完成实机验收。仅在获授权且能还原的测试机上，先确认还原和回退路径，退出已有实例，再用 PowerShell 运行 `.\Win11SetupKit.exe --driver-validation`。选择一个已核验的包，确认来源、设备及恢复准备，再单独确认管理员授权。

验证模式只向 [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 提交一个所选 INF。Windows 会按排名决定是否采用，可能影响所有匹配该 INF 的设备。提交前会重新保存本机快照，可能暂时断网。程序不请求自动重启。显示「待重启」时请自行重启后重新对比。设备启用后请单独检查网络连通性。

## 迁移下载或音乐

在「全部设置」中搜索 `文件夹迁移` 或 `folder migration`，展开「个人文件夹」，点击下载或音乐旁的「迁移」。操作前请另做备份，并关闭正在下载、播放或写入这些目录的应用。当前构建尚待在隔离环境验证真实 Windows 重定向和恢复。

| 使用场景 | 选择 | 结果 |
| --- | --- | --- |
| 重装后原有数据还在另一块盘 | 重新关联已有目录 | Windows 改用指定目录。原位置的文件不会自动合并过去 |
| 需要把现有文件带到新位置 | 复制并迁移 | 复制并核验后切换。保留原件，确认无误后自行决定是否清理 |

1. 选择独立子目录，例如 `D:\UserData\Downloads`。复制模式可输入尚未创建的目录。清单中的路径只作提示。
2. 点击「检查并预览」。重装后盘符可能改变，请对照卷标、卷序列号和两侧文件。复制时按 SHA-256 比较同名文件的主数据流，内容相同则跳过。遇到冲突请自行处理后重新预览。
3. 仅当确认两边都未同步且不受组织管理时勾选确认。工具支持本地固定 NTFS 盘，会检查已注册的同步目录、链接与重定向策略，无法保证识别所有第三方同步服务。
4. 点击「确认切换」后再次核对。程序会检查写入权限、核验副本，再用 [Windows 已知文件夹接口](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iknownfoldermanager-redirect) 切换位置，并[检查切换结果](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-_kf_redirect_flags)和读回路径。

**中断后**　再次打开同一文件夹的迁移向导，查看最近一次记录，点击「继续上次任务」重新预览。已验证的相同文件会跳过。异常退出可能留下 `.partial` 文件，请先核实。若切换结果不明，请先检查 Windows 中的实际位置。

**恢复时**　选择「仅恢复路径」会保留两边的文件。若新目录中已有新增文件，可选「复制回原目录并恢复」，再次检查冲突并确认。普通设置的撤销不会恢复文件夹。任务路径、卷标识和文件名保存在 `%LOCALAPPDATA%\Win11SetupKit\Migrations`，不随清单导出。

## 场景预设

[查看预设界面](docs/screenshots/presets.png) · [查看系统声音界面](docs/screenshots/sounds.png)

| 场景 | 自动项的目标 | 手动检查 |
| --- | --- | --- |
| 日常重装 | 显示文件扩展名 | 个人文件夹、默认应用、启动项、存储感知 |
| 游戏玩家 | 插电最佳性能、关闭提高指针精确度 | 游戏模式、刷新率、游戏录制 |
| 安静办公 | 关闭系统警告和用户账户控制提示音 | 小组件、欢迎体验与技巧、应用通知 |
| 笔记本续航 | 插电平衡、电池最佳能效 | 启动项、存储感知、刷新率 |

选择「载入清单」后，先检查目标。进入「全部设置」可增删项目或选择其他值。回到「场景预设」点击对应卡片的「保存当前清单」，可以保存自己的版本。恢复内置版本只影响该预设，不改动当前清单和 Windows。自定义预设在本机数据目录的 `Presets` 子目录中，重装前请载入并导出需要保留的清单。

## 关闭启动软件时的提示音

1. 打开「系统声音」。若弹窗在询问是否允许应用更改设备，选择「用户账户控制提示音（UAC）」。普通感叹号警告请选择「Windows 系统警告提示音」。
2. 将对应目标改为「关闭」，点击「检查并预览」核对所有待修改项，再确认。也可在「全部设置」中搜索 `系统警告提示音`、`UAC sound` 或 `warning sound`。
3. 「开启」会使用此事件的默认声音。要恢复之前的自定义音，请在「修改历史」中撤销。映射路径只记录在本机历史中，导出的声音选项只有开关值。

两项分别管理当前用户的声音事件，不影响确认流程。程序核对的是事件映射，未测量实际播放效果。部分应用需重新打开，Windows 可能回退到默认提示音，应用也可能自行播放声音。若不支持自动修改，可展开详情打开声音控制面板。[Windows 警告声音机制](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-messagebeep)

文件显示选项通过 [Windows Shell API](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shgetsetsettings) 单独调整。默认应用、显示刷新率、游戏录制和存储感知通过 [Windows 设置入口](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app) 打开对应页面，由用户选择并标记完成。本工具不会自动清理下载或更改显示模式。

## 语言与主题

在左下角独立选择简体中文或 English、浅色或深色。两项设置即时生效，保存在 `%LOCALAPPDATA%\Win11SetupKit\preferences.json`，不会更改 Windows 设置，也不会随清单导入导出。初次使用默认简体中文，配色取自 Windows 应用主题。

## 数据与恢复

「修改历史」可以单项撤销或撤销最近一批。撤销会保留清单目标，后续可重新应用。若当前值已变化，程序跳过该项。操作按项执行，某一项失败不会自动撤销已成功的其他项。

本机进度保存在 `%LOCALAPPDATA%\Win11SetupKit\session.json`，自动修改的原值与结果位于同目录的 `History`。这些记录不随清单导出。删除本机数据将失去对应的撤销能力。目录提示可能包含用户名，请在分享配置前检查。

## 从源码运行

在 Windows 11 上使用 .NET 10 SDK 和 PowerShell 7。运行以下命令时工作目录为仓库根目录。

```powershell
dotnet build Win11SetupKit.slnx -c Release
dotnet run --project src/SetupKit.App
dotnet test tests/SetupKit.Tests -c Release
New-Item -ItemType Directory -Path artifacts -Force
dotnet run --project tests/SetupKit.Smoke -c Release -- "$PWD\artifacts"
./scripts/release.ps1
```

界面测试使用模拟设置生成截图，并单独只读探测电源、鼠标、声音、资源管理器、显示频率和目录。打包脚本生成自包含 EXE、ZIP、第三方说明和 SHA-256 校验文件。可在「设置 → 系统 → 系统信息」确认设备架构。

## 贡献

请参考[贡献指南](CONTRIBUTING.md)和[拉取请求模板](.github/pull_request_template.md)。提交设置项时请说明用户场景、系统入口、适用 Windows 构建、验证方式与副作用。可自动修改的项目还需提供原值读取、恢复方法和异常测试。[稳定版发布流程](docs/RELEASE.md)涵盖本地和 CI 校验。每个版本的实际进度只更新 [ROADMAP.md](ROADMAP.md)。

[MIT 许可证](LICENSE)
