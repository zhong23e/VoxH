<picture>
<source media="(prefers-color-scheme: dark)" srcset="docs/brand/cover-dark.png">
  <img src="docs/brand/cover.png" width="100%" alt="VoxH · Real-time dictation for Windows · Win + H">
</picture>

<p align="center">
  <strong>简体中文</strong> · <a href="README.en.md">English</a> &nbsp; / &nbsp;
  <a href="https://github.com/zhong23e/VoxH/releases">下载</a> &nbsp; · &nbsp;
  <a href="docs/INSTALL.md">安装指南</a> &nbsp; · &nbsp;
  <a href="docs/PROVIDERS.md">配置服务</a> &nbsp; · &nbsp;
  <a href="CHANGELOG.md">更新记录</a> &nbsp; · &nbsp;
  <a href="LICENSE">MIT</a>
</p>

**说话时，文字直接出现在光标处。** 中途可以打字、选词和粘贴。再按一次 <kbd>Win</kbd> + <kbd>H</kbd>，已经上屏的文字保留，之后的识别结果丢弃。

Dictate directly into the field you’re editing. Type or paste while you speak. Press <kbd>Win</kbd> + <kbd>H</kbd> again to keep what’s on screen and discard late results.

## 快速开始

> **5.0.1 为当前正式公开版，未签名。** 请从 [v5.0.1](https://github.com/zhong23e/VoxH/releases/tag/v5.0.1) 下载。遇到安全警告请核对来源和校验清单，不要关闭系统安全保护。

1. **[下载 Windows x64 安装程序](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-Setup.exe)**，安装后打开 VoxH。想免安装就选 [完整便携版](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-win-x64.zip)，解压全部文件后打开根目录的 `VoxH.exe`。
2. 首次使用选 **本地听写**，无需账号。也可以选 [云端听写](docs/PROVIDERS.md)，填写自己的 API Key。云端服务可能计费。
3. 打开记事本，点击正文，按一次 <kbd>Win</kbd> + <kbd>H</kbd>，说“今天下午三点开会”。看到最后一个字后再按一次结束。

引导中可指定麦克风并在本机试音。以后在 **设备与用量** 中更换设备，在 **输入与标点** 中选择日常聊天、仅句中逗号、正式写作或精简标点。听写没有出字时，点 **运行诊断** 查看建议。

使用云端或自建本机服务可选 [Lite 压缩包](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-Lite-win-x64.zip)。便携版需要 [.NET 8 桌面运行时 x64](https://dotnet.microsoft.com/download/dotnet/8.0) 和 [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)。退出托盘引擎即可恢复系统听写。

[从源码构建](docs/BUILD.md)。[校验值](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-SHA256SUMS.txt)

### 复制给 Agent 安装

```text
请在这台 Windows x64 电脑安装 VoxH v5.0.1 完整便携版。只使用 https://github.com/zhong23e/VoxH 的 v5.0.1 Release。
先检查已有安装和正在运行的 VoxH，不覆盖、不强退。
下载 VoxH-5.0.1-win-x64.zip 和 VoxH-5.0.1-SHA256SUMS.txt，精确核对文件名和 SHA-256。
若未发布、缺文件或校验失败就停止并说明。检查 .NET 8 Desktop x64 和 WebView2。
把完整压缩包解压到新的用户目录，创建不重名的桌面快捷方式指向根目录 VoxH.exe，然后启动一次，确认后台引擎就绪并告诉我安装路径。
不要提权、关闭安全保护、启用自启动、访问密钥或启动麦克风。
```

[下载安装助手](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/Install-VoxH.ps1) 后，在脚本所在目录用 PowerShell 执行下面的命令。使用源码副本时先进入 `tools` 目录。[查看脚本](tools/Install-VoxH.ps1) · [其他安装方式](docs/INSTALL.md)

```powershell
.\Install-VoxH.ps1 -Edition Portable -DesktopShortcut -Launch
```

## 边说边写，也能随时动手改

说“帮我打开”，手打应用名和逗号，再说“试试语音输入”。听写会接着光标写，保留刚刚键入的内容。

![VoxH 混合听写演示](docs/assets/voxh-mixed.gif)

[演示说明](docs/DEMO.md) · 合成语音经本地引擎识别，键入操作由脚本完成，按实际出字时间回放。

| 操作 | 效果 |
| --- | --- |
| <kbd>Win</kbd> + <kbd>H</kbd> | 按一次开始，再按一次停止。豆包、Deepgram 和自定义流式服务会立即停止收音，最多等 3 秒补齐尾字。按 Esc 或继续打字可取消收尾。 |
| <kbd>Enter</kbd> | 立即停止，发送或换行由当前应用处理。 |
| <kbd>Backspace</kbd> | 默认立即停止并丢弃尚未上屏的文字。输入框照常执行退格。可在「输入与标点」关闭。 |
| <kbd>Esc</kbd> | 停止并保留已显示的文字。 |
| 点到框外或切换窗口 | 停止写入，避免把下一句话打到别处。 |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Backspace</kbd> | 在可验证原文时撤销最近一段听写。 |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Shift</kbd> + <kbd>V</kbd> | 开启「恢复未写入文字」且收到恢复提示后，60 秒内在目标框按下。请在开始下一次听写前恢复。 |

## 5.0 试用重点

- **听写与快捷键 → 更多听写选项**　Win + H 始终可用。可另选 Ctrl + Shift 或 Ctrl + Alt 配合字母或 F1 至 F11。Ctrl + Alt + F8 和 F9 保留。开启「单次自然收尾」后，按 **Ctrl + Alt + F9** 停止收音，最多等 3 秒。Esc、切换窗口或继续打字会中止收尾。
- **最近听写**　默认关闭。开启后在托盘查看或清空最近 10 条识别文本，每条最多保留末尾 4096 个字符。仅放在内存中，锁屏、休眠、关闭选项或退出即清空。跳过已识别的搜索框、兼容输入和敏感窗口。
- **应用规则**　可指定本地模型、千问消息或流式模式、其他服务或命名账号。全局仅本地优先，指定云端账号时不切换到其他云端。Codex 桌面版填 `Codex`。为保护旧配置，`ChatGPT` 的禁止和严格权限仍约束 Codex，词典、风格和模型分别设置。

- **长段听写**　不再到 5 分钟就停止录音。云端优先在停顿处换段，连续说话到上限时可能截断一个词。等最后几个字出现再停。
- **个人词典**　先关闭设置，选中错词按 **Ctrl + Alt + F8**，填入正确写法。确认后下次生效，原文保留。快捷键冲突时可在设置关闭「选词纠错」。
- **按应用设置**　可为聊天、代码、文档和搜索框分别指定标点风格、词典与写入权限。「设备与用量 → 设备偏好」为每支麦克风保存增益、降噪、距离、语音处理和静音时限。
- **识别与云端**　编辑命名账号，可单独指定语言、超时和词典。当前账号下方显示最近 30 次有效结果。确认「对比模型」会向两个已保存的账号各发一次 2.73 秒合成中文语音，可能计费。无需开麦。
- **版本与下载**　在设备页手动查 GitHub，或启用启动提醒。下载后校验并保存，不自动执行。原安装更新源单独控制。试用前请保留旧程序和私人配置备份，见[升级与回退](docs/INSTALL.md)。

[测试条件、性能对照和输入框清单](docs/BUILD.md) · [隐私与数据范围](SECURITY.md)

## 语言和本机服务

在首次引导或「听写与快捷键」右上角切换界面语言。听写语言单独选择「中英混合」或「英语」。英文模式支持独立的英文标点与编辑口令，仍遵循句号开关。

5.0.1 新增「识别与云端 → 公网 API」，可填写兼容 OpenAI 语音转写的 HTTPS 地址、模型和独立密钥。测试会发送一秒静音，听写会分段发送语音，可能计费。

在「识别与云端 → 本地模型 → 本机服务」填入本机转写地址、模型和可选密钥，测试后保存。[接口约定与限制](docs/PROVIDERS.md)

## 在你的工作环境中

| 本地或云端 | 按应用调整术语 |
| :--- | :--- |
| ![首次使用](docs/assets/welcome.png) | ![词典试改](docs/assets/dictionary.png) |
| 完整版内置中英离线模型。也可以选择千问、豆包、Deepgram 或兼容流式接口。 | 例如在 Codex 里把 `type script` 写成 `TypeScript`。本机试改无需录音。 |

- **混合输入**　手打或粘贴后，新说的词仍可纠错。回改前会核对光标前的文字。兼容模式仅追加。
- **听写草稿**　遇到无法识别的输入框，右键托盘图标打开「听写草稿」。在里面按 Win + H 听写，停止后按 Ctrl+A、Ctrl+C 复制到目标应用。关闭时清空，不计入最近听写。
- **ClawChat**　仅当应用能提供可验证的非密码编辑框时可用。若只暴露整个面板，请使用「听写草稿」。首次单击底部消息框的文字区域后按 Win + H。可以在同一草稿末尾继续听写，也可以按 Enter 发送后直接再按 Win + H。后者要求距上次成功写入不超过 60 秒，且仍在原消息框。每次启动都会重新核对焦点。切换窗口或焦点后请重新点击。自绘消息框仅追加，听写中手动打字会停止听写。搜索框不使用此适配。
- **弹窗干扰**　听写时若暂时失去前台或键盘焦点，VoxH 会暂停写入，等待最多 600 毫秒。只有重新确认原输入框后才会继续写入。
- **排查输入问题**　在「运行诊断」点「检测输入框」，3 秒内切到目标框。稍等 2 秒再回来看结果。服务对比可查看最近一次成功的首字耗时和连续失败次数。
- **后台运行**　关闭设置窗口后，托盘引擎仍能接管快捷键。悬浮胶囊可拖动，会记住位置。
- **网络波动**　完整版自动模式可尝试本机接续。备用云端默认关闭。按 Esc 可立即丢弃未写入的结果。
- **隐私边界**　仅本地模式不使用云端识别。兼容模式也会拒绝无法确认类型或密码状态的输入框。应用提供的信息仍可能有误。建议在敏感应用中禁止听写。[隐私与安全](SECURITY.md)

## 开发与维护

Windows x64 开发机需要 Git、PowerShell 7、.NET 8 SDK 和 .NET Framework 4.8 SDK 的 x64 TlbImp。

```powershell
# 在本份源码根目录执行。
.\build.ps1 -Lite -Test
```

[构建与测试](docs/BUILD.md) · [代码签名策略 Code signing policy](docs/CODE-SIGNING.md) · [故障排查](docs/INSTALL.md) · [详细手册](src/README.md) · [贡献指南](CONTRIBUTING.md) · [发布流程](docs/RELEASE.md) · [反馈问题](https://github.com/zhong23e/VoxH/issues/new/choose)

© 2026 VoxH contributors · 自有代码使用 [MIT](LICENSE)。感谢 [VoicePaste](https://github.com/that-yolanda/voicepaste) 的音效和悬浮栏设计、[X-ASR](https://github.com/Gilgamesh-J/X-ASR) 与 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 的离线识别支持。第三方组件保留[各自许可](Notices/NOTICE.txt)。
