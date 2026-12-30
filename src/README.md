# VoxH 5.0.1

[简体中文 / English](https://github.com/zhong23e/VoxH) · [安装帮助 / Install](https://github.com/zhong23e/VoxH/blob/main/docs/INSTALL.md) · [服务配置 / Providers](https://github.com/zhong23e/VoxH/blob/main/docs/PROVIDERS.md)

## 本机个人版

- **输入与标点 → 输入习惯**　默认按 Enter、Ctrl + Enter 或点击发送按钮时停止听写，退格和切换输入框后继续。已保存的设置仍然有效。按键由当前应用处理，VoxH 不判断消息是否发出。未写入的字会丢弃，请等文字显示后再发送。
- **回车与选词**　按 Shift + Enter 或 VoxH 确认正在用回车选取输入法候选词时，可在核实原输入框后继续听写。关闭「回车结束听写」或开启「点击发送后继续听写」，可分别在回车或点击可识别的发送按钮后继续，同样需要核实原输入框。
- **切换输入框**　只在同一窗口内主动点击或按 Tab 切到可确认的普通编辑框时继续。切换窗口、进入密码框或只读框、无法确认目标时停止。已识别的终端、远程桌面和密码管理器在回车、点击发送或换框时停止。达到设定的静音时限也会停止。
- **个人词典 → 应用词典与输入权限 → 听写方式**　默认跟随全局。「连续模式」允许退格、回车、点击发送和换框后继续听写，仍需通过上述检查。「单条模式」下，按 Enter 或 Ctrl + Enter、点击发送或换框时停止，Shift + Enter 和选词仍按上述规则处理，退格沿用全局设置。
- **Text & punctuation → Typing preferences** stops dictation by default when you press Enter or Ctrl + Enter or click Send. Backspace and changing fields keep dictation active. Saved preferences still apply. Your app handles the keys. VoxH cannot tell whether a message was sent. Wait for words to appear before sending. Pending words are discarded.
- **Enter and IME selections**  Dictation can continue after Shift + Enter or when VoxH confirms that Enter selects an IME candidate. Turn off **Stop on Enter** to continue after Enter or Ctrl + Enter. Turn on **Keep dictating after clicking Send** to continue after clicking a recognized Send button. In each case VoxH must verify the original field.
- **Changing fields** works only when you click or press Tab to move to a verified text field in the same window. Dictation stops in other windows and in password, read-only or unverified fields. In recognized terminals, remote desktop apps and password managers, Enter, clicking Send and changing fields stop dictation. The configured silence timeout still applies.
- **Dictionary → App rules & permissions → Dictation mode** uses global settings by default. **Continuous** allows all four actions with the same checks. **Single message** stops dictation on Enter, Ctrl + Enter, clicking Send or changing fields. The same exceptions apply to Shift + Enter and IME selections. Backspace follows the global setting.
- **Win + H 停听**　使用内置模型时立即关麦，在原输入框复查通过后补齐尾字，最多等 800 毫秒。可在「听写与快捷键 → 更多听写选项」关闭。收尾时再次按快捷键、按 Esc、回车、退格、继续打字或切换窗口都会中止补写。
- **托盘 → 听写诊断**　查看最近 20 次尝试的实际识别方式、出字耗时、停止原因和 GPU 复核统计。只在内存保存计数和状态，退出后清空。临时切到仅本地后可从托盘恢复。原来就选了仅本地时，可直接选择已配置的服务。
- **公网 API**　测试连接发送静音，试转写会先请求确认再发送合成样音，两种请求都可能计费。「停听时提交最后一段」默认关闭，打开后可再等最多 3 秒。之前已提交的音频请求可能会产生费用。
- **词典**　选中错词后按 Ctrl + Alt + F8 确认更正。托盘可撤回上次词典修改。开启「退格结束听写」时优先用选词纠错。

## 5.0 试用重点

- **连续听写**　使用千问快速连接时，如果上一段刚收到结束回执，而新连接还在建立中，VoxH 可直接复用同一账号的连接。新连接先就绪时无需等上一段。本段音频只发给先就绪的连接。

- **听写与快捷键 → 更多听写选项**　Win + H 始终可用。可另选 Ctrl + Shift 或 Ctrl + Alt 配合字母或 F1 至 F11。Ctrl + Alt + F8 和 F9 保留。开启「单次自然收尾」后，按 **Ctrl + Alt + F9** 停止收音，最多等 3 秒。Esc、切换窗口或继续打字会中止收尾。
- **最近听写**　默认关闭。开启后在托盘查看或清空最近 10 条识别文本，每条最多保留末尾 4096 个字符。仅放在内存中，锁屏、休眠、关闭选项或退出即清空。跳过已识别的搜索框、兼容输入和敏感窗口。
- **应用规则**　可指定本地模型、千问消息或流式模式、其他服务或命名账号。全局仅本地优先，指定云端账号时不切换到其他云端。Codex 桌面版填 `Codex`。为保护旧配置，`ChatGPT` 的禁止和严格权限仍约束 Codex，词典、风格和模型分别设置。

- **长段听写**　不再到 5 分钟就停止录音。云端优先在停顿处换段，连续说话到上限时可能截断一个词。等最后几个字出现再停。
- **个人词典**　先关闭设置，选中错词按 **Ctrl + Alt + F8**，填入正确写法。确认后下次生效，原文保留。快捷键冲突时可在设置关闭「选词纠错」。
- **按应用设置**　可为聊天、代码、文档和搜索框分别指定标点风格、词典与写入权限。「设备与用量 → 设备偏好」为每支麦克风保存增益、降噪、距离、语音处理和静音时限。
- **识别与云端**　编辑命名账号，可单独指定语言、超时和词典。当前账号下方显示最近 30 次有效结果。确认「对比模型」会向两个已保存的账号各发一次 2.73 秒合成中文语音，可能计费。无需开麦。
- **版本与下载**　在设备页手动查 GitHub，或启用启动提醒。下载后校验并保存，不自动执行。原安装更新源单独控制。试用前请保留旧程序和私人配置备份，见下方回退说明。

## Try 5.0

- **More dictation options** keeps Win + H active. Add Ctrl + Shift or Ctrl + Alt with a letter or F1 through F11. Ctrl + Alt + F8 and F9 are reserved. Enable **Finish the last phrase**, then press **Ctrl + Alt + F9** to stop capture and wait up to three seconds. Press Esc, type or switch windows to cancel.
- **Recent dictations** is off by default. The tray can show the last ten transcripts, up to 4096 characters each. They stay in memory until lock, sleep, disable or exit. Recognized search fields, compatibility targets and sensitive hosts are excluded.
- **App rules** can choose a local engine, Qwen model, service or named account. Global offline mode takes precedence. Explicit cloud routes skip cloud backups. Use `Codex` for the packaged desktop app. Existing ChatGPT blocks and strict permissions also protect Codex. Vocabulary, styles and models stay separate.

- **Long sessions** continue beyond five minutes. Cloud tasks rotate at pauses when possible. A forced boundary can split a word. Wait until the last words appear before stopping.
- **Teach a word** by closing Settings, selecting a mistake and pressing **Ctrl + Alt + F8**. Confirm a new spelling for future sessions. The current document stays intact. Disable the shortcut if it conflicts with another app.
- **App settings** control writing style, vocabulary and input permissions. In **Devices & usage → Device profile**, set gain, noise suppression, distance, speech processing and silence limits per microphone.
- **Speech services** lets you edit language, timeout and vocabulary per named account. View outcomes for up to 30 recent attempts. Confirming **Compare models** sends one synthetic 2.73-second Mandarin clip to each of two saved accounts. Charges may apply. The microphone stays off.
- **Releases & downloads** checks GitHub manually or at startup if enabled. Downloads are verified and saved without running. The installation feed has a separate switch. Keep your previous build and a private settings backup for rollback.

回退时先退出设置和托盘，保留当前配置备份，从独立目录运行旧版完整包。不同版本共用同一 Windows 用户配置，旧版再保存可能移除新版字段。程序未签名，请从 GitHub Releases 下载 v5.0.1 并核对校验清单。

For rollback, close Settings and quit the tray engine. Back up preferences and open the older full build from its own folder. Saving in the older version may remove new options. Packages are unsigned; download v5.0.1 from GitHub Releases and verify the checksums.

## 4.8.0 设置与快捷键 / Settings and shortcuts

在「听写与快捷键」点击键帽即可展开快捷键说明。动画可单独暂停。点击键帽不会录音。

Select the keycaps under Dictation and shortcuts to view keyboard help without recording. Use the pause button to stop the animation.

## 4.7.1 仅句中逗号 / Inner commas

在「输入与标点」选择「仅句中逗号」。后文到达再显示逗号。其他常见自动标点会被过滤，口令和快捷短语仍按原样输出。

In Text & punctuation, choose Inner commas to wait for the next word before showing a comma. Explicit commands and quick phrases retain their punctuation.

## 4.7.0 退格结束听写 / Stop on Backspace

开启「退格结束听写」后，按一次退格即结束听写，输入框照常删除，未上屏结果丢弃。需要在听写中退格改词时，在「输入与标点」关闭此项。首页声波为装饰动画，可暂停，不调用麦克风。

With Stop on Backspace enabled, Backspace stops dictation and discards pending results. The editor handles deletion. Turn off this option under Text & punctuation to edit while dictating. The decorative wave can be paused and uses no audio input.

## 4.6.0 日常听写 / Everyday dictation

可在「设备与用量」指定麦克风并在本机测试。开启重连时，指定设备断开后最多重试三次，始终使用原设备。在「输入与标点」选择标点习惯。引导末页可选登录启动。

Choose and test a microphone under Devices & usage. With reconnect enabled, a pinned device gets up to three retries on that same device. Choose a preset under Text & punctuation. The last setup step offers optional launch at sign-in.

## 4.5.1 外放听写 / Dictation during playback

默认使用 Windows 语音模式，处理能力取决于驱动。若人声过弱，可在「设备与用量 → 音频与超时」关闭「外放时突出人声」后对比。VoxH 仅请求麦克风输入，不单独录制系统播放声。麦克风仍可能拾取背景音乐。

Windows speech processing is requested by default. If speech is faint, compare with “Focus on speech during playback” off under Devices & usage. VoxH opens only the microphone. Background audio may still reach it.

## 4.5.0 语言与自建模型 / Languages and local speech servers

在首次引导或「听写与快捷键」切换界面语言，听写可独立选择中英混合或英语。选择「识别与云端 → 本地模型 → 自建服务」，填写本机接口完整路径、模型名称和可选密钥，测试后保存。VoxH 结束听写时会取消请求，外部模型由服务自行释放。

Switch the display language in the welcome guide or **Hotkeys & input**. Choose English dictation independently. Under **Speech services → Local server**, enter a loopback transcription URL, model ID and optional key. Test with silence and save. Both editions support this option. The server manages model lifetime.

## 4.4.0 输入与接续

手动编辑封住旧内容，后续听写可在核对文字后纠错。标准输入框可并行准备麦克风。停顿时尾字最长暂缓 35 毫秒。自动接续优先保留没有匹配上的新词，识别差异大时可能出现重复。诊断页的检测不发出按键。服务对比按服务类型汇总，5.0 另提供当前账号明细。

## 4.3.0 混合输入与术语

- 中文输入法仍在组词时，检测到候选状态就继续等待。上屏后复查焦点，粘贴、剪切、撤销和重做同样会先保护已输入的文字。
- 关闭「退格结束听写」时，同一句连续退格后，最多拦截 3.5 秒内回传的重复尾字。检测到新的语音活动或换句后允许再说一遍。
- 临时结果突然缩短时等 120 毫秒，短暂换字时等 65 毫秒。首字和直接追加不经过这两段等待。停止后丢弃未写入的结果。
- 「个人词典 → 本机试改」可以预览不同应用和自定义应用的规则。只在本机处理，遵循当前的内置术语和应用设置。网址、邮箱、带盘符的路径、反引号代码和长命令行选项会跳过词典替换。含空格的路径请加双引号。

## 4.2.0 网络与首字等待

- 同一网络和配置下，千问连续积累 3 个成功的复用握手样本后，按最近最多 8 个样本调整等待时间，最低 650 毫秒。慢连接保留原等待上限，复用失败或网络改变时重置。不为测速发起额外请求。
- 自动模式启用备用账号时，主账号仍按所选等待时间尝试。主账号及所有备用连接的总预算为 3.2、4.6 或 6.3 秒。提前失败的剩余时间可继续分配给后面的账号。到时可能跳过队尾账号。只在未发出音频时尝试其他云端。
- 完整版自动模式下，如果短句在云端就绪前已说完，持续没有首个结果时也会尝试本地接续。切到内置模型后按本地停听设置处理。
- 「设备与用量」显示最近的切换原因、输入框确认、麦克风启动、开口到识别、识别到写入耗时。开口时刻来自设备音量估计。
- 在单独的可写测试目录运行 VoxH.exe /route-bench 可生成 timings.txt。使用模拟连接，结果仅表示超时恢复，不代表真实服务的响应速度。

## 4.1.0 输入与快捷短语

- 切换输入框时，检测到子窗口已变会立即复查一次。延迟出现的控件使用更短的重试间隔，仍要求核验焦点。
- 在「个人词典 → 语音快捷短语」启用并填写「检查项目=检查相关功能，修复问题后运行测试」。可在设置里本机预览，保存后单独说出「检查项目」，等待识别定稿。口令可以自定义。停止听写会丢弃还未定稿的快捷短语。
- 不自动按回车，不触发其他指令。兼容模式下无法确认编辑框、终端和已知敏感进程不展开。确认可编辑的输入框中，目标应用依然可以自行处理输入内容。不要在短语中保存密码。扩展内容不作为热词上传，云端听写仍会把所说的口令音频发给所选平台。
- Lite 版不含内置模型。完整版可在断网时本地接续。

## 4.0.1 外观修复

使用引导、动态声波和 Windows 标题栏统一跟随设置中的自动、浅色或深色选择。

## 4.0 听写与配置

- 在「听写与快捷键」打开使用引导。动画可暂停，退出引导即释放画布。点击检测按钮后在本机检测麦克风 4 秒，跳过检测也可继续。试写窗口不会自动开始录音。
- 在「识别与云端」添加命名账号。连接测试需确认，只发握手，不上传录音。测试成功不代表可用额度或实际识别质量。托盘可切换已配置的账号，切换会关闭备用云端。
- 备用云端默认关闭。仅在自动模式下，主服务发送音频之前失败才按顺序尝试指定账号。发送音频后断开只尝试本机接续，避免跨服务重放。
- 在「个人词典」为程序单独指定词典和权限。应用规则优先，每份词典最多 300 条。禁止听写也会阻止恢复到该应用。恢复文字需要确认目标可编辑。
- 「输入与标点」中的语音指令默认关闭。单独说出换行、下一段、逗号、左括号、右括号、删除上一句话、撤销刚才的输入或停止听写，可自定义口令。部分应用不接收换行字符。无法核验焦点时不执行口令，无法核验文字归属时不执行删除。
- 「设备与用量」可运行诊断、导出本机状态或打开试写窗口。分享前请检查导出的文件。

Windows x64 实时听写。默认优先用千问北京地域的 Qwen Audio 3.1 ASR Flash Message，网络不可用时可以在本机继续听写。快捷键由当前 Windows 账户的托盘程序接管。

## 3.4 自定义服务、服务对比和更新

- 在「识别与云端」选择「自定义」。可为不同服务添加命名账号。Deepgram 兼容服务选择 Token 或 Bearer，输入完整的 `wss://` 路径和模型名，VoxH 会补上中英多语种、16 kHz 单声道 PCM 和实时结果参数。豆包兼容服务选择「豆包 · API Key」，填写完整流式地址和资源 ID，使用豆包二进制协议。普通 HTTP 文件转写接口和聊天接口无法在这里使用。
- 只填写可信地址。地址不能带查询参数、账户或密码，地址和模型会保存在配置文件中。自定义密钥在 `custom.bin` 中独立加密，绑定地址、协议和模型。这三项改变后需重填密钥。不会复用任何内置服务的凭据。
- 在「设备与用量」点「服务对比」。每个服务保留最近 30 个可比较的结果，千问 Message 和 Streaming 分开统计。首字为开口到实际写入的耗时，P90 表示约九成成功样本在此时间内出字。失败包含服务异常与中途转本地，直接离线记在本地。无语音、未写入就主动停止和编辑阻塞不计成功速度。更换自定义地址、协议或模型时重置该行。开启「在本机保存累计数字」才会跨重启保留数字。
- 关闭「退格结束听写」后，同一个词在听写期间用退格改为同一写法至少两次后，右键托盘可确认建议。最多同时保留 12 条，按重复次数排序。选「是」保存，选「否」本轮忽略，选「取消」留待下次处理。候选只在内存中，关闭学习或锁屏清空。已确认的规则会保留。「个人词典」支持 UTF-8 文本导入导出。原词重复时保留已有规则，导入后需保存。
- 安装包和可更新便携包使用 [Velopack](https://docs.velopack.io/getting-started/csharp)。安装程序声明 .NET 8 桌面运行时和 WebView2 依赖。便携包完整解压后启动根目录 VoxH.exe，保留 current、Update.exe 和 .portable。不要在旧目录中混合解压，也不要同时运行两套程序。
- 可在「设备与用量」关闭安装更新源的启动检查。启用时启动约 8 秒后检查一次，托盘可手动检查。听写开始会中断安装更新源的下载。该通道下载成功后下次启动生效。当前版本默认只检查与 Update.exe 同级的 Updates 文件夹，需要同一版本的 releases.win.json 和完整 nupkg。只使用可信发布包。发布者可构建时指定 HTTPS 发布目录，选择仅本地时跳过联网更新。直接从源代码生成的开发目录不自动更新。

## 3.3 多家云端服务

打开「识别与云端」→「云端服务」，点服务名并填入对应的 API Key。可一次为多家填写，最后选中要用的一家，点「保存设置」。各账号分别保管密钥。留空沿用原密钥，点「移除」并保存才删除。保存时只检查格式，服务权限以实际听写为准。

| 服务 | 模型与凭据 |
|---|---|
| 千问 | 北京地域 ASR 3.1 Message 或 Streaming。沿用既有密钥。 |
| [豆包](https://docs.volcengine.com/docs/doubao-voice/bidirectional-streaming-automatic-speech-recognition-websocket?lang=zh) | 流式语音识别 2.0 小时版，使用火山引擎豆包语音新版 API Key。资源 ID 为 `volc.seedasr.sauc.duration`，暂不支持旧版 App ID 和 Access Token 组合。 |
| [Deepgram](https://developers.deepgram.com/docs/nova-3-language-prompting) | [Nova-3 流式识别](https://developers.deepgram.com/reference/speech-to-text/listen-streaming)，多语种模式，中英提示。使用项目 API Key，音频发往境外 api.deepgram.com。 |

默认仅向所选服务发送音频，自动模式下遇到故障会尝试随包的离线模型。4.0 起可明确指定备用账号。切换当前服务或更换正在使用的密钥会停止本次听写。千问独有的预热、热词上传、模型选项和费用估算不会用于另外几家。豆包与 Deepgram 的费用请查看各自账单。各服务均支持实时上屏、手动改字、本机词典和停止即停止写入。

## 3.2.1 开发工具听写修复

修复 Antigravity、Codex、VS Code、Cursor 等应用启动听写时报「第 29 行的原词重复了」的问题。内置词表遇到重复项时保留第一条，个人词典仍可覆盖内置写法。个人词典内部的重复项会标明来源和行号。交互测试逐一检查应用词表，模拟云端和本地识别测试也使用开发工具词表。

## 3.2 实时输入与弱网处理

- 追加文字立即写入。未定稿时，连续两次回改至少间隔 350 毫秒，超过 8 个字的修改先等 160 毫秒观察是否还在变化。定稿直接放行。启用「减少尾字跳动」后，末字通常暂缓约 100 毫秒。输入法组字和焦点检查可能延长等待。
- 手打、移动光标或在框内点击后，本句只追加，下一句恢复校对。回改前在本机核对光标前对应的短片段，无法核对或发现变化时放弃退格。听写停止后丢弃尚未写入的结果。检测到组字且能定位光标时，胶囊临时避开预计的候选区域，不更改保存位置。
- 首段积压音频最多每 5 帧一起发送，后续不等凑包。连接失效后缩短复用时间，稳定后逐步恢复。握手失败至多重试一次，发送过的语音不会重传给云端。自动模式下连续网络故障后短时优先离线，网络变化会重新检查。
- 「云端服务」选择千问后可选 Message 或 Streaming，一次听写只选一个。Message 保留口语整理，Streaming 使用独立参数。切换并保存后下次听写生效。未更改个人密钥、热词上传选项和默认模型。
- 「设备与用量」中的「速度详情」显示本次运行最近 30 次有效听写的开口到首字中位数、P90、最慢三次以及新连接和复用连接的耗时。未检测到开口、有声未上屏和首字受编辑阻塞的次数单独统计。统计不记录文字和声音。
- `/interaction-test` 含 1,000 轮模拟重开、手动编辑、超时和迟到回执测试。`/protocol-test` 在内存中核对两种模型的发送顺序。它们不会调用收费识别服务。

借鉴了[雪耳的回改保护](https://github.com/hardware661/xueer-ear/blob/9d9e8a4f80f1479c0417abdae738b3b4dfc4d231/crates/winh-host/src/typing.rs)、[声落的音频排队](https://github.com/fruktoguo/ShengLuo/blob/0717348616555cdee47fdf51e042965251505945/src/ShengLuo.App/Services/StreamingAudioPreRollBuffer.cs)、[微 Win 的停止测试](https://github.com/Elnyxn/weiwin/blob/6c40d28a6fc08c644ac76b0584677c8e7098044d/crates/winh-bridge/src/state.rs)、[BBVoxi 的模型参数区分](https://github.com/HaiSeaman/BBVoxi/blob/9bd486e8ea91197c743cfcac814e971fd72856e7/src/asr/qwen.rs)和 [VoiceTSF 的编辑范围核验思路](https://github.com/ssine/VoiceTSF)。VoxH 在现有 C# 引擎内独立实现，不注册新的输入法或加载第三方输入服务。Streaming 参数依据[客户端事件](https://help.aliyun.com/zh/model-studio/qwen-audio-asr-streaming-client-events)及[服务端事件](https://help.aliyun.com/zh/model-studio/qwen-audio-asr-streaming-server-events)。

## 3.1.5 拖动听写胶囊

- 按 Win + H 开始听写，按住胶囊主体用鼠标左键拖动，松手即保存。轻点不会修改位置。拖动时保留输入焦点。
- 位置保存在 `%LOCALAPPDATA%\ZhongVoice\capsule.json`。后续听写和重新登录都会恢复上次的位置。分辨率或缩放变化时按可用空间等比例定位，原屏幕断开时回到主屏幕。鼠标坐标取自 [Windows 鼠标消息](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-msllhookstruct)。
- 在「悬浮与声音」选择「底部避让」并保存设置，可恢复自动定位。设置页的动效预览不参与拖动。
- 在同一测试目录依次运行 `VoxH.exe /drag-test` 和 `VoxH.exe /drag-read`，验证拖动和跨进程恢复。使用独立的测试位置文件。

## 3.1.4 图标更新

图标使用石墨黑（#252525）VH 连字，去掉底板与外框，字形等比放大 18%。桌面快捷方式可使用亮白版图标。托盘按系统主题切换，深色任务栏与深色设置页使用提亮的反色（#F5F5F5）。登录后仍在后台接管 Win + H。沿用原来的个人设置目录，无需重新填写密钥。退出托盘引擎即可恢复 Windows 自带听写。

## 3.1 系列的输入体验

- 开始音在录音设备成功启动后响起。网络连接期间已收的声音会排队，识别服务就绪后按顺序发出。不要在提示音前抢先说话。
- 液态玻璃的边缘会折射下方的画面，高光随音量变化。录音计时按实际收音时长计数，声轨只显示最近约一秒的音量。可以在「悬浮与声音」预览动效，预览不打开麦克风。
- 千问云端听写再次按 Win + H 时立即停止写入。内置模型默认会在停麦后补齐尾字。豆包、Deepgram 和自定义流式服务会短暂等待尾字，再按一次可取消。
- 「退格结束听写」开启时暂停「重复修正建议」。关闭退格停止并启用建议后，退格改词时会在本机核对光标前的短片段，重复修改两次才建议，确认后才加入词典。可以在「识别与云端」关闭。云端热词维持原设置。
- 「输入习惯」新增中英间距开关。内置术语支持常用软件名、编程和建模词汇。按应用适配开启时，特定显卡型号会结合上下文转成数字。
- 按 Win + H 停止、按 Enter、按 Esc、点击发送、退格停听、主动点出输入框、开始下一次听写或锁屏时不会保留上次未写入的内容。

## 找回未写入的文字

异常中断时，已经识别、还未写入且能与已写文字可靠分开的尾部会在内存暂存 60 秒。看到提醒后，点到要输入的位置，按 **Ctrl + Alt + Shift + V** 并松开。恢复前会复查输入框和焦点，发现选区或正在组词时不插入。若系统只接受了部分按键，VoxH 不会重放，以免重复。开始下一次听写或退出引擎后，暂存内容失效。此功能默认开启，可在「设备与用量」关闭。

遇到无法直接听写的应用，可右键托盘图标打开「听写草稿」，在里面恢复或听写，停止后按 Ctrl+A、Ctrl+C 手动复制。草稿关闭后清空，不计入最近听写。

## 说话和手打

1. 点进输入框，按一次 **Win + H**，听到提示音后说话。文字直接进入光标所在位置，悬浮栏只显示声音和状态。
2. 说话时可以插入手打文字、移动光标和滚动。光标有选区或输入法正在拼字时暂停写入，等待编辑结束。手打后本句只追加，下一句恢复实时回改。
3. 听写时默认按 **Enter**、**Ctrl + Enter** 或点击发送即停止收音。按 **Shift + Enter** 或检测到用回车选词时，可在核实原输入框后继续。也可以按 **Win + H** 停止收音。豆包、Deepgram 和自定义流式服务会最多等 3 秒写入尾字，继续打字、按回车或按 Esc 可中止。内置模型默认最多等 800 毫秒，公网 API 可单独开启停听时提交。其他模式建议等最后几个字显示后再停。按 **Esc** 或切换窗口会停止，保留已写入的内容，丢弃未上屏的结果。
4. **Ctrl + Alt + 退格** 可以在听写中或用 Win + H 停止后 15 秒内撤销最近一段连续语音。程序会核对原窗口、输入框、选区和光标前的文字。手动编辑、位置改变、无法确认或片段超过 160 个字符时会保留原文。

第一次按键时会立即检查焦点。若应用刚切入、控件正在创建或首次查询失败，会在同一窗口内短暂重试，检查预算约为 1.45 秒。已经命中时没有固定等待。部分标准输入框会并行准备采集，最终确认同一输入框后才把音频交给识别服务。听写过程中如果 Windows 短暂返回空焦点，会暂停写入，恢复后再次核对原输入框。同一窗口内主动点击或按 Tab 换框时，按应用规则和「输入习惯」决定是否继续。

## 运行、设置和恢复

- 将完整程序包解压至固定目录。电脑需要 [.NET 8 桌面运行时 x64](https://dotnet.microsoft.com/download/dotnet/8.0) 和 Microsoft Edge WebView2 运行时。双击 VoxH.exe 可以打开设置。新电脑需重新填写所选服务的密钥，也可直接使用仅本地模式。[千问北京密钥管理](https://platform.qianwenai.com/home/api-keys)。
- 在「听写与快捷键」勾选「登录后静默启动」并保存。登录当前 Windows 账户时只运行 `VoxH.exe /quiet`，关闭设置端不影响快捷键。双击托盘图标可重新打开设置。
- 快捷键失效可在托盘右键选择「重新连接 Win + H」。选择「退出听写引擎，恢复系统 Win + H」即可让本次登录恢复系统听写。取消登录启动并保存可以长期关闭接管。
- 系统休眠、锁屏会停止听写和预热。唤醒后恢复快捷键。异常恢复只启动空闲引擎。全屏游戏模式默认关闭，开启后在系统识别为 Direct3D 游戏时让 Windows 处理 Win + H。
- 在同一台电脑重新部署前，先从托盘退出听写引擎并关闭设置，保留旧程序目录，然后放入完整程序包。个人设置和密钥与程序分开保管。

## 断网时

「识别与云端」提供自动切换、仅本地、仅云端和公网 API。托盘右键可快速切换。「悬浮与声音 → 胶囊外观」可选录音计时、电平表、声轨、细线、液态玻璃、柔雾白、石墨黑，也可隐藏胶囊。显示器图标表示本地识别，感叹号提示连接中断或设备异常。

自动切换优先联网。检测到断网或未配置密钥时直接本地识别。默认等待云端连接 2.8 秒，握手临近完成时会给确认回执留一点时间。中途断开或持续讲话却没有新结果时尝试切到本地。已消耗的音频最多保留最近 10 秒用于本次本机衔接，不会重新上传给云端。切换处的字词可能重复或遗漏。网络恢复后下一次听写再选择云端。

仅本地模式暂停云端预热，使用随附的 X-ASR 中英双语流式模型。首次启用要加载模型。本地首轮使用 CPU。已配好本地千问的个人版可在检测到讲话后用 GPU 复核，来不及时保留首轮结果。收尾时不会新发起 GPU 复核。处理过本次语音的 VoxH.Offline.exe 在听写结束时退出。模型文件保留在 Offline 目录中。

如果内置模型启动超过约 1.4 秒，接下来两分钟内，每次听写首次成功写入后会为下一次听写准备一个独立的 CPU 进程。它只加载模型，不接收音频、不启用显卡，最多等待 45 秒。应用设置、切换识别模式、锁屏、休眠或退出时会清除待机进程。

在可核对文字的普通输入框中，内置离线识别会先用开头约半秒的语音识别首个汉字。首字可能随完整语音修正。只能追加文字的输入框、搜索框、受限窗口以及开启语音命令或快捷短语时不会提前写入首字。切换到需要不同复核权限的输入框时会停止听写。请等句尾显示后再发出消息。

本地千问复核可以结合读音判断短句中的同音误识别，并在前后文字一致时核对英文缩写。读音分组取自 [Unicode 17.0 Unihan](https://www.unicode.org/Public/17.0.0/ucd/Unihan.zip) 的 kMandarin 数据，仅在本机使用。

## 常用选项

- 在「输入习惯」中默认关闭自动句号，保留逗号、问号、感叹号和小数点。可选单位转换、方言和语音标点。开启语音标点后，单独说「输入句号」可以主动插入句号。
- 「按应用适配」会给编程和建模软件补充术语，聊天保留口语，搜索框减少标点，文档暂缓尚未稳定的尾字。可在「识别与云端」关闭。个人词典支持每行填写一个名称或「科德克斯=Codex」这样的替换规则。
- 「悬浮与声音」默认使用 54 × 40 逻辑像素的小悬浮栏。可以选迷你、隐藏、跟随输入框或跟随光标。可选灵动、轻音或静音。
- 「设备与用量」默认跟随系统麦克风，静默约 45 秒停止，可改为关闭、20 秒或 90 秒。5.0 起移除固定的五分钟停止时限。麦克风被静音或断开时会提醒。
- 「设备与用量」显示从启动到各阶段的累计耗时。输入框检查耗时和首字上屏耗时分别统计。后者还包含开口时间、网络、识别和等待手动编辑的时间。

## 隐私和费用

选择「液态玻璃」时，「背景折射」默认开启。胶囊显示期间，VoxH 只在本机临时读取胶囊下方的小块画面来绘制折射效果，不保存或上传画面。在「悬浮与声音」关闭「背景折射」并保存后，胶囊保留半透明和高光，不再读取背景。其他外观不读取背景。为避免胶囊反复折射自身，开启折射时部分截图或录屏会隐藏胶囊。系统不支持时自动使用半透明效果。

使用千问时，停止后已开始的云端任务可以在后台等候用量回执，期间不再写字。快速连接会在正常完成后优先复用连接，最多保留约 55 秒。开启持续预热时，没有可复用的连接且处于空闲状态才发送匿名 HTTPS HEAD。近期活跃时约每 44 至 50 秒一次。空闲 5 分钟后约 110 秒一次，30 分钟后约 4 分钟一次。连接失败会延长间隔。预热请求不带密钥、Cookie、音频或识别任务，服务端返回 401 是预期情况。关闭快速连接会同时停止预热。实际听写时千问按账户计费，软件只用收到的最终回执估算用量和费用，实际以千问账单为准。

密钥通过当前 Windows 账户的 DPAPI 保护，按服务保存在 `%LOCALAPPDATA%\ZhongVoice` 下的 `qwen.bin`、`doubao.bin`、`deepgram.bin`、`custom.bin`。options.json 可能含个人词典。累计统计默认不保存，开启后 totals.json 保存数值和用于分组的本机账号摘要。不要向外分发这些个人文件。

程序不把录音或听写正文写入磁盘，不使用剪贴板。通常只检查控件标识、可编辑状态、选区和位置。判断点击的是否为发送按钮时，会在后台用 [Windows UI 自动化](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomation-elementfrompointbuildcache) 查询该位置的按钮名称和标识，不保存名称。切换输入框期间，新的音频帧会暂存在本机内存中，确认目标后才交给识别器，确认失败则丢弃。实时回改和主动撤销时会读取光标前的短片段核对。重复修正建议开启时只在听写期间退格改词时核对短片段，相同修改出现两次后由你确认是否保存。千问云端热词默认关闭，开启后符合条件的正确写法会随听写发送。

## 兼容范围

支持标准 EDIT、RichEdit、可编辑组合框及通过 Windows UI Automation 提供编辑信息的常见网页、聊天框和富文本框。密码、只读、禁用和无法确认可编辑的控件会被拦截。自绘界面、远程窗口、管理员权限应用和特殊输入法可能仍有差异。快捷键没有修改系统听写文件或 Windows 权限。

## 从源码构建

Windows x64 需要 .NET 8 SDK、桌面运行时和 .NET Framework 4.8 SDK 的 x64 TlbImp.exe。后者从本机 UIAutomationCore.dll 生成 COM 定义，可用 MSBuild 属性 TlbImpPath 指定位置。进入源码包的 src 目录，在独立目录生成程序。

~~~powershell
dotnet publish .\VoxH.csproj -c Release -o ..\build
dotnet publish .\Control\VoxH.Settings.csproj -c Release -o ..\build
dotnet publish .\Offline\VoxH.Offline.csproj -c Release -o ..\build\Offline
~~~

图标源码位于 `src/Art.cs`。从源码包根目录运行 `dotnet run --project tools/Icon/Icon.csproj -c Release -- tools/marks` 即可导出各尺寸图标，用生成的 `VoxH.ico` 和 `VoxH-Inverse.ico` 更新 `src` 中的同名文件 后再构建。

将同版程序包的 Offline\Balanced 目录复制到 build\Offline 下，并将 Notices 和 README.md 放入 build。离线模型来自 [X-ASR 流式 480 ms 中英双语 INT8 版本](https://k2-fsa.github.io/sherpa/onnx/x-asr/index.html)，许可、下载地址、校验值和模型处理方式见 Notices\NOTICE.txt。

引擎的 /test、/controls-test、/interaction-test、/providers-test 和 /protocol-test 使用本机测试数据。/health 返回 0 表示就绪，1 表示未就绪，2 表示正在听写。设置端的 /probe 检查与后台引擎的连接。/hybrid-test 从当前目录读取 fixture.pcm，使用模拟云端和真实离线模型，不采集麦克风。独立浏览器测试需先生成引擎，再运行 `dotnet run --project ..\validation\Validation.csproj -c Release`。浏览器测试使用单独的 WebView2 测试配置目录。

## 来源

音柱参考了 [Handy 的分频电平平滑显示](https://github.com/cjpais/Handy/blob/main/src/overlay/RecordingOverlay.tsx)，本版本自行实现四路电平显示和简洁的原生窗口动效。麦克风提示时机依据微软 [waveInStart](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveinstart) 的启动结果。输入框重建后只对同一位置、同一父控件及标识等信息相符的输入框尝试重连，依据 [AutomationId 的作用范围](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomationelement-get_cachedautomationid)。

输入框重试依据微软对[焦点元素可能在查询中失效](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationclient/nf-uiautomationclient-iuiautomation-getfocusedelement)和[窗口切换期间句柄可能短暂失效](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguithreadinfo)的说明。

[VoicePaste](https://github.com/that-yolanda/voicepaste/tree/de1c406e3cfccbe9a377eda3601cacc83a648134) 的 MIT 许可随附于 Notices/VoicePaste-LICENSE.txt 和软件内「关于与许可」。原声音效由 assets/sounds 转为 WAV。悬浮栏沿用 shared.rs 的尺寸和四条波形的比例，使用原生 Windows 分层窗口绘制。

音效选择与词典设计参考 [Handy](https://github.com/cjpais/Handy) 和 [CapsWriter-Offline](https://github.com/HaujetZhao/CapsWriter-Offline)。实时识别参数、连接复用与费用依据[千问客户端事件](https://platform.qianwenai.com/docs/api-reference/speech-recognition/qwen-asr-message/client-events)、[服务端事件](https://platform.qianwenai.com/docs/api-reference/speech-recognition/qwen-asr-message/server-events)、[最佳实践](https://platform.qianwenai.com/docs/developer-guides/speech/best-practices)和[北京模型价格](https://platform.qianwenai.com/docs/models/qwen-audio-3-1-asr-flash-message)。

