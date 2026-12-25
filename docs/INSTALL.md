# 安装与排查 · Install and troubleshoot

[简体中文](../README.md) · [English](../README.en.md) · [Releases](https://github.com/zhong23e/VoxH/releases)

| 文件 / Asset | 适用场景 / Best for | 启动 / Open |
| --- | --- | --- |
| `*-Setup.exe` | 常规安装，含模型 / Standard install with offline model | 运行安装向导 / Run Setup |
| `*-win-x64.zip`（无 Lite） | 完整便携版 / Full portable | 完整解压，打开根目录 `VoxH.exe` / Extract all, open the top-level executable |
| `*-Lite-win-x64.zip` | 云端或自建本机服务 / Cloud or local server | 解压后打开 `VoxH.exe` / Extract all and run |
| `*-source.zip` | 开发 / Development | [构建 / Build](BUILD.md) |

安装程序与两个 ZIP 均为 Windows x64。便携版仍将设置保存在当前 Windows 账户中。请勿同时运行多个版本。完整便携版请保留 `current` 目录及同级文件。尚无代码签名，遇到安全警告请核对来源和发布者，不要关闭系统安全保护。

All three builds target Windows x64. Portable builds still save settings in your Windows user profile. Keep the complete directory tree, including `current` for full portable. Run one version at a time. Binaries are unsigned. Check provenance before opening them and keep Windows protections enabled.

## 首次试写 · First dictation

- 完整版选本地听写即可免密钥使用。Lite 需要云端服务或自建本机服务，可从引导页打开完整版下载页。引导最后一步可选择登录后静默启动。
- **设备与用量** 中选择跟随系统或指定一支麦克风。点击 **测试麦克风** 可试用尚未保存的选择，声音只在本机检测，可随时停止。打开重连后，指定设备短暂断开会在原设备上重试三次。超时后重新连接或更换设备，再按 Win + H。跟随默认设备时会重新加载相应增益、降噪和静音时限，云端拾音距离在下一段生效。
- **输入与标点** 新增「仅句中逗号」。逗号在后文出现后写入，其他常见自动标点会被过滤。手动更改标点开关会退出这个预设。自动标点依赖识别结果，搜索框可能使用更精简的规则。

The full edition works offline without a key. Lite requires a cloud service or a local server. Its setup guide links to the full edition. Choose whether to run at sign-in on the last step.

- In **Devices & usage**, follow the default or pin a microphone. With reconnect enabled a pinned device gets three retries on that same device. Default changes reload capture settings. Cloud distance settings take effect on the next segment.
- In **Text & punctuation**, choose Inner commas to hold a comma until more words arrive and filter other common automatic marks. Changing a punctuation switch leaves this preset. Results depend on the recognizer and search fields may apply stricter rules.

## 5.0 安装与升级 · Install and upgrade

5.0.1 为当前正式公开版，安装包未签名。请从 [v5.0.1](https://github.com/zhong23e/VoxH/releases/tag/v5.0.1) 下载，并核对校验清单与程序来源。完整便携版本地安装示例在存放 ZIP、清单和脚本的文件夹运行，目标目录需为新目录。

5.0.1 is the current official public release. Packages are unsigned. Download v5.0.1 from GitHub Releases and check the matching manifest and provenance. From the folder containing the helper, ZIP and checksums, extract to a new destination.

~~~powershell
.\Install-VoxH.ps1 -Edition Portable -SourceDirectory . -Destination 'D:\Apps\VoxH-5-test'
~~~

- 升级时结束听写，保存草稿并退出设置、托盘及离线进程。备份旧程序和本机配置。一次更新整个版本，包括引擎与设置，避免统计通信不兼容。
- 同一 Windows 用户继续使用原配置、词典和账号。4.x 服务统计可以沿用，分账号历史从 5.0 开始积累。旧版重新保存可能丢弃新版字段。不要用旧配置直接覆盖新设置。
- 在「设备与用量 → 版本与下载」检查 GitHub，选择稳定版或包含预览版。检查默认关闭。下载包按长度和 SHA-256 核对，保留原文件名，目标不能已存在。更新失败时当前程序仍可用。
- 回退可用已核验的旧版备份，或手动下载旧版完整便携包。解压到新目录，退出当前程序，启动旧版，检查登录启动指向。安装更新源独立于 GitHub 下载。

Quit dictation and save drafts first. Back up the application and private settings. Replace the complete engine and Settings pair. Existing preferences and per-service counters remain usable. Per-account data starts with 5.0. Older builds can discard newer fields when saving.

In **Devices & usage → Releases & downloads**, choose stable or include previews. Startup checks are opt-in. Keep the suggested filename in an unused location. VoxH verifies length and SHA-256 and leaves activation to you. To go back, quit both processes, start a verified older copy from a separate folder and check its startup shortcut. The installation feed runs independently.

## 下载并校验 · Download and verify

在可信的源码副本根目录打开 PowerShell，以下命令任选其一。脚本默认下载与该副本匹配的标签版本。安装到新的用户目录，不更改执行策略。`-Launch` 才会启动应用或交互式安装程序。没有指定 `-Launch` 时会显示本地文件路径。

Run one command from a trusted project checkout. The script uses the release tag matching that checkout. It writes to a new per-user directory and prints the result. Only `-Launch` starts an app or interactive installer.

```powershell
.\tools\Install-VoxH.ps1 -Edition Portable -DesktopShortcut -Launch
.\tools\Install-VoxH.ps1 -Edition Lite
.\tools\Install-VoxH.ps1 -Edition Setup -Launch
.\tools\Install-VoxH.ps1 -Edition Portable -DownloadOnly
```

- 默认路径 / Default location　`%LOCALAPPDATA%\Programs\VoxH-Portable-<version>` or `VoxH-Lite-<version>`. Setup downloads to `VoxH-Downloads-<version>` and manages its own installation.
- 自选目录 / Custom destination　`-Destination "D:\Apps\VoxH-test"`. Target must not exist. Installation and checksum staging stay on the same volume.
- 离线安装 / Local assets　`-SourceDirectory "D:\Downloads\VoxH-release"`. Place the original release asset and its matching `*-SHA256SUMS.txt` in the same trusted folder.
- 已存在快捷方式 / Existing shortcut　省略 `-DesktopShortcut` 即可保留原快捷方式。Omit this option to leave the shortcut intact.
- 若脚本被本机策略禁用，请改用手动下载。If scripts are restricted, use the manual steps above.

手动校验时，在下载目录运行下列命令，将输出与同一版本清单中同名文件的 64 位摘要完整比对。校验能发现下载损坏，不能代替发布者签名。
For manual verification, compare all 64 hex digits against the exact filename in the release manifest. A checksum from the same source checks integrity, not publisher identity.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\VoxH-5.0.1-win-x64.zip
```

## 首次试用 · First run

1. [安装 .NET 8 Desktop x64](https://dotnet.microsoft.com/download/dotnet/8.0) 和 [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)（如缺失）。Install missing runtimes.
2. 选「本地听写」或[配置云端](PROVIDERS.md)。Choose local or cloud. Lite requires a working provider.
3. 允许 Windows 桌面程序使用麦克风。点击记事本正文后按 Win + H。Allow microphone access for desktop apps. Focus Notepad, then press Win + H. Press again to stop.
4. 按需在「听写与快捷键」打开登录后静默启动。关闭设置端不影响引擎。Auto-start is optional. Close settings to keep using the tray engine.

## 常见问题 · Troubleshooting

| 现象 / Symptom | 操作 / Try |
| --- | --- |
| 下载 404 / Missing release | 检查标签是否已公开，未发布可[本机构建](BUILD.md)。Check the published tag or build locally. |
| Win + H 无反应 / Shortcut inactive | 检查托盘图标，右键重新连接 Win + H。Look for the tray icon and reconnect the shortcut from its menu. |
| 在某个软件无法输入 / One editor fails | 先在记事本测试，记录应用版本、输入框类型及是否以管理员身份运行。Try Notepad and note any privilege difference. Avoid enabling compatibility mode for sensitive apps. |
| 没有最后几个字 / Last words missing | 停止会丢弃迟到结果。等文字出现再停止。Wait for the words to appear before stopping. |
| 无声音或无输出 / No text | 检查 Windows 麦克风权限，在「设备与用量」看输入设备和诊断。Check the microphone and run diagnostics. Verify the provider region and quota for cloud use. |

## 升级、卸载与恢复 · Upgrade, remove and restore

便携版换目录前，在旧版中关闭登录启动并保存，然后退出设置和托盘引擎。解压至新目录，先试写再启用登录启动。未通过验证时退出新版并重新打开旧目录。安装版请通过 Windows 已安装的应用卸载。便携版退出后可移除程序文件夹和自己创建的快捷方式。不要将个人目录 `%LOCALAPPDATA%\ZhongVoice` 上传到仓库。

Before moving a portable copy, disable sign-in startup in the previous version. Quit settings and the engine. Test a fresh folder before enabling startup again. Keep the previous folder for rollback. Use Windows Installed Apps for Setup, or remove the closed portable app and its shortcut. Treat the user data folder above as private. Quitting the tray engine releases Win + H.
