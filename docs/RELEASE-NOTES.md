## VoxH 5.0.1 · Windows 语音输入 / Windows dictation

当前正式公开版，未签名。旧版用户请保留旧程序和配置，成套升级引擎、设置和离线组件。首次启动沿用本机选项。回退前退出新版，用单独目录中的旧版启动。不要同时运行两个引擎。

- 连续听写可以超过五分钟。接近上限时优先利用停顿换段。长时间不停顿仍可能切开一个词。
- 关闭设置后选中错词，按 **Ctrl + Alt + F8** 教给词典。默认退格、Enter、Esc 仍会立即停止写入。
- 按应用选择写作习惯，为麦克风配置独立增益和降噪。每个账号可单设模型偏好、词条和超时，查看最近 30 次有效结果。
- 「对比模型」经确认向两个账号各发送一段合成语音，可能计费。设备页的 GitHub 检查默认关闭，下载后只校验和保存。

Official public release. Unsigned. Keep the old build and a private settings backup. Upgrade the engine, settings and offline components together. Quit the new engine before opening an older portable build in a separate folder.

Long dictation continues beyond five minutes, with a risk of split words at forced boundaries. Close Settings, select a mistake and press **Ctrl + Alt + F8** to teach a spelling. Tune each microphone and app, configure account preferences and inspect recent outcomes. The optional comparison sends one synthetic clip to each account after confirmation and may incur charges. GitHub startup checks are off by default. Verified downloads are saved for manual use.

### 基本操作与早期版本 / Basics and earlier releases

按 Win + H 开始听写，文字直接写入当前输入框。中途可以打字、选词或粘贴。再次按下后保留已显示的文字并停止。此次公开测试重点是混合输入、术语纠正、云端转本地和跨应用兼容性。

Press Win + H to dictate into the focused field. Type or paste while speaking. Press again to keep visible words and stop. This beta focuses on mixed voice and keyboard input, vocabulary, local recovery and editor compatibility. Switch between English and Simplified Chinese independently of the dictation language.

4.8.0 重新设计了六个设置页。点击首页的 Win + H 键帽查看快捷键，点击右侧暂停键可让声波静止。In 4.8.0, select the Win + H keycaps on the redesigned settings page to see shortcuts. Pause the waveform with the control on its right.

4.7.1 在「输入与标点」加入「仅句中逗号」。只在后文到达后显示逗号，保留数字、网址和显式标点指令。The Inner commas preset withholds trailing commas while preserving numbers, URLs and explicit punctuation commands.

4.7.0 默认按退格立即停止听写，输入框仍会正常删除。需要继续听写时，可在「输入与标点」关闭「退格结束听写」。新版设置支持暂停首页声波动画，默认提示音更名为「灵动」。

Backspace now stops dictation and discards pending words. Your editor handles the key normally. Disable Stop on Backspace under Text & punctuation to keep dictating through edits. The updated Settings page includes a pausable waveform. The original cue is now called Lively.

4.6.0 可在引导里选麦克风、试音和选择登录启动。新增三种标点预设及听写建议。固定的麦克风断开时会停止听写。Choose a microphone, test levels and opt into startup during setup. Includes three punctuation presets and diagnostic tips. Dictation stops if a pinned microphone disconnects.

4.5.1 优先请求麦克风的语音处理，外放音乐时可减轻回声，具体效果取决于设备。可在「设备与用量 → 音频与超时」关闭。Windows speech capture is on by default where supported. To return to standard capture, turn off “Focus on speech during playback” in Devices & usage.

4.5.0 支持中英文界面、英语听写和自建本机转写服务。Both editions support a local transcription endpoint and English voice commands.

4.4.0 在手动编辑后恢复新词纠错，并改进停顿出字、输入法组词和离线接续。诊断页可检查输入框，服务对比可查看连续失败。离线接续无匹配时优先保留新词，可能有少量重复。

4.4.0 resumes corrections after manual edits and improves pause handling, IME commits and offline recovery. Check editor compatibility in diagnostics and failure streaks in the service table. Recovery may repeat words when the two transcripts diverge.

| 下载 / Download | 适用场景 / Use |
| --- | --- |
| `*-Setup.exe` | Windows x64 推荐安装程序，含中英离线模型 / Recommended, includes local model |
| `*-win-x64.zip` | 完整便携版，解压后打开根目录 VoxH.exe / Full portable, extract all and open VoxH.exe |
| `*-Lite-win-x64.zip` | 云端或自建本机服务 / Cloud or local server |
| `*-source.zip` | 完整源码，无模型权重 / Reviewed source without weights |
| `Install-VoxH.ps1` · `*-SHA256SUMS.txt` | 安装辅助和校验清单 / Install helper and checksums |

程序未签名。便携版需要 .NET 8 Desktop x64 和 WebView2。部分自绘控件或管理员窗口可能限制写入。建议先在记事本试用。反馈时请附应用版本和脱敏复现步骤。

Unsigned binaries. ZIP editions require .NET 8 Desktop x64 and WebView2. Some custom or elevated windows may restrict input. Try Notepad first. Please omit secrets, private text and recordings from reports.

[安装指南 / Installation](https://github.com/zhong23e/VoxH/blob/main/docs/INSTALL.md) · [问题反馈 / Issues](https://github.com/zhong23e/VoxH/issues/new/choose)
