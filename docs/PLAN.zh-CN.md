# Win11 Setup Kit · 产品与技术方案

**目标平台**　Windows 11 x64 桌面端　　**界面语言**　简体中文、English

[后续功能候选](#8-后续功能候选) · [首批任务建议](#87-建议拆分的首批任务) · [实际版本进度](../ROADMAP.md)

第 1 至 7 节保留初始设计与验收背景。第 8 节基于 v0.2.0 补充后续目标。

> 在熟悉的电脑上整理一次自己的设置。下次重装，导入清单，确认差异，应用能自动完成的设置，再逐项处理需要自己决定的事项。

## 1. 第一次用和第二次用

**第一次用，先解决“想不起来”。** 进入「重装清单」，按游戏、桌面、通知、个人文件等场景浏览。搜索“鼠标加速”“右下角新闻”“下载放 D 盘”等口语关键词也能找到相关项。每个项目写清影响、当前值、目标值、应用方式和撤销条件。能够读取的偏好可以从本机选取，需要人工操作的项目可以加为提醒。

**重装前，导出“我的设置”。** 保存到重装后仍能访问的位置，例如 U 盘。提醒用户单独备份个人文件，清单里没有文档、存档或照片。即使已经重装、没有旧清单，也能从内置清单开始。

**重装后，先对比再执行。** 例如导入 6 项，1 项已符合，2 项可自动修改，2 项需要手动确认，1 项找不到目标磁盘。主按钮显示「应用 2 项」，其余项目各自有明确动作。人工完成记录只对本次安装有效。

**日常使用。** 可以单独搜索并调整一项设置，或重新检查上次的清单。退出后不驻留后台。

参考 [WinUtil 的预设](https://github.com/ChrisTitusTech/winutil) 和 [WinGet Configuration 的目标状态设计](https://learn.microsoft.com/en-us/windows/package-manager/configuration/)。本项目优先做普通用户看得懂的差异、手动确认和按项撤销。首版不需要下载执行脚本或部署配置服务。

## 2. v0.1 的 10 个入口

同一项在不同设备上可以有不同的操作方式。只有在系统支持、能保存原值、能读回结果且已经过兼容测试时才显示「应用」。其余情况提供「打开设置」「查看步骤」或具体的不可用原因。

| 入口 | 首版交互 | 实现和验收要点 |
| --- | --- | --- |
| 1. 接通电源时的电源模式 | 选择最佳能效、平衡、最佳性能 | 探测 `PowerGetUserConfiguredACPowerMode` 和 `PowerSetUserConfiguredACPowerMode`，读回用户配置。受限时打开 `ms-settings:powersleep` |
| 2. 使用电池时的电源模式 | 有电池时单独选择，默认保持原样 | 使用对应 DC 接口。修改插电模式后验证电池偏好未变 |
| 3. 提高指针精确度 | 查看、关闭、恢复，支持搜索“鼠标加速” | 用 `SystemParametersInfoW` 读写鼠标加速参数。未验证的版本打开 `ms-settings:mousetouchpad` |
| 4. 开始菜单推荐 | 打开「个性化 → 开始」并列出待检查项 | `ms-settings:personalization-start`。区分应用建议、最近添加、最近文件，按实际界面显示，不承诺移除整个区域 |
| 5. 任务栏小组件 | 引导隐藏天气和资讯入口 | `ms-settings:taskbar`。保留小组件时可单独检查面板里的通知和资讯选项 |
| 6. 系统欢迎体验和技巧 | 引导逐项关闭 | `ms-settings:notifications` → 其他设置。避免关闭所有通知 |
| 7. 右下角应用弹窗 | 按通知发送方排查 | 同一通知页查看应用列表。浏览器网站推送另给站点权限指引 |
| 8. 个人文件夹 | 列出桌面、文档、下载、音乐、图片、视频的真实路径，逐个引导 | 用 Known Folder ID 查路径，打开对应文件夹并提示「属性 → 位置 → 移动」。返回后重读路径，首版不移动文件 |
| 9. 游戏模式 | 打开「游戏 → 游戏模式」 | `ms-settings:gaming-gamemode`，用户自己确认选择 |
| 10. 开机启动项 | 打开「应用 → 启动」 | `ms-settings:startupapps`，由用户判断需要保留的软件 |

### 三个容易误解的细节

- **电源模式和传统电源计划分开。** 插电偏好改成最佳性能，可能增加耗电、发热和噪声。系统实际运行模式还可能受到其他信号影响。界面写「已保存偏好」，不承诺帧率提升。自定义电源计划可能限制选择，提示用户检查，保留原有计划。
- **关闭鼠标加速时保留指针速度。** 记录 `SPI_GETMOUSE` 返回的两个阈值和加速值，用 `SPI_SETMOUSE` 更新并持久化、通知系统，再读回。测试时核对 Windows 的复选框、重新登录后的状态和原始参数恢复情况。独立的指针速度与硬件 DPI 保持原样。游戏内输入效果需按游戏确认。
- **“资讯”按出现位置分流。** 在开始菜单看到应用建议，进入第 4 项。任务栏天气或新闻进入第 5 项。右下角弹出带发送方的通知，进入第 6 或第 7 项。打开设置页后显示「待确认」，只有用户勾选才记为「手动完成」。

## 3. 技术选型

| 层次 | 建议 | 取舍 |
| --- | --- | --- |
| 桌面客户端 | C#、.NET 10 LTS、WPF、内置 Fluent 样式 | 目标只有 Windows，适合直接调用 Win32 和 COM。先用系统控件，减少 UI 依赖。若团队熟悉 Windows App SDK 且特别看重现代控件，可选 WinUI 3 |
| 交互和状态 | MVVM、CommunityToolkit.Mvvm | 界面只管理选择、预览和进度，系统操作单独测试 |
| Windows 接口 | P/Invoke、Shell COM、`ms-settings:` | 优先公开 API。无可靠写入方式的项保留手动入口。首版不依赖未公开注册表键或界面模拟点击 |
| 本地数据 | System.Text.Json、带版本号的 JSON | 便于备份、审查和兼容升级。清单、执行记录、撤销快照分开保存 |
| 发布 | 自包含 win-x64 ZIP、GitHub Releases、SHA-256 校验值 | 体积较大，换来重装后解压即用。保持普通用户启动，明确发布包的签名状态 |
| 测试 | xUnit、GitHub Actions Windows runner、可还原的 Windows 11 虚拟机 | CI 运行逻辑测试和构建。真实的系统写入在隔离环境验证，电池行为补充笔记本实测 |

建议用一个解决方案、三个生产项目和一个测试项目起步。

```text
src/
  SetupKit.App/         WPF 界面、搜索、清单、历史
  SetupKit.Core/        差异计算、执行顺序、验证结果、清单格式
  SetupKit.Windows/     电源、鼠标、文件夹、系统设置入口
tests/
  SetupKit.Tests/       模拟系统状态、错误处理、兼容性测试
docs/
  settings/             每个设置的说明、依据、测试版本和撤销方式
```

### 单项操作的约定

1. **探测**　识别系统内部版本、设备能力、所需权限和策略限制。读取失败时显示「未知」，保留原值。
2. **预览**　按目标值生成变更列表。已经符合的项目跳过。手动项和不支持项不进入批量执行队列。
3. **执行**　确认后重新读取。若值与预览时不同，要求重新确认。先把原值写入本机快照，成功后再更改。快照写入失败就跳过该项。
4. **核验**　逐项读回并记录成功、失败或待核实。发生中断，下次启动时重新检查未完成项。独立项目可继续执行。
5. **撤销**　只恢复这台电脑上该用户的已验证修改。如果设置后来被手动改过，展示冲突，避免覆盖新选择。手动项目显示原入口。文件迁移走单独流程。

普通用户权限运行。后续确有需要时，仅对指定动作请求 UAC。导入的清单只能引用内置设置 ID 和合法取值，禁止脚本、命令、任意注册表写入或自定义启动 URI。默认离线，不采集遥测。导出诊断信息时隐藏用户名和个人路径。

## 4. 个人清单示例

这份清单表达了玩家的偏好。手动项保存需要检查的内容，重装后重新确认。磁盘位置只作提示，每次都要重新选择或确认。

```json
{
  "schemaVersion": 1,
  "name": "我的游戏电脑",
  "preferences": {
    "power.acMode": "bestPerformance",
    "mouse.enhancePointerPrecision": false
  },
  "checklist": [
    "start.reviewRecommendations",
    "widgets.hideTaskbarEntry",
    "notifications.reviewWindowsTips"
  ],
  "folderHints": {
    "Downloads": "D:\\UserData\\Downloads"
  }
}
```

未列出的设置保持原样。导入时拒绝重复键和非法类型，陌生 ID 单列提示并跳过。遇到无法解析的新版格式时停止导入并提示升级。清单可以随身携带，撤销快照留在原系统，避免把旧电脑的设置当成新电脑的原始值。

## 5. 文件夹迁移的独立设计

重装时经常遇到两种情形，应先让用户选清楚。

| 情形 | 操作 | 保护措施 |
| --- | --- | --- |
| 新安装，原来的文件还在 D 盘 | 将系统已知文件夹重新指向已有目录 | 预览两边内容，确认目标身份，保留旧数据。源目录有数据时单独处理 |
| 已使用一段时间，需要释放 C 盘 | 把现有数据复制到新位置，核验后调整指向 | 逐文件记录结果，失败保留源文件。清理源文件由用户另行决定 |

v0.3 先在隔离环境验证 `IKnownFolderManager::Redirect` 和重定向检查标志。首批仅开放下载、音乐，后续逐个加入文档、图片、视频、桌面。

- 移动前检查磁盘是否在线、空间、写权限、目录重叠、链接和同名冲突。每个文件夹使用独立子目录，禁止直接指定盘符根目录。
- 检测到 OneDrive 备份、组织重定向或无法判断的同步关系时，暂停自动操作并提供说明。禁止自行关闭同步、解除账号绑定或合并覆盖。
- 路径示例为 `D:\UserData\Documents`、`D:\UserData\Downloads`。重装后盘符可能变化，展示卷标、当前路径和目标路径供确认。
- 完成后重新查询系统路径，并核验复制结果。中断时显示已复制、未复制和冲突项。恢复路径和移回文件分别确认。文件迁移永远独立于普通设置的「批量应用」。

## 6. 初始版本设想与验收

| 版本 | 交付 | 发布条件 |
| --- | --- | --- |
| v0.1 重装清单 | 上述 10 个入口、搜索、JSON 导入导出、差异预览、自动项撤销 | 在干净系统导入后可完成一次配置。重复应用无多余写入。手动项不会误报成功。自动项需通过读回和撤销测试，否则改为引导 |
| v0.2 日常偏好 | 游戏、笔记本、清爽桌面等可编辑清单，文件扩展名、隐藏文件、搜索框、默认应用、刷新率、截图录制、存储感知、锁屏内容 | 每项说明适用条件和副作用，预设之间的冲突在执行前展示 |
| v0.3 文件夹向导 | 重新关联已有目录，再逐步支持带数据迁移 | 覆盖目标盘缺失、文件占用、空间不足、同名冲突、中断、同步目录，任何失败均保留原始文件 |
| v1.0 可维护发布 | 兼容性矩阵、英文界面、脱敏诊断、发布校验、贡献指南。评估 ARM64 与代码签名 | 公布实测系统版本和已知限制，社区能独立贡献并验证一个设置项 |

### 初始 GitHub Issues 设计参考

1. 用鼠标加速跑通读取、预览、写入、重读、撤销和失败提示，验证指针速度保持不变。
2. 建立设置目录和手动引导页，接入开始菜单、小组件、通知、游戏模式和启动项，支持中文别名搜索。
3. 加入 JSON 导入导出和版本检查，用模拟数据验证重复执行、未知值、外部修改及中途失败。
4. 实现插电与电池模式，在台式机和笔记本验证自定义电源计划、缺少接口和电源切换。
5. 展示六个已知文件夹的位置，验证 OneDrive 路径、目标盘缺失及已有旧数据的情况。
6. 发布候选 ZIP，在没有预装 .NET 桌面运行时的 Windows 11 虚拟机中验证离线启动、导入、应用和撤销。

建议采用 MIT 许可证。README 首屏放一张操作演示、下载入口、支持范围和撤销说明。贡献模板要求填写用户场景、系统入口、官方依据、读写与恢复方式、实测构建号。默认不提供关闭 Defender、Windows 更新、UAC、批量禁用服务或清理注册表的预设。

## 7. 开发核对资料

- [.NET 支持周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)与 [WPF 在 .NET 10 中的改动](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100)
- [Windows 设置 URI 清单](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app)与 [Windows 开始菜单](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-windows-start-menu)
- [Windows 电源模式与自定义计划](https://support.microsoft.com/en-gb/windows/experience/change-the-power-mode-for-your-windows-pc)、[读取插电偏好](https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powergetuserconfiguredacpowermode)、[设置插电偏好](https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powersetuserconfiguredacpowermode)、[设置电池偏好](https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powersetuserconfigureddcpowermode)
- [鼠标设置](https://support.microsoft.com/en-us/windows/hardware/input-devices/change-mouse-settings)与 [SystemParametersInfoW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)
- [小组件与资讯](https://support.microsoft.com/en-us/windows/experience/personalization/stay-up-to-date-with-widgets-in-windows)与 [Windows 通知](https://support.microsoft.com/en-us/windows/experience/notifications-and-do-not-disturb-in-windows)
- [已知文件夹重定向](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iknownfoldermanager-redirect)、[重定向标志](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-_kf_redirect_flags)与 [OneDrive 文件夹备份](https://support.microsoft.com/en-us/onedrive/back-up-your-folders-with-onedrive)

## 8. 后续功能候选

**调研日期**　2026-12-28　　**范围**　基于 v0.2.0 的 18 个入口整理。以下为调研候选，排期及文件夹迁移进度见 [ROADMAP.md](../ROADMAP.md)。

重装后若缺少网卡驱动，用户可能连下载其他驱动所需的网络都接不上。建议先让用户在旧系统把网络驱动和常用软件清单带走。新系统离线时也能查设备、找备份，联网后再按清单补装。

**如何读表**　P0 建议最先验证，P1 适合加入常用工具或场景预设，P2 按特定硬件和使用习惯提供。编号可用于后续 GitHub Issue。表中链接是实现依据，优先级和验收条件是本项目的建议。共 31 项，其中 P0 有 8 项，P1 有 20 项，P2 有 3 项。

### 8.1 重装前的准备

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| B01 · P0 | 检查哪些东西还没备份 | 增加「重装前」清单，分别确认个人文件、游戏存档、浏览器资料、软件清单和驱动备份。打开 [Windows 备份](https://support.microsoft.com/en-us/windows/experience/backup-recovery/back-up-and-restore-with-windows-backup) 后仍需人工核对。用例包括未登录微软账户、使用本地备份、备份目录仍在待重装分区。 |
| B02 · P0 | 提前确认加密数据盘能解锁 | 引导用户按微软说明[核对 BitLocker 恢复密钥备份](https://support.microsoft.com/en-us/windows/security/encryption/back-up-your-bitlocker-recovery-key)，只记录「已核对」「不适用」「待确认」。不读取、复制或导出密钥，涉及单位设备时提示联系管理员。 |
| B03 · P1 | 安装驱动前留一个恢复选项 | 打开[系统保护](https://support.microsoft.com/en-us/windows/experience/backup-recovery/system-protection)，检查保护是否启用，按需手动建立还原点。提示还原点不能代替个人文件备份，也不能作为格式化后恢复旧系统的手段。 |

### 8.2 驱动与设备助手

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| D01 · P0 | 看哪些硬件缺驱动 | 离线列出当前连接的异常设备、设备类别、问题代码及已有驱动版本。按[设备管理器问题代码](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/device-manager-problem-codes)分类，例如 [代码 28](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/cm-prob-failed-install) 表示未安装驱动。区分无驱动、其他异常、设备已断开、无法读取，避免把所有异常都标成需要更新。 |
| D02 · P0 | 重装前备份网卡、蓝牙等驱动 | 用 [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 导出选定的第三方驱动包，提供[导出全部第三方驱动](https://learn.microsoft.com/en-us/powershell/module/dism/export-windowsdriver)的可选入口。优先标出有线和无线网卡。生成包含设备匹配信息、架构、驱动版本和相对路径的本地清单，检查目标盘和 INF 文件。单列未导出的设备，不承诺备份厂商控制软件。 |
| D03 · P0 | 找到可选更新 | 打开 [Windows Update 可选驱动](https://support.microsoft.com/en-us/windows/hardware/drivers/automatically-get-recommended-and-updated-hardware-drivers)。优先使用 `ms-settings:windowsupdate-optionalupdates`，不可用时回到高级选项。列明设备异常与可选更新是两个概念，留给用户选包。返回后重新扫描。 |
| D04 · P0 | 按机型找官方驱动 | 显示品牌、机型和显卡，提供复制型号与打开官网。品牌机优先展示整机支持页，例如 [Lenovo](https://support.lenovo.com/us/en/solutions/ht003029-lenovo-system-update-update-drivers-bios-and-applications)。组件入口包括 [Intel DSA](https://www.intel.com/content/www/us/en/support/topics/idsa-faq.html)、[AMD 自动检测](https://www.amd.com/en/resources/support-articles/faqs/gpu-131.html)、[NVIDIA 驱动](https://www.nvidia.com/en-us/drivers/)。双显卡分别列出，未知品牌给出手动路径。首次只跳转，不自动提交序列号。 |
| D05 · P1 | 断网时从 U 盘恢复网卡 | 在 D01、D02 验证后，增加独立安装向导。用户选择本地备份，核对硬件 ID、架构、来源与签名，只提交所选设备的候选 INF，交由 [Windows 驱动排名机制](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 决定是否使用。拒绝明显不匹配、来源未确认或校验失败的包。单独报告已暂存、已启用、待重启、未采用和失败。 |
| D06 · P1 | 驱动更新后出现黑屏、断网或无声 | 操作前后对比同一设备的提供商、版本、问题代码，提供[设备管理器回退指引](https://support.microsoft.com/en-us/windows/experience/open-device-manager)。没有旧驱动可回退时提示查找原厂版本。禁止用删除当前驱动代替回退。 |

**离线验收示例**　旧系统有 Wi-Fi 和蓝牙，备份后把 U 盘换一个盘符。在新系统断网、Wi-Fi 驱动缺失的情况下，工具应从相对路径找到候选包。用户只选 Wi-Fi 时不得批量安装其他驱动。安装后展示当前驱动和问题代码，网络连通性另行确认。即使恢复失败，备份文件仍应完好。

### 8.3 软件清单与运行库

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| A01 · P0 | 重装前记住装过哪些软件 | 使用 [WinGet 导出](https://learn.microsoft.com/en-us/windows/package-manager/winget/export) 生成清单，并与本机应用清单比对。把未匹配项目保留为手动提醒，允许补充便携软件。说明不包含许可证、登录状态、安装包和应用数据。 |
| A02 · P0 | 重装后只补装缺少的软件 | 先检查 WinGet、网络及软件源，再预览已安装、待安装、无法匹配、指定版本不可用。按[精确包 ID 和来源](https://learn.microsoft.com/en-us/windows/package-manager/winget/install)处理所选项，默认跳过已安装项。参考 [WinGet 导入](https://learn.microsoft.com/windows/package-manager/winget/import) 的版本处理，失败时可单项重试，禁止悄悄换版本或代勾协议。 |
| A03 · P1 | 保存游戏、办公、开发三套软件选择 | 参考开源项目 [UniGetUI](https://github.com/Devolutions/UniGetUI) 的软件包清单。支持勾选、按来源和 ID 去重及比较差异。共用软件只安装一次，导入外部清单时仅接受受支持的数据字段。 |
| A04 · P1 | 启动软件时缺少 VC++ 运行库 | 提供[微软 Visual C++ 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)检查和官方下载入口。按应用目标架构区分 x86、x64，保留旧版并行组件。对未知报错展示排查步骤，不下载单个 DLL。 |
| A05 · P2 | 老游戏提示缺少 D3DX 或 XInput 组件 | 提供[微软旧版 DirectX 运行库](https://www.microsoft.com/en-us/download/details.aspx?id=35)说明及入口，先核对游戏依赖和系统兼容性。明确这是补充旧组件，不能用来升级系统 DirectX 版本。 |

### 8.4 桌面、效率与隐私

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| U01 · P1 | 恢复熟悉的任务栏 | 在已有小组件入口旁，增加[搜索框样式、任务视图、对齐和自动隐藏](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows)四个独立提醒。只改搜索框时，不改变小组件或其他任务栏项目。 |
| U02 · P1 | 按 Win + E 直接看到磁盘 | 在[文件资源管理器选项](https://support.microsoft.com/en-us/windows/experience/fileexplorer/file-explorer-in-windows)中引导选择「此电脑」或「主页」，可另行检查最近文件显示。用新开的窗口验证，保留固定的目录和访问记录。 |
| U03 · P1 | 少看锁屏推荐和状态卡片 | 打开[锁屏个性化](https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-lock-screen-in-windows)，分别检查背景、提示和状态内容。根据 Windows 版本与背景类型展示可用选项，保留锁屏及登录保护。 |
| U04 · P1 | 使用 Win + V，但按需决定是否同步 | 分开设置[剪贴板历史和跨设备同步](https://support.microsoft.com/en-gb/windows/apps/using-the-clipboard)。只需本地历史时不引导开启云同步，工具不读取剪贴板内容。 |
| U05 · P1 | 游戏或演示时减少弹窗 | 在原有通知入口补充[自动勿扰与优先通知](https://support.microsoft.com/en-us/windows/experience/notifications-and-do-not-disturb-in-windows)。分别选择全屏、游戏、指定时段，并检查重要联系人或应用例外，避免全局关闭声音。 |
| U06 · P1 | 重装后检查摄像头和麦克风授权 | 打开[应用权限](https://support.microsoft.com/en-us/windows/apps/app-permissions)检查相机、麦克风、位置。区分设备级、应用级和桌面程序限制，保留会议、录音和语音聊天的必要权限。 |

### 8.5 游戏、显示与多屏

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| G01 · P1 | 笔记本游戏尽量用独显 | 在[图形设置](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11)按应用选择节能或高性能 GPU。只在多 GPU 设备展示对应建议。重装后重新确认游戏路径，提示重启游戏再验证。 |
| G02 · P1 | 调整无边框窗口游戏的表现 | 为适用的 DirectX 10/11 游戏提供[窗口化游戏优化](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11)及单个游戏例外引导。记录修改前后的体验和还原步骤，不承诺所有游戏都能提高帧率。 |
| G03 · P1 | 接回显示器后恢复窗口位置 | 打开[多显示器设置](https://support.microsoft.com/en-us/windows/hardware/display-graphics/how-to-use-multiple-monitors-in-windows)，检查按连接记忆窗口位置及断开后最小化行为。以拔插扩展坞后的窗口位置作为验证结果。 |
| G04 · P2 | 新装系统后 HDR 发灰 | 先确认显示器及 HDR 支持情况，再提供 [Windows HDR Calibration](https://support.microsoft.com/en-us/windows/hardware/display-graphics/calibrate-your-hdr-display-using-the-windows-hdr-calibration-app) 入口。按显示器分别操作，不替换其他屏幕的颜色配置。 |
| G05 · P2 | 一次打开常用软件并恢复窗口布局 | 检测 [PowerToys Workspaces](https://learn.microsoft.com/en-us/windows/powertoys/workspaces)，引导创建办公或开发工作区。没有安装时可转至软件清单，应用布局和系统偏好分开保存。 |

### 8.6 电源、磁盘与网络诊断

| 编号 | 用户目标 | 建议实现与验收 |
| --- | --- | --- |
| T01 · P1 | 查看笔记本电池容量变化 | 通过 [powercfg /batteryreport](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options?view=windows-11) 生成本地报告，对照设计容量与满充容量。台式机、无电池或数据缺失时不生成健康评分。 |
| T02 · P1 | 找出不睡眠或半夜唤醒的原因 | 按[电源诊断命令](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options?view=windows-11)区分阻止休眠的请求、上次唤醒源和唤醒计时器。无数据时显示未知，不自动覆盖驱动请求或禁用设备。 |
| T03 · P1 | 减少不必要的搜索索引 | 引导检查[经典与增强索引](https://support.microsoft.com/en-us/windows/experience/performance-optimization/search-indexing-in-windows)，按需排除编译输出或缓存目录，并确认常用文档仍可搜索。保留 Windows Search 服务。 |
| T04 · P1 | 避免更新占带宽或打断工作 | 分别提供[传递优化限速](https://support.microsoft.com/en-us/windows/deployment/updates-lifecycle/delivery-optimization-in-windows)、[使用时段](https://support.microsoft.com/en-gb/windows/deployment/updates-lifecycle/keep-your-pc-up-to-date-with-active-hours)和[按流量计费连接](https://support.microsoft.com/en-au/windows/experience/connectivity-networking/metered-connections-in-windows)入口。说明限速不覆盖所有手动下载，计费连接可能影响同步。 |
| T05 · P1 | 找出 Wi-Fi 反复断线的时间和原因 | 一键生成[无线网络报告](https://support.microsoft.com/en-us/windows/experience/connectivity-networking/analyze-the-wireless-network-report)，按会话查看断开记录和网卡信息。报告可能包含计算机名、SSID 和设备标识，默认只在本地打开，不自动附到 GitHub Issue。 |
| T06 · P1 | 清理 C 盘前看清会失去什么 | 扩展已有存储感知引导，单列[清理建议和以前的 Windows 安装](https://support.microsoft.com/en-us/windows/experience/storage-filemanagement/free-up-drive-space-in-windows)。明确删除旧安装可能失去系统回退能力。默认只预览，下载目录和旧系统文件均不自动勾选。 |

### 8.7 建议拆分的首批任务

1. **先让备份可核对。** B01、B02、D01、D02、A01 组成重装前检查页。导出后从目标盘重新打开，分别显示可恢复、需手动处理和读取失败的项目。测试断网、目标盘换盘符、无管理员权限及中途取消。
2. **再做驱动和软件入口。** D03、D04、A02 组成装机页。驱动仅打开系统与官方页面，软件安装要逐项确认。测试 WinGet 缺失、来源不可用、同名软件和重复导入。
3. **真实驱动安装单独验收。** D05、D06 在可恢复的测试机验证后再开放。覆盖不匹配硬件、驱动排名较低、取消提权、需要重启和回退不可用。首批排除固件、BIOS 和启动存储控制器的自动安装。

**实现时可先验证的系统接口**

| 场景 | 技术入口 | 如何判定结果 |
| --- | --- | --- |
| D01 异常设备 | [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) 的 `/enum-devices /connected /problem`，按需查看 `/deviceids` 和 `/drivers` | 根据系统版本探测参数支持情况。只读查询失败时提供设备管理器入口，结果显示「未知」。 |
| D02 导出驱动 | `pnputil /export-driver` 选定驱动包，或 `Export-WindowsDriver` 导出第三方驱动 | 核对导出文件以及对应设备，单独列出网卡是否有可用备份。 |
| A01、A02 恢复软件 | `winget export` 生成清单，按用户选择使用精确 ID 和来源安装，或核验清单后使用 `winget import --no-upgrade` | 执行后重读应用清单。精确版本缺失时让用户选跳过或改用可用版本。 |
| T02 电源诊断 | `powercfg /requests`、`powercfg /lastwake`、`powercfg /waketimers` | 分别列出当前请求、最近一次唤醒和已计划的唤醒，避免将记录直接判定为故障。 |
| T05 无线诊断 | `netsh wlan show wlanreport` | 检查报告是否生成，再提供打开位置。无无线适配器时说明不适用。 |

### 8.8 所有新增项共用的规则

- **保持轻量。** 检测、清单编辑和已有功能可离线使用。访问厂商站点、查询软件源或下载时再说明联网需求。厂商工具不随本项目捆绑分发。
- **明确操作类型。** 区分只读检测、打开设置、可撤销修改和安装任务。只读时不提权，确有需要时对单个动作申请权限。安装独立于普通偏好批量应用，不承诺通用一键撤销，不自动重启。
- **兼容已有清单。** 沿用稳定的设置 ID 与 JSON v1 偏好格式。软件与驱动分别使用带版本号的独立清单，导入时核对来源与字段。只接受数据，不接受任意命令、脚本、外部启动参数或远程安装地址。
- **延续双语体验。** 每项提供中英文名称、说明、风险、失败原因和别名。两种语言下均测试「网卡没驱动 / missing Wi-Fi driver」「自动唤醒 / last wake」「软件补装 / restore apps」及混合搜索。
- **验证系统差异。** 按[微软设置 URI 文档](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app)核对跳转。例如图形偏好用 `ms-settings:display-advancedgraphics`，传递优化用 `ms-settings:delivery-optimization`。入口不可用时显示可操作的手动路径，手动确认后才计为完成。
