<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/brand/cover-dark.png">
  <img src="docs/brand/cover.png" width="100%" alt="VoxH · Real-time dictation for Windows · Win + H">
</picture>

<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong> &nbsp; / &nbsp;
  <a href="https://github.com/zhong23e/VoxH/releases">Downloads</a> &nbsp; · &nbsp;
  <a href="docs/INSTALL.md">Installation</a> &nbsp; · &nbsp;
  <a href="docs/PROVIDERS.md">Providers</a> &nbsp; · &nbsp;
  <a href="CHANGELOG.md">Changelog</a> &nbsp; · &nbsp;
  <a href="LICENSE">MIT</a>
</p>

**Dictate directly into the field you’re editing.** Type or paste while you speak. Press <kbd>Win</kbd> + <kbd>H</kbd> again to keep what’s on screen and discard late results.

说话时，文字直接出现在光标处。 中途可以打字、选词和粘贴。再按一次 <kbd>Win</kbd> + <kbd>H</kbd>，已经上屏的文字保留，之后的识别结果丢弃。

## Quick start

> **5.0.1 is the current official public release and is unsigned.** Download [v5.0.1](https://github.com/zhong23e/VoxH/releases/tag/v5.0.1). If Windows shows a security warning, check the source and checksums and keep system protections enabled.

1. **[Download the Windows x64 installer](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-Setup.exe)** and open VoxH. Prefer a ZIP? [Download full portable](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-win-x64.zip), extract everything and open the top-level `VoxH.exe`.
2. Choose **On device** to start without an account, or [configure a cloud provider](docs/PROVIDERS.md) with your own API key. Provider charges may apply. Select **English** on the welcome screen or the first Settings page.
3. Click inside Notepad, press <kbd>Win</kbd> + <kbd>H</kbd> once and say “Meet me at three.” Wait for the last word to appear, then press the shortcut again.

Choose a microphone and test it locally during setup. Change it later under **Devices & usage**. Choose Chat, Inner commas, Writing or Minimal in **Text & punctuation**. If no text appears, run diagnostics for a suggested fix.

Using the cloud or a local server? [Get Lite](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-Lite-win-x64.zip). Both ZIP editions need [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0) and [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/). Quit the tray engine to restore Windows voice typing.

[Build from source](docs/BUILD.md) · [Checksums](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/VoxH-5.0.1-SHA256SUMS.txt)

### Install with a coding agent

```text
Install VoxH v5.0.1 full portable on Windows x64. Use only the v5.0.1 release at https://github.com/zhong23e/VoxH.
Check existing installations and running instances. Never overwrite or force quit.
Download VoxH-5.0.1-win-x64.zip and VoxH-5.0.1-SHA256SUMS.txt.
Match the exact filename and verify SHA-256. Stop and explain if unpublished, missing or invalid.
Check .NET 8 Desktop x64 and WebView2.
Extract the entire ZIP to a new user folder, create a non-conflicting desktop shortcut to the top-level VoxH.exe,
launch it once, verify engine readiness and report the path.
Do not elevate, weaken security, enable startup, access keys or start recording.
```

[Download the install helper](https://github.com/zhong23e/VoxH/releases/download/v5.0.1/Install-VoxH.ps1) and run the following in PowerShell from its folder. In a source checkout, enter `tools` first. [Review the script](tools/Install-VoxH.ps1) · [Other options](docs/INSTALL.md)

```powershell
.\Install-VoxH.ps1 -Edition Portable -DesktopShortcut -Launch
```

## Keep editing while you speak

Say “Open”, type the app name and a comma, then say “try voice typing”. Dictation continues after the text you typed.

![VoxH mixed voice and keyboard demo](docs/assets/voxh-mixed.gif)

[How the demo works](docs/DEMO.md) · Synthetic speech, real local recognition and scripted typing, replayed at the original timing.

| Action | Result |
| --- | --- |
| <kbd>Win</kbd> + <kbd>H</kbd> | Toggle dictation. For Doubao, Deepgram and custom streaming services, capture stops immediately and final words may arrive for up to three seconds. Press Esc or type to cancel. |
| <kbd>Enter</kbd> | Stop immediately. The focused app handles send or newline. |
| <kbd>Backspace</kbd> | Stop immediately, discard pending words and let the editor delete as usual. Turn this off under Text & punctuation. |
| <kbd>Esc</kbd> | Stop and keep visible text. |
| Click outside or switch windows | Stop writing when you leave the editor. |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Backspace</kbd> | Undo the last voice segment when ownership can be verified. |

## Try 5.0

- **More dictation options** keeps Win + H active. Add Ctrl + Shift or Ctrl + Alt with a letter or F1 through F11. Ctrl + Alt + F8 and F9 are reserved. Enable **Finish the last phrase**, then press **Ctrl + Alt + F9** to stop capture and wait up to three seconds. Press Esc, type or switch windows to cancel.
- **Recent dictations** is off by default. The tray can show the last ten transcripts, up to 4096 characters each. They stay in memory until lock, sleep, disable or exit. Recognized search fields, compatibility targets and sensitive hosts are excluded.
- **App rules** can choose a local engine, Qwen model, service or named account. Global offline mode takes precedence. Explicit cloud routes skip cloud backups. Use `Codex` for the packaged desktop app. Existing ChatGPT blocks and strict permissions also protect Codex. Vocabulary, styles and models stay separate.

- **Long sessions** continue beyond five minutes. Cloud tasks rotate at pauses when possible. A forced boundary can split a word. Wait until the last words appear before stopping.
- **Teach a word** by closing Settings, selecting a mistake and pressing **Ctrl + Alt + F8**. Confirm a new spelling for future sessions. The current document stays intact. Disable the shortcut if it conflicts with another app.
- **App settings** control writing style, vocabulary and input permissions. In **Devices & usage → Device profile**, set gain, noise suppression, distance, speech processing and silence limits per microphone.
- **Speech services** lets you edit language, timeout and vocabulary per named account. View outcomes for up to 30 recent attempts. Confirming **Compare models** sends one synthetic 2.73-second Mandarin clip to each of two saved accounts. Charges may apply. The microphone stays off.
- **Releases & downloads** checks GitHub manually or at startup if enabled. Downloads are verified and saved without running. The installation feed has a separate switch. Keep your previous build and a private settings backup for [rollback](docs/INSTALL.md).

[Benchmarks and editor checklist](docs/BUILD.md) · [Privacy](SECURITY.md)

## Language and local servers

Display language and recognition are independent. Under **Hotkeys & input**, choose **English** for English formatting and recognition hints where supported. Turn on voice commands to say “new line” or “new paragraph” separately. Periods remain optional.

5.0.1 adds **Speech services → Public API** for OpenAI-compatible HTTPS transcription. Enter a URL, model ID and separate key. Testing sends one second of silence. Dictation sends audio segments. Charges may apply.

Under **Speech services → Local server**, enter a loopback transcription URL, model name and optional key. Test with silence and save. [Endpoint format and limits](docs/PROVIDERS.md).

## In your workflow

| Local or cloud | Per-app vocabulary |
| :--- | :--- |
| ![Dictation language](docs/assets/welcome-en.png) | ![Preview replacements](docs/assets/dictionary-en.png) |
| Full builds include Chinese and English offline recognition. Switch to Qwen, Doubao, Deepgram or a compatible streaming endpoint. | Try `type script` → `TypeScript` in the Codex profile. Preview changes locally without recording. |

- **Mixed input**　After typing or pasting, only new verified speech can be corrected. Compatibility mode appends only.
- **ClawChat**　Requires a verified non-password editor. If only a panel is exposed, use Dictation pad. Click the message field before the first dictation. After sending with Enter, press Win + H again without clicking if the same field is still focused and VoxH last wrote to it within 60 seconds. Click again if you switched windows or fields.
- **Pop-ups**　If the foreground window or keyboard focus briefly disappears during dictation, VoxH pauses writing for up to 600 ms and resumes only after verifying the original field.
- **Troubleshooting**　Choose **Check field** under **Run checks**, focus the target field within three seconds and wait two seconds before returning. The service table shows the last successful first-text latency and consecutive failures.
- **Tray engine**　Close settings without losing the shortcut. Drag the floating capsule to a position it remembers.
- **Connection loss**　In automatic mode, full builds can try local recovery. Backup cloud accounts are opt-in. Press Esc to discard pending results immediately.
- **Privacy**　Local-only mode uses no cloud recognition. Compatibility mode rejects fields with unknown type or password status. Apps can still report incorrect information. Block sensitive apps in settings. [Privacy and security](SECURITY.md)

## Development

On Windows x64, install Git, PowerShell 7, the .NET 8 SDK and x64 TlbImp from the .NET Framework 4.8 SDK.

```powershell
# Run in this source snapshot.
.\build.ps1 -Lite -Test
```

[Build and test](docs/BUILD.md) · [Code signing policy](docs/CODE-SIGNING.md) · [Troubleshooting](docs/INSTALL.md) · [Full manual (中文)](src/README.md) · [Contribute](CONTRIBUTING.md) · [Release process](docs/RELEASE.md) · [Report an issue](https://github.com/zhong23e/VoxH/issues/new/choose)

© 2026 VoxH contributors · VoxH code is licensed under [MIT](LICENSE). Credits to [VoicePaste](https://github.com/that-yolanda/voicepaste) for the cues and overlay design, and [X-ASR](https://github.com/Gilgamesh-J/X-ASR) and [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) for offline recognition. [Third-party terms](Notices/NOTICE.txt) still apply.
