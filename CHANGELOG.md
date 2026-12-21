# 更新记录 · Changelog

[简体中文](README.md) · [English](README.en.md)

## Unreleased

## 5.0.1

- 应用词典损坏时保留有效限制，重复规则优先采用更严格的权限。自绘输入框在写入前重新验证。Recover app permissions independently of vocabulary and recheck custom controls before writing.
- 识别 Codex 桌面应用身份，补充编程术语，修复跨段空格、设备重连与本机服务偏好。Recognize the packaged Codex app and restore spacing, device profiles and local server preferences.
- 处理异常响应与发送停滞，自动模式可通过完整版本地模型接续。完善短句结束帧和异常诊断。Recover from malformed responses and stalled uploads, flush final frames and explain failures in diagnostics.
- 可选额外听写快捷键、单次收尾、内存历史和按应用选择模型。Optional extra shortcut, explicit finish, in-memory history and per-app models.

## 5.0.0

- 连续听写按停顿分段，保留已写入内容。按近期识别耗时调整自动模式的首字等待。Long sessions rotate cloud tasks. Automatic mode adapts its first-result timeout to recent latency.
- 增加 Ctrl + Alt + F8 选词纠错、按应用写作风格和麦克风偏好。Teach a spelling, set per-app styles and tune individual microphones.
- 账号可分别设定语言、超时、词条与千问热词。增加分账号历史和合成语音对比，确认后可能计费。View recent outcomes and override settings by account. The optional two-account test uses a fixed sample and may be billed.
- 区分自建服务与内置离线统计。诊断预览可复制。Separate local-server metrics and a copyable diagnostic preview.
- 新增可选 GitHub 提醒、预览通道、跳过版本和校验下载。构建支持可选签名和本机 WinGet 清单。Optional release checks, channels, skipping and verified downloads. Local packaging supports signing and WinGet manifest generation.

## 4.8.0

- 六页设置改用分区列表，应用规则、诊断和使用引导移到侧栏。All six settings pages now use grouped lists. App rules, diagnostics and the guide are in the sidebar.
- 点击首页键帽可展开快捷键说明。点阵声波可以暂停，并跟随系统减少动态效果。Click the keycaps to reveal shortcuts. The animated waveform has a pause control and respects reduced motion.

## 4.7.1

- 新增「仅句中逗号」预设，过滤其他常见自动标点，等待后文再显示逗号。The optional Inner commas preset withholds trailing commas and filters other common automatic marks.
- 减少尾字跳动时，标点会等待后续文字一起显示。When stabilizing interim text, a separator waits for the following character.

## 4.7.0

- 退格默认立即停止听写，未写入的结果会丢弃。Backspace stops dictation by default and passes through to the editor.
- 「输入与标点」可恢复边退格边听写和改词建议。Disable Stop on Backspace to resume mixed editing and correction suggestions.
- 六个设置页更新了浅色和深色主题，首页加入可暂停的声波动画。Updated both themes across all six pages and added a pausable waveform.
- 默认提示音改名「灵动」，音频与音量保持不变。The original cue is now called Lively. Its audio and volume are unchanged.

## 4.6.0

- 引导和设置支持指定麦克风、刷新和本机试音。Pinned microphones, refresh and local level checks during setup and in Settings.
- 引导提供登录启动选项和 Lite 版下载指引。Optional startup at sign-in and a link to the full edition from Lite.
- 新增标点预设、听写诊断建议和键盘操作改进。Punctuation presets, diagnostic advice and keyboard navigation.

## 4.5.1

- 听写优先使用 Windows 语音模式减轻外放干扰，设备不支持时恢复常规录音。新增收音方式诊断和手动开关。Prefer Windows speech capture during playback, with automatic fallback, capture diagnostics and a manual switch.

## 4.5.0

- 中英文界面独立切换，英文听写、口令、标点与句间空格。English UI, speech hints, formatting and commands.
- 两个版本均可连接兼容的本机语音服务，支持可选密钥和静音测试。Loopback transcription for both editions, with optional credentials and a silent test.

## 4.4.0

- 手打、粘贴、退格或移动光标后，仅允许回改随后新写入且可核对的听写内容。Corrections resume on verified speech after a manual edit.
- 在可确认的输入框中并行准备麦克风。停顿时将尾字等待上限从 100 毫秒缩短到 35 毫秒。Prepare capture during focus checks and reduce tail buffering during pauses.
- 输入法提交后重新核对组词状态。断网接续时避免按字符数猜测并跳过新词。Recheck stale composition after commit and preserve new words during offline recovery.
- 支持中文口述版本号、显卡型号和可选单位换算，保护更多文件名和标识符。Format spoken versions, GPU models and optional units while preserving technical literals.
- 增加一次性输入框检测，服务对比列出上次成功的首字耗时与连续失败次数。Inspect a field without typing and review recent latency and failure streaks by service.

## 4.3.0

- 同一输入框中延长组词保护，隔离粘贴和撤销。Protect active composition, paste and undo in the focused editor.
- 减少退格后补字以及临时结果回跳。Reduce echoed deletions and unstable interim rewrites.
- 增加分应用词典预览并保护网址、路径和代码。Preview vocabulary by app and preserve literal URLs, paths and code.
- 提供 MIT 授权、双语指南、校验清单和安装脚本。Add MIT licensing, bilingual guides, checksums and a Windows installer helper.

## 4.2.0

改进连接复用、无结果恢复和延迟诊断。Adaptive connection reuse, silent-cloud recovery and timing diagnostics.

## 4.1.0

新增语音快捷短语与 Lite 包。Voice shortcuts and a cloud-only Lite distribution.

## 4.0.0 – 4.0.1

新增首次使用引导、多账号和应用规则，修正标题栏主题。First-run setup, multiple accounts, per-app policies and title bar fixes.

[历史技术记录 / Earlier technical notes](src/README.md)
