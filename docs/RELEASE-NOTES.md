## VoxH · Windows 语音输入 / Windows dictation

按 Win + H 开始听写，文字直接写入当前输入框。中途可以打字、选词或粘贴。再次按下后保留已显示的文字并停止。此次公开测试重点是混合输入、术语纠正、云端转本地和跨应用兼容性。

Press Win + H to dictate into the focused field. Type or paste while speaking. Press again to keep visible words and stop. This beta focuses on mixed voice and keyboard input, vocabulary, local recovery and editor compatibility. The settings UI is currently in Chinese.

4.4.0 在手动编辑后恢复新词纠错，并改进停顿出字、输入法组词和离线接续。诊断页可检查输入框，服务对比可查看连续失败。离线接续无匹配时优先保留新词，可能有少量重复。

4.4.0 resumes corrections after manual edits and improves pause handling, IME commits and offline recovery. Check editor compatibility in diagnostics and failure streaks in the service table. Recovery may repeat words when the two transcripts diverge.

| 下载 / Download | 适用场景 / Use |
| --- | --- |
| `*-Setup.exe` | Windows x64 推荐安装程序，含中英离线模型 / Recommended, includes local model |
| `*-win-x64.zip` | 完整便携版，解压后打开根目录 VoxH.exe / Full portable, extract all and open VoxH.exe |
| `*-Lite-win-x64.zip` | 仅云端，需自备密钥 / Cloud only, bring your key |
| `*-source.zip` | 完整源码，无模型权重 / Reviewed source without weights |
| `Install-VoxH.ps1` · `*-SHA256SUMS.txt` | 安装辅助和校验清单 / Install helper and checksums |

程序未签名。便携版需要 .NET 8 Desktop x64 和 WebView2。部分自绘控件或管理员窗口可能限制写入。建议先在记事本试用。反馈时请附应用版本和脱敏复现步骤。

Unsigned binaries. ZIP editions require .NET 8 Desktop x64 and WebView2. Some custom or elevated windows may restrict input. Try Notepad first. Please omit secrets, private text and recordings from reports.

[安装指南 / Installation](https://github.com/zhong23e/VoxH/blob/main/docs/INSTALL.md) · [问题反馈 / Issues](https://github.com/zhong23e/VoxH/issues/new/choose)
