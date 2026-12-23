# 发布手册 · Release playbook

[版本记录](../CHANGELOG.md) · [中英文发布正文](RELEASE-NOTES.md) · [录制指南](DEMO.md) · [第三方许可](../Notices/NOTICE.txt)

## 首次建仓 · First publication

建议仓库名 `zhong23e/VoxH`。只上传经过审查的 `*-source.zip` 解压后的仓库内容，包含 `.github` 和 `.gitignore`。安装目录、旧版本备份、模型、测试报告、语音素材和本地用户配置均留在仓库外。以后在同一份 Git 工作树上维护。仓库首页默认简体中文，英文入口为 [README.en.md](../README.en.md)。

Start from the reviewed source archive, including dotfiles. Keep installed binaries, models, personal data, recordings and test outputs out of Git. Use one tracked checkout for maintenance.

- **About**　Real-time voice typing for Windows. Type while you speak. Bring your own key or run offline.
- **Topics**　`windows` · `dictation` · `speech-to-text` · `voice-typing` · `asr` · `offline` · `dotnet` · `csharp`
- **Social preview**　GitHub Settings → General → Social preview，上传 [1280 × 640 PNG](brand/social.png)。README 自动切换浅色和深色横幅。重新生成素材用 `python tools/brand.py`，需要 Playwright、Edge 和 Segoe UI。
- **Security**　启用 Private vulnerability reporting。确认 Actions 默认为只读，分支保护要求 Windows 测试通过。Enable private vulnerability reporting and require the Windows check on protected branches.
- **Beta**　先发布预览版。公开下载链接依赖精确标签 `vX.Y.Z` 和文件名，预发布也用同一标签。Do not replace assets in place after publication.

## 日常发布 · Routine

请从干净工作树开始。打包需要 Git、PowerShell 7 和[构建环境](BUILD.md)。完整包额外需要经过审查的 Balanced 模型，摘要在 [Balanced.sha256](../tools/Balanced.sha256)。实际模型有更新时，先核对来源、转换流程、许可和混合测试，再更新摘要。

1. 下一版先运行 `.\tools\Set-Version.ps1 -Version X.Y.Z` 预览，确认后加 `-Apply`。更新 CHANGELOG、版本正文和截图。For the first release use the existing version. For later releases preview the version update, apply it and review the diff.
2. 运行以下脚本。它会将允许发布的文件导出到全新目录，从该源码压缩包重建两个版本，执行测试、打包、校验并验证安装。默认拒绝覆盖已有产物。Run the build below with an approved model. No release is uploaded by this command.

```powershell
.\tools\Check-Project.ps1
.\tools\Prepare-Release.ps1 -ModelDir 'D:\Apps\VoxH\current\Offline\Balanced'
.\tools\New-Draft.ps1
```

3. 验收 `release/public-vX.Y.Z` 的六个文件，比较两份 README 的链接、用户界面版本和校验清单。`tools/Prepare-Release.ps1 -SourceOnly` 可仅导出源码。CI 使用模拟服务，不需要任何密钥，上传的 Lite 预览包仅供测试。Review all six files. CI artifacts are test builds.
4. 在另一台干净 Windows x64 上测试安装、登录启动、卸载和回滚。核对真实中文输入法、浏览器、聊天输入框、终止后无补字、断网接续及离线进程退出。Test a clean Windows machine, real IME, editor compatibility, stop behavior and offline recovery.
5. 公开前由维护者确认发布范围，提交并推送已审查的代码和 `vX.Y.Z` 标签。确保远端标签指向本地 HEAD。以下命令需要已登录 GitHub CLI，**仅在确定要上传时运行**。未加 `-Upload` 时只做本机检查。

```powershell
.\tools\New-Draft.ps1 -Upload
```

6. GitHub CLI 会向 `zhong23e/VoxH` 上传六个文件并生成未发布的预发布草稿。检查标签、说明、包名、隐私和下载内容，手动决定何时公开。发布后用新的 Windows 账户复测两个 README 的下载和 Agent 安装。The explicit upload creates a [draft](https://cli.github.com/manual/gh_release_create). Review before manually publishing. Check the real public links afterwards.

## 标签构建工作流 · Tag build workflow

为满足 SignPath Foundation「仅对可验证 CI 构建产物签名」的技术要求，仓库提供只读权限（`contents: read`）的发布构建工作流 [`.github/workflows/release.yml`](../.github/workflows/release.yml)，所有第三方 Action 均与 [`windows.yml`](../.github/workflows/windows.yml) 一致钉住 commit SHA。

- **触发方式**　推送与三个 `.csproj` 中 `<Version>` 完全一致的 `v*.*.*` 标签（如 `v5.0.1`）时自动运行；也可在 GitHub Actions 页面选择 **Release Build → Run workflow**（`workflow_dispatch`）手动触发构建自检。若 Git 标签与 `.csproj` 的 `Version` 不一致，工作流会立即报错退出，防止签错版本。
- **构建步骤与产物位置**　工作流在 `windows-2022` 上先运行 `tools/Check-Project.ps1` 及元数据校验，再执行 `build.ps1 -Lite -Test -Package`，随后安装与 `src/VoxH.csproj` 一致钉住 `1.2.161` 版本的 Velopack `vpk` 工具打包安装程序和便携包，并按 `Prepare-Release.ps1` 相同格式（小写哈希 + 两个空格 + 文件名）生成校验清单。构建完成后，在对应运行记录底部的 **Artifacts** 下载 `VoxH-X.Y.Z-lite-ci`，内含：
  - `VoxH-X.Y.Z-Lite-Setup.exe`（基于 Lite 构建产物的 Velopack 安装程序）
  - `VoxH-X.Y.Z-Lite-Portable.zip`（基于 Lite 构建产物的 Velopack 便携压缩包）
  - `VoxH-X.Y.Z-Lite-win-x64.zip`（`build.ps1 -Lite -Test -Package` 产出的纯便携包）
  - `SHA256SUMS.txt`（覆盖上述全部上传产物的 SHA-256 校验文件）
- **手动签名批准与手动发布 Release**　该工作流只上传 Actions 构件，**绝不自动创建或公开 GitHub Release**。接入 SignPath 后，**每次签名均须由审批人在 SignPath 后台手动批准**；发布 GitHub Release 仍由维护者在完成签名、校验与实机核验后手动上传并决定何时公开（见 [代码签名策略](CODE-SIGNING.md)）。
- **完整离线版的 CI 构建限制**　完整离线版依赖的 `Balanced` ONNX 模型文件（校验值见 [`tools/Balanced.sha256`](../tools/Balanced.sha256)）不在 Git 仓库中，不可将模型塞入仓库，也不伪造缺模型的“完整版”。因此当前 CI 产出的均是基于仓库纯源码 Lite 构建的可签名安装包形态；包含 `VoxH.Offline.exe`、上游原生库与 `Balanced` 模型的完整离线版仍按上文「日常发布」在本机通过 `tools/Prepare-Release.ps1` 构建，其二进制来源与签名范围问题留待提交 SignPath 申请时说明。

Push a matching `vX.Y.Z` tag (or run **Release Build** manually via `workflow_dispatch`) to build signable packages in GitHub Actions on `windows-2022`. Tag mismatches against `<Version>` fail immediately. Download `VoxH-X.Y.Z-lite-ci` (`VoxH-X.Y.Z-Lite-Setup.exe`, `VoxH-X.Y.Z-Lite-Portable.zip`, `VoxH-X.Y.Z-Lite-win-x64.zip`, and `SHA256SUMS.txt`) from the workflow run's **Artifacts** section. The workflow never publishes a GitHub Release automatically, and every SignPath signing request requires manual approval. Because the `Balanced` offline model weights are not stored in Git, CI packages the pure-source Lite build; full offline packages are still built locally and their provenance boundary will be clarified in the SignPath application.

## 5.0 本地核验 · Local review

- 默认不签名。已配置当前用户签名证书和 SignTool 时，可向构建或打包脚本传入 `-CertificateThumbprint`。先校验签名者，再生成发行校验清单。签名路径需要独立验收。
- 运行 `.\tools\New-WinGetManifest.ps1 -Validate` 生成完整便携包的本机清单并调用 WinGet 检查。清单引用未来公开的下载地址。通过本机验证不代表可在线安装或已提交。
- 用完整版运行 [长测、控件及本地接续](BUILD.md)，中英文设置使用隔离示例。源码包只放文档截图和演示 GIF。视频、字幕、真实配置、调试目录与证书文件均留在包外。

Signing is optional via `-CertificateThumbprint`. Verify the signer before computing final hashes. Generate and validate a local WinGet manifest with the command above, then verify public URLs separately after publication. Keep recordings, credentials, user profiles and signing material outside distribution archives.

## 发布边界 · Distribution

- 完整版和 Lite 随包附带 MIT 及第三方声明。尚未配置代码签名证书。签名应先于生成最终 SHA-256。Keep license notices. If signing is introduced, sign before computing release checksums.
- 默认更新源是本地 Updates。发布 GitHub Release 不会让已安装副本自动升级。可在可信渠道另行配置 `build.ps1 -UpdateFeed`，保护更新包和清单。Publishing a release does not opt installed users into a remote update feed.
- 暂时没有维护者私密报告通道时，先开放该渠道再接收敏感细节。若有错误包，撤下受影响下载、公开说明并以新版本发布修复。Never request API keys or raw recordings in issues.
