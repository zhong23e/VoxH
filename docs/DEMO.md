# VoxH 演示 · Dictation demo

![语音与键盘交替输入 / Voice and keyboard](assets/voxh-mixed.gif)

5.0.0 开发版演示把合成语音实时送入本地识别引擎，用脚本插入应用名和逗号。独立演示页按原时间回放引擎的写入事件，胶囊由 VoxH 的绘制代码生成。画面里的快捷键是操作提示。该演示不测试物理键盘、麦克风、真实应用焦点或云端延迟。

The 5.0 development build feeds synthetic speech to the local engine at normal speed. A script types the app name and comma. The demo field replays the resulting edit events at their original timestamps. The capsule uses VoxH’s renderer. Shortcut labels illustrate the controls. This is not a recording of physical keys, microphone capture, third-party editor focus or cloud latency.

| 时间 / Time | 内容 / Scene |
| --- | --- |
| 00:02 | 离线实时听写 / Live local recognition |
| 00:10 | 说话中间插入 VoxH / Scripted typing between spoken phrases |
| 00:18 | 停止后丢弃迟到结果 / Ignore late results after stopping |

同目录发布材料中的 27.7 秒 MP4 含中英文可选字幕，另有 SRT。上方 GIF 是 8.33 秒的混合输入片段。演示使用开发快照，不作为最终版性能测试。

The separate 27.7-second MP4 includes selectable Chinese and English subtitles, with SRT files alongside it. The GIF is an 8.33-second mixed-input excerpt from a development build.

## 可选的真人录制方案 · Optional live recording

目标是用 25 至 35 秒展示一次真实听写，重点是边说边写、手打插入、随时停止。只需要原始素材，不必自己配乐、剪辑、加速或加字幕。应用演示要保留真实首字时间。

## 拍摄准备

1. 关闭消息通知，换成空白工作桌面。关掉同步剪贴板提示和可能弹出私密内容的应用。提前配好麦克风，录制前先试一句。
2. 建议 OBS 或系统录屏，横屏 1920 × 1080，60 fps 优先，30 fps 也可以。选择整屏采集，包含鼠标、按键提示音和悬浮胶囊。单独录窗口可能漏掉胶囊。麦克风和系统声有条件就分轨。先录五秒确认画面和声音。
3. 打开同目录的 [record.html](record.html) 并按 F11，或者使用空白记事本。网页只提供普通文本框，不联网、不录音、不保存、不模拟识别。按 Win + H 时使用真正的 VoxH。把胶囊提前拖到输入区右下方，避开文字。
4. 每段头尾留两秒。保持原速，出现小停顿没关系。每段可以录两遍。不要拍密钥、账号、个人词典正文、聊天历史或 API 控制台。

## 必录三段

| 文件名建议 | 动作和台词 | 画面重点 |
| --- | --- | --- |
| `01-live.mp4` | 点击空白输入区，按一次 Win + H，说“明天下午三点开会，记得带上项目资料”。看到文字后按 Win + H。 | 胶囊出现、真实首字、连续写入、停止 |
| `02-mixed.mp4` | 另起空白画面，说“帮我打开”，稍停，自己手打 `VoxH`，接着说“的设置页面”，最后按 Win + H。 | 尽量一镜到底，手打过程和听写持续状态要看得清 |
| `03-stop.mp4` | 说“就写到这里”，等文字出现就按 Win + H，接着再说“这句不用记录”，停两秒。 | 胶囊消失，后一句没有进入输入框 |

## 可选镜头

- `04-local.mp4`　先选好仅本地模式，在安全的测试电脑上断网，再打开记事本听写“没有网络也可以继续记录”。拍得到离线状态即可。不要中断工作中的网络连接。
- `05-terms.mp4`　个人词典 → 本机试改 → Codex，输入 `type script 和 web socket`。只展示试改区域，避开个人词条。
- `06-tray.mp4`　退出设置窗口后照常 Win + H，轻轻拖动胶囊，结束后再启动一次，展示位置保留。
- `07-english.mp4`　重开空白输入区，说 “Let's meet tomorrow at three.” 并按 Win + H。英文版首页可用这一段。

## 交付

原始文件保存在项目外或已忽略的 `recordings` 文件夹。把文件夹路径告诉维护者，注明允许公开哪些片段、是否保留人声。录制素材不放进源码仓库。成片建议输出 1080p MP4、静音短预览及中英文字幕。发布后在两份 README 的快速开始下方插入同一个真实演示链接。

**English brief** — Record the whole screen so the floating overlay is visible. Keep the original speed and leave two seconds at each end. Record one live sentence, one uninterrupted voice–keyboard–voice take and one hard stop followed by an untranscribed sentence. Use a blank test field. Keep raw audio, account information and private dictionaries out of Git.
