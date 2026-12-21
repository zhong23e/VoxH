# 识别服务 · Recognition providers

[安装 / Install](INSTALL.md) · [隐私 / Privacy](../SECURITY.md)

![本地和云端选择 / Local and cloud choices](assets/welcome.png)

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

## 不开麦测试词典 · Try the dictionary without recording

打开「个人词典 → 本机试改」，选择 Codex，输入 `type script 和 web socket。`。开启内置术语和应用自动适配后，可预览 `TypeScript 和 WebSocket`。个人词典支持每行一个 `听成的词=正确写法`。

Open **个人词典** (dictionary), find **本机试改** (local preview), select Codex and try the line above with built-in terms and app profiles enabled. Add one `heard=preferred` pair per line.

![本机试改 / Local dictionary preview](assets/dictionary.png)
