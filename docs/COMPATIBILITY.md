# Win11 Setup Kit 兼容性矩阵 / Compatibility matrix

**发布目标为 Windows 11 客户端 x64。** 便携版自带 .NET 10 桌面运行时，普通启动使用当前用户权限。请在「系统诊断」搜索 `便携包` 查看版本、Windows 构建、系统架构与进程架构。「符合目标」只表示平台条件匹配。它无法证明某台电脑上的每项功能都已通过测试。

**Target platform — Windows 11 client, x64.** The portable build includes the .NET 10 desktop runtime. Search for `portable package` under Diagnostics. A platform match does not certify individual devices, drivers or policies. The package is unsigned. Normal mode keeps network driver installation disabled.

## 系统与架构

| 环境 | 验证依据 | 使用范围和限制 |
| --- | --- | --- |
| Windows 11 专业版 x64，构建 26300.10251 | 本机只读检查及 x64 便携应用启动和退出 | 当前用户环境。未在此机写入设置、移动目录或安装驱动 |
| Windows 11 x64，构建 22000、22621、26100 | 模拟不同版本的界面与策略分支 | 用于核对专注助手、图形选项及锁屏等差异。未逐版完成实机回归 |
| 干净的家庭版、专业版 x64，无预装 .NET 桌面运行时 | 待独立系统验证 | 核对离线首次启动、导入旧清单、预览、应用、读回、注销后恢复 |
| ARM64，包括 x64 模拟运行 | 原生 win-arm64 交叉编译及 PE 架构检查，平台识别用模拟数据测试 | 暂无稳定包。需实测 P/Invoke、Shell、WinGet、显示和驱动。VC++ 助手仅识别 x86、x64 应用 |
| Windows 10、Windows Server、其他架构 | 非目标系统 | 构建号不能单独区分客户端和服务器。系统类型未知时请手动核对 |

## 按功能核对

| 场景 | 已覆盖 | 仍需实机核对 |
| --- | --- | --- |
| 7 项自动设置 | 本机只读探测电源、鼠标、声音、文件显示。无电池回退。模拟写入、读回、冲突和撤销 | 笔记本 AC/DC、受管设备、注销和重启后的恢复 |
| 目录与清单 | 六个目录只读定位。临时目录与模拟故障测试。JSON v1 导入及未知项跳过 | OneDrive 重定向、断电、跨卷、权限及大文件。迁移前独立备份 |
| 驱动、软件与运行库 | 模拟设备匹配、签名状态、软件预览和取消。普通模式隐藏 D05 安装 | 仅在授权可还原测试机验证安装、回退和重启。用真实游戏核对旧组件 |
| 电池、网络与存储 | 模拟趋势和异常报告，容量预览及脱敏检查 | 笔记本、多语言命令输出、Wi-Fi 会话及管理员授权 |
| HDR 与工作区 | 本机单屏 HDR 状态、未发现 PowerToys。模拟多屏拔插和软件草稿去重 | 混合 HDR/SDR 显示器的颜色配置、不同 PowerToys 版本的布局恢复 |
| 界面与发布校验 | 模拟中英文切换、混合搜索、深浅色、窄窗口、校验值不符与取消 | 多屏 DPI 切换、读屏软件和不同 Windows 显示语言 |

## 如何复测 / How to report a result

1. 用 `winver` 和「设置 → 系统 → 系统信息」记录版本、构建与架构，注明是否虚拟机、设备类型、语言、缩放和权限。保留版本与应用架构，移除计算机名、用户及设备标识。
2. 先用普通账户复现。真实修改仅在授权测试机或可还原的虚拟机验证。测试自动项时记录原值、应用、再次应用、撤销及恢复后的读回。无法恢复时停止后续写入。
3. 在「系统诊断」搜索 `兼容性报告`，核对预览后再导出。提交时附操作步骤、预期与实际结果。不要上传驱动包、Wi-Fi 原始报告、密钥或完整个人路径。

Include the build, architectures, environment, reproduction steps and expected versus observed behavior. Review the redacted compatibility report before sharing it. Use a disposable test environment for changes and recovery tests.
