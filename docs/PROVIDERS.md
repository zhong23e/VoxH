# 识别服务 · Recognition providers

[安装 / Install](INSTALL.md) · [隐私 / Privacy](../SECURITY.md)

![麦克风与听写语言 / Microphone and dictation language](assets/welcome.png)

## 无需密钥 · Without an account

完整版选择「本地听写」。已设置过的用户可在「识别与云端」选择「仅本地」并保存。离线工作进程按需启动，停止时释放。Lite 不含本地模型。

Choose **本地听写** on first run, or select **仅本地** in **识别与云端** and save. Full releases include the model. Lite does not.

## 云端 · Bring your own key

在「识别与云端」选择服务和账号，填写对应密钥，按需测试连接并保存。请在程序内输入密钥，不要把它发给 Agent。测试连接需要联网。握手成功仍可能遇到账户额度或模型授权问题。

Open **识别与云端** (recognition and cloud), choose a provider and account, enter your key inside VoxH, optionally test the connection, and select **保存设置** (save). Do not give keys to an agent. A successful connection cannot guarantee quota or model access.

| 服务 / Provider | 选择 / Configuration | 常见问题 / Check |
| --- | --- | --- |
| [千问 / Qwen](https://platform.qianwenai.com/home/api-keys) | 北京地域 ASR 3.1 Message 或 Streaming / Beijing region, choose one mode | 密钥所属地域与可用模型 / Key region and model access |
| [豆包 / Doubao](https://docs.volcengine.com/docs/doubao-voice/bidirectional-streaming-automatic-speech-recognition-websocket?lang=zh) | 火山引擎新版 API Key，流式识别 2.0 / Current API key for streaming ASR | 资源 `volc.seedasr.sauc.duration`。旧版 App ID 和 Token 组合不适用 / Check the resource ID and credential type |
| [Deepgram](https://developers.deepgram.com/reference/speech-to-text/listen-streaming) | Nova-3，多语种 / Nova-3 multilingual | 项目密钥，音频发往 `api.deepgram.com` / Project key, check data residency |
| 自定义 / Custom | 选择兼容协议，填写完整 `wss://` 地址和模型或资源 ID / Choose the matching protocol, WSS endpoint and model or resource | Deepgram Token/Bearer 或豆包协议。普通聊天和文件上传 API 不适用 / Streaming protocols only |

自动模式可选备用云端。只有主账号尚未发送语音时才尝试下一个云端。发送后断线，完整版可尝试本地接续。千问热词上传可单独关闭。更改自定义地址后重新授权，不把密钥写入 URL。

Backup cloud accounts are opt-in in automatic mode. Another cloud account can be tried only before audio is sent. Full builds may fall back locally after a disconnect. Qwen vocabulary uploads are optional. Reauthorize custom endpoints after changing them. Never embed secrets in URLs.

## 模型、备用账号与比较 · Model preferences

在「识别与云端 → 添加账号」或「编辑 → 模型偏好与专用词典」选择语言、连接等待、专用词条和千问热词。应用词条优先，其次是账号词条和个人词典。备用连接只在本机替换词条。仅本地识别独立使用全局语言。切换主账号后，请按需重新启用备用顺序。

- 完整版自动模式默认等待 2.8 秒，备用账号共享有限的剩余时间，最多额外约 1.8 秒。无备用路径时保留 13 秒连接窗口，命名账号指定的超时优先。连接后等待文字是另一项计时。
- 发送音频之前，可按顺序尝试其他账号。已经发送音频的云端任务只在原账号上换段。短暂断线时完整版自动模式可用最近十秒内尚未确认的音频在本机接续，可能丢词或重复。
- 「测试连接」只验证握手。「对比模型」必须选择两个不同的已保存账号，确认后按顺序各发送一次 2.73 秒中文合成语音，可能产生两笔费用。不开麦、不发送个人词典。取消无法撤回已发出的请求。仅本地模式禁用两种云端测试。
- 比较结果是从启动样本测试到首个非空结果的时间，包含联网时间。当前账号历史使用开口到首次上屏的时间。两项口径不同，单个中文样本不能判断英文准确率。

Edit a named account to override language, connection timeout, vocabulary and Qwen hotwords. App rules take precedence over account and personal entries. Backups use local replacements only. Offline dictation uses the global language. Switching primary accounts disables cloud fallback until you enable it again.

Automatic full builds allow 2.8 seconds by default plus up to about 1.8 seconds shared across backups. Without an alternative route, the default is 13 seconds. Explicit account deadlines take precedence. A started task never moves its audio to another cloud. Local recovery can reuse up to ten seconds of unconfirmed audio, with possible gaps or repetitions.

**Test connection** checks authentication at handshake time. **Compare models** sends the same 2.73-second synthetic Mandarin clip once to each of two different saved accounts after confirmation. Both may charge. Cancelling cannot recall requests. No microphone or dictionary is used. Offline mode disables both cloud tests. Comparison measures time from test start to first result, including connection setup. Account history measures speech onset to first write.

## 不开麦测试词典 · Try the dictionary without recording

打开「个人词典 → 本机试改」，选择 Codex，输入 `type script 和 web socket。`。开启内置术语和应用自动适配后，可预览 `TypeScript 和 WebSocket`。个人词典支持每行一个 `听成的词=正确写法`。

Open **个人词典** (dictionary), find **本机试改** (local preview), select Codex and try the line above with built-in terms and app profiles enabled. Add one `heard=preferred` pair per line.

![本机试改 / Local dictionary preview](assets/dictionary.png)

## 公网 API / Public API

「识别与云端 → 识别策略 → 公网 API」可直连兼容 OpenAI 音频转写的 HTTPS 服务，无需自建服务。填入服务商给的基础地址、模型 ID 和 Bearer 密钥，再测试、保存。域名或以 /v1 结尾的地址会自动补齐 /v1/audio/transcriptions，也可填完整端点。请核对界面显示的实际 POST 地址。聊天补全地址不能用于语音转写。

测试会发送一秒静音。听写在停顿或满 12 秒时上传 WAV，每段请求一次，可能计费。等文字出现后再结束听写。此模式不使用云端备用账号，本地应用规则仍优先。仅本地模式不会调用公网 API。

Choose **Public API** for OpenAI-compatible HTTPS speech transcription. Enter the base URL or full endpoint, model ID and Bearer key. Verify the displayed POST target. The test sends one second of silence. Dictation uploads WAV segments at pauses or after 12 seconds. Charges may apply. Wait for the words to appear before stopping.

## 自建模型 / Local transcription server

完整版与 Lite 均可连接已运行的本机语音转写服务。选择「本机服务」会启用「仅本地」。输入完整接口路径，例如 `http://127.0.0.1:8000/v1/audio/transcriptions`。模型名填写服务实际提供的 ID。允许 localhost、127.0.0.1 和 [::1]，禁用代理及重定向。密钥可留空。测试按钮只发送一秒静音。

Both editions support a running loopback HTTP(S) service. Choose **Speech services → Local server** and enter the full path. Use the model ID served by your deployment. Optional bearer keys are protected separately and bound to the endpoint and model. Test sends one second of silence. No proxy, redirects or cloud fallback.

- POST multipart/form-data with `file` (mono PCM16 WAV, 16 kHz), `model`, `response_format=json` and `language=en` in English mode. Return HTTP 200 and JSON `{"text":"Hello world"}`.
- 同一段语音可能发送多次以修正中间结果，最长 12 秒分段。停止立即取消等待，可能舍弃未上屏尾词。服务进程及其显存由部署者管理。请确认服务本身的日志和转发策略。
- Previews resend the growing utterance, capped at 12 seconds. Stopping cancels pending requests and drops unfinished words. The external service manages its own logging, forwarding, shutdown and GPU memory.

## 英文听写 / English dictation

Qwen [Message](https://help.aliyun.com/en/model-studio/qwen-asr-message-client-events) and [Streaming](https://help.aliyun.com/zh/model-studio/qwen-audio-asr-streaming-client-events) receive an English hint. [Deepgram](https://developers.deepgram.com/docs/models-languages-overview) uses English. [Doubao](https://docs.volcengine.com/docs/doubao-voice/large-model-streaming-automatic-speech-recognition-api-1?lang=zh), custom streaming endpoints and bundled recognition keep their own language detection. English formatting applies across providers.
