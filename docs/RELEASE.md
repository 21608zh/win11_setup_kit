# 稳定版发布流程 / Stable release process

目标产物为 `Win11SetupKit-v<版本>-win-x64.zip` 和同名的 `.zip.sha256`。开发版本进度只写入 [ROADMAP.md](../ROADMAP.md)。构建、创建草稿和公开发布是三个独立步骤。

## 本地检查 / Local validation

1. 在干净的 Windows x64 工作副本中，确认 `Directory.Build.props` 的三段版本、应用清单的四段版本和 ROADMAP 顶部版本一致。界面从程序集读取版本。核对 [兼容性矩阵](COMPATIBILITY.md) 和本次未验证范围。
2. 安装 .NET 10 SDK 与 PowerShell 7，仓库根目录执行下列命令。将示例标签替换为目标版本。

```powershell
./scripts/release.ps1 -Tag v1.0.0
./scripts/verify-package.ps1
```

3. 发布脚本会检查版本、本地文档链接、编译警告、单元测试、常规和驱动验证模式的模拟 WPF 测试，再生成自包含便携包。打包脚本会调用校验脚本。若依赖升级改变第三方许可文件，请审阅并同步更新允许的清单。构建或任何校验失败时停止分发。
4. 核对 `artifacts` 中 ZIP、校验文件、EXE 版本、x64 架构和 Authenticode 状态。校验脚本逐文件对比 ZIP 和本地构建，拒绝缺失、重复、额外、空白或内容变化的条目。不要将整个 artifacts 目录作为资产上传。
5. 在可还原的干净系统离线启动解压后的 EXE，测试中英文搜索和切换、导入旧清单、预览、重复应用、读回及撤销。记录系统版本和实际结果。核对普通模式没有驱动安装入口。保留上个版本及对应校验文件，发现回归时暂停公开发布并说明影响范围。

Run the commands above from the repository root. They check version consistency, local documentation, both WPF modes and package contents. Verify the extracted build on a clean Windows 11 x64 system before publishing.

## GitHub 草稿 / GitHub draft

- [Windows 工作流](../.github/workflows/windows.yml) 对推送和 PR 运行同一脚本。默认只读，只上传本次生成的 ZIP 与 SHA-256 构建产物。版本标签必须与项目一致。
- 维护者完成审核后，可在已存在的版本标签上[手动触发工作流](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#workflow_dispatch)，勾选 `draft`。仅草稿任务取得写权限。它下载同一次构建的产物，复核摘要并调用 [gh release create](https://cli.github.com/manual/gh_release_create) 的 `--draft --verify-tag`，不会自动公开。已有同名发布时需人工核对。
- 在 GitHub 草稿中补充更新内容、支持范围、签名状态、校验值、已知限制及恢复方法。核对标签指向的提交、两份资产和实测记录，再由维护者决定公开。不要替换已公开标签下的二进制文件，修复请使用新版本。

Only a manual dispatch on an existing matching version tag with `draft` enabled can create a draft. Review the commit, assets, hashes, limitations and recovery notes before publishing manually.

## 架构与签名 / Architecture and signing

**ARM64**　[.NET 单文件发布](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview)按目标架构生成。以下命令仅供交叉编译评估。测试包存放在独立目录，不进入 x64 发行物。参照 [Windows on Arm](https://learn.microsoft.com/windows/arm/overview) 区分原生进程和模拟进程。验证要求见兼容性矩阵。

```powershell
dotnet publish src/SetupKit.App -c Release -r win-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/evaluation/win-arm64
```

**Authenticode**　默认构建未签名，工作流无需证书。SHA-256 可核对字节一致性，无法确认发布者身份。未来启用签名时，在受保护的发布环境使用受信任的代码签名证书或托管服务。不得将私钥、口令或证书包提交到仓库。

- 在单文件发布完成后、生成 ZIP 前使用 [SignTool](https://learn.microsoft.com/windows/win32/seccrypto/signtool) 以 SHA-256 签名并添加可信 RFC 3161 时间戳。执行 `signtool verify /pa /v` 并核对预期发布者。签名后不可重新 publish 覆盖 EXE。
- 用签名后的 EXE 重新生成 ZIP 和摘要，运行 `./scripts/verify-package.ps1 -RequireSignature`。该选项要求有效签名和时间戳，发布者身份需另行核对。同步更新工作流的签名要求、草稿文案和 README。当前流程不加载证书、不执行签名。

The default x64 package is unsigned. ARM64 is a build evaluation only. A matching SHA-256 digest does not identify the publisher.
