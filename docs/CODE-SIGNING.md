# 代码签名策略 · Code signing policy

> 状态：正在准备申请 SignPath Foundation 免费开源签名。获批并完成配置之前，发布包仍未签名。
>
> Status: preparing an application to SignPath Foundation. Release packages remain unsigned until it is approved and configured.

获批后适用声明 / Attribution once approved: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## 开源许可与合规 · Open-source license and compliance

- 本项目全部自有源码均采用 OSI 批准的 [MIT 许可证](../LICENSE)，无商业双重许可，不包含任何专有或闭源组件。第三方开源依赖及其许可声明见 [Notices/NOTICE.txt](../Notices/NOTICE.txt)。
- 项目维护者遵守 SignPath Foundation 的使用条款与行为准则，若有安全或合规核查请求将积极配合溯源。
- All VoxH source code is released under the OSI-approved [MIT License](../LICENSE) without commercial dual-licensing or proprietary components. Third-party open-source notices are listed in [Notices/NOTICE.txt](../Notices/NOTICE.txt). Project maintainers comply with the SignPath Foundation terms and Code of Conduct and cooperate with any compliance investigation.

## 签名范围与构建来源 · What is signed and build provenance

- 只签名本仓库源码经 GitHub Actions 发布构建工作流 [`.github/workflows/release.yml`](../.github/workflows/release.yml) 可验证自动构建出的 VoxH 自有程序（`VoxH.exe`、`VoxH.Settings.exe`）及其安装包（`Setup.exe` 与便携压缩包），绝不签名开发者本机手工构建产物，也不重签第三方上游二进制文件（如 `onnxruntime.dll`、`sherpa-onnx-c-api.dll` 或 WebView2 组件）。
- 完整离线版所需的 `Balanced` ONNX 模型文件（摘要见 [`tools/Balanced.sha256`](../tools/Balanced.sha256)）不在 Git 仓库中，因此当前 CI 工作流仅从仓库纯源码构建 Lite 版可签名产物（`VoxH-<version>-Lite-Setup.exe`、`VoxH-<version>-Lite-Portable.zip`、`VoxH-<version>-Lite-win-x64.zip` 及 `SHA256SUMS.txt`）。本地通过 `tools/Prepare-Release.ps1` 构建的完整离线版不使用该证书签名，其二进制构建来源与签名范围将在提交申请时说明。
- 工作流仅上传 Actions 构件，不自动创建或公开 GitHub Release；每次签名请求与每次 Release 发布均须由审批人手动审查并批准。
- Only VoxH binaries (`VoxH.exe`, `VoxH.Settings.exe`) and packages built verifiably from this repository by GitHub Actions ([`.github/workflows/release.yml`](../.github/workflows/release.yml)) are eligible for signing. Local developer builds and upstream third-party binaries are never signed with this certificate.
- Because the `Balanced` offline ONNX model weights ([`tools/Balanced.sha256`](../tools/Balanced.sha256)) are kept outside the Git repository, CI currently builds and packages the pure-source Lite edition (`VoxH-<version>-Lite-Setup.exe`, `VoxH-<version>-Lite-Portable.zip`, `VoxH-<version>-Lite-win-x64.zip`, and `SHA256SUMS.txt`). Full offline packages built locally remain outside CI signing scope unless moved to verifiable CI provenance and approved by SignPath.
- The CI workflow never publishes a GitHub Release automatically. Every signing request and every release requires manual review and approval by an Approver.

## 团队角色 · Team roles

| 角色 / Role | 成员 / Members |
| :--- | :--- |
| 作者、提交者与审查者 / Authors, committers and reviewers | [zhong23e](https://github.com/zhong23e) |
| 审批人 / Approvers | [zhong23e](https://github.com/zhong23e) |

外部贡献者的每个拉取请求都须经上述成员审查后才能合并；发布标签 `v*.*.*` 仅由维护者在已审查提交上创建，并由 CI 强制核对与 `.csproj` 版本号完全一致。所有成员的 GitHub 和 SignPath 账号均启用多因素认证（MFA）。

Every pull request from outside contributors is reviewed by a team member before merging. Release tags (`v*.*.*`) are created only on reviewed commits and verified against the project `<Version>` in CI. All members enforce multi-factor authentication (MFA) on both GitHub and SignPath.

## 隐私 · Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

除非用户主动选择，VoxH 不向其他网络系统发送信息：

- 仅本地模式下，音频只在本机处理。
- 云端模式只把音频发送给用户自己选择并填写密钥的识别服务（千问、豆包、Deepgram 或自定义服务），各服务的数据处理遵循其自身隐私政策。
- 备用云端、千问热词上传、GitHub 更新检查均默认关闭，可随时在设置中关闭。

详见 [隐私与安全](../SECURITY.md)。Details: [Privacy and security](../SECURITY.md).

## 系统行为与卸载 · System behavior and uninstall

- VoxH 以当前普通用户权限运行与安装，不请求管理员提权，不安装内核驱动或系统级后台服务。运行期间接管听写快捷键（如 `Win + H`），退出托盘引擎即刻恢复系统默认听写；登录自启动默认关闭，仅在用户开启时写入当前用户启动项。
- 安装版通过 Windows「已安装的应用」卸载；便携版退出后删除程序文件夹即可。详见 [升级、卸载与恢复](INSTALL.md)。
- VoxH installs and runs under the current standard Windows user without administrator elevation, drivers, or system services. Dictation hotkeys (`Win + H`) are active only while the tray engine is running and are released immediately on exit; login startup is off by default. Installed builds are removed from Windows **Installed apps**; portable builds can be removed by deleting the folder after exiting. See [Upgrade, remove and restore](INSTALL.md).
