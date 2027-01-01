# 贡献指南 / Contributing

欢迎提交问题、翻译、测试与设置项。版本状态统一记录在 [ROADMAP.md](ROADMAP.md)。请描述具体使用场景，附系统入口与官方依据，并说明结果来自模拟测试、只读探测还是实机修改。

Include the use case, Windows settings path, official reference, tested build and limitations. Distinguish simulated tests, read-only probes and actual changes. Keep exported IDs stable. Provide both Simplified Chinese and English text and search aliases.

## 在本地开始 / Local setup

在 Windows 11 x64 安装 .NET 10 SDK 和 PowerShell 7。从仓库根目录执行下列命令。测试数据放在临时目录或被忽略的 `artifacts` 中。

```powershell
dotnet build Win11SetupKit.slnx -c Release -warnaserror
dotnet test tests/SetupKit.Tests -c Release --no-build
New-Item -ItemType Directory -Force -Path artifacts
dotnet run --project tests/SetupKit.Smoke -c Release --no-build -- "$PWD\artifacts"
dotnet run --project tests/SetupKit.Smoke -c Release --no-build -- "$PWD\artifacts" --driver-validation
```

Both WPF runs use simulated settings and driver actions. Read-only probes may report unavailable hardware. Use [the compatibility matrix](docs/COMPATIBILITY.md) for physical tests. Run [the release checks](docs/RELEASE.md) before preparing a package.

## 示例 · 验证一个手动项 / Example manual entry

以现有 `apps.startup` 为例，先验证这条路径，再换成新项目的稳定 ID。无需复制已有条目。

1. **登记入口**　查看 [Catalog.cs](src/SetupKit.Core/Catalog.cs) 的 `new("apps.startup", "FilesPage", "\uE8A7", "startupapps", [])`。新项使用唯一 ID、已有分类和图标，参照[微软设置页列表](https://learn.microsoft.com/windows/apps/develop/launch/launch-settings-app)选择固定页面。最后一个空数组代表无自动写入选项。若需要手动目标，另传 `Goals`，并在 [Guide.cs](src/SetupKit.Core/Guide.cs) 处理策略和版本差异。清单中只接受已登记的值。
2. **补齐语言**　同时编辑 [Strings.resx](src/SetupKit.Core/Strings.resx) 和 [Strings.en.resx](src/SetupKit.Core/Strings.en.resx)。为同一 ID 填写 `.Title`、`.Hint`、`.Steps`、`.Keywords`。写清步骤、副作用和恢复方式，关键字包含用户叫法。保持格式参数编号对应。界面用 `Ui.` 资源和动态主题画刷。
3. **验证搜索与行为**　在 [KitTests.cs](tests/SetupKit.Tests/KitTests.cs) 的 `SearchBothLanguages` 添加中、英、混合查询。新增条目时核对并更新分类计数、总数、[WPF 初始状态](tests/SetupKit.Smoke/Program.cs) 和对应的导航测试。检查打开页面不会自动标记完成。诊断工具使用 [BackupTopic](src/SetupKit.Core/Backup.cs) 的主题表及 `Ui.<Code>`、`Ui.<Code>Hint`、`<Code>.Search`。
4. **运行测试**　以下命令验证示例。再执行上面的完整回归。用应用在两种语言下分别搜索 `startup apps` 和 `启动`，确认主题切换、详情展开与清单导入导出。

```powershell
dotnet test tests/SetupKit.Tests -c Release --filter FullyQualifiedName~SearchBothLanguages
```

For a manual entry, follow `apps.startup` through the catalog, the two resource files and the search tests. Keep `Options` empty. Test mixed-language queries, navigation, checklist round trips and both themes. Update count assertions when adding entries.

## 修改系统的项目 / System changes

- 在 Core 定义允许值、差异与预览。在 Windows 层实现读取、写入及恢复。导入文件仅提供数据，禁止据此拼接命令、脚本或启动路径。保留旧的 JSON v1 清单兼容性。
- 用模拟 `ISettings` 验证快照失败时不写入、重复应用不多写、权限不足、外部值变化、中断恢复、读回不符和撤销。若不能可靠恢复，请先提供手动指引。
- 真实写入与恢复仅在授权且可还原的测试机上执行。普通模式不得开放未验收的驱动安装。请勿提交本机历史、真实个人目录、凭据或未经处理的诊断文件。

Use mocks for change detection, failure, retry and undo. Verify real writes only on authorized, recoverable test systems. Never include personal data, raw diagnostics or signing credentials in a pull request.
