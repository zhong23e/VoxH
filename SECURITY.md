# 隐私与安全

- 按下听写快捷键后，部分已初步确认可写的标准输入框会在进一步检查焦点时并行开启麦克风。音频先在内存暂存，确认是同一输入框后才交给识别服务。检查失败或取消时清空未消费的缓冲。输入框检测独立运行，不启动麦克风，不保存检测结果。
- 默认只向当前所选服务发送音频。启用备用云端后，主服务发送音频前连接失败时，会尝试将本轮语音交给指定的备用账号。备用连接不带词典热词。Deepgram 使用境外地址。启用千问云端热词会额外发送部分词条。仅本地模式不启动云端识别和预热。手动确认测试连接仍将联网，发送对应服务的鉴权信息。
- 每个账号的密钥分别受 Windows 当前用户 DPAPI 保护。其作用范围是当前用户，无法阻止同账户运行的软件读取凭据。不要提交或复制个人配置目录。
- 复现问题时优先用模拟服务和合成语音。提交问题只需写系统版本、VoxH 版本、服务名称、现象和脱敏步骤。不要附密钥、真实录音、个人词典、聊天正文或带鉴权信息的网络记录。
- 泄露密钥时立即在对应平台撤销并换新。安全问题请通过仓库的私密漏洞报告渠道联系维护者，若尚未开放该渠道，请勿公开敏感细节。
- 自定义服务必须使用可信的 WSS 地址。不要把密钥放在 URL 中，修改地址、模型或协议后应重新授权。导出的个人词典是明文文本，分享前检查内容。
- 更新包将执行本机代码。仅从可信渠道获取清单和软件包，保护安装路径和发布目录，维护者应在正式发布前配置代码签名。
- 应用规则按进程名匹配。兼容模式可能无法辨认特殊控件的密码状态，建议为敏感应用选择禁止听写。报告包含版本、服务类型、设备状态和计时，不含密钥、录音、词典和窗口标题。

自建服务只连接本机回环地址。测试会发送一秒静音和可选密钥。请仅连接可信的本地服务。服务自身可能保存或转发音频，VoxH 不管理第三方服务的存储或模型驻留。

## 安全报告 · Private reporting

如果仓库已启用私密报告，请用 [Report a vulnerability](https://github.com/zhong23e/VoxH/security/advisories/new)。暂未开启时，可公开请求开启该渠道，请勿透露问题细节。当前优先维护最新发布版本。

Use private vulnerability reporting when available. If it is unavailable, request a private channel without disclosing the issue. Fixes target the latest release. Do not post keys, account information, audio, window titles, logs containing authorization headers, or exported dictionaries.

Cloud mode sends audio to the selected provider. Optional backup accounts can receive speech if the primary fails before receiving audio. Optional Qwen vocabulary uploads transmit selected terms. Local-only recognition does not use cloud transcription. Testing a connection is a separate network action.

Keys are protected for the current Windows user with DPAPI. This does not protect against programs running as that same user. Custom endpoints must be trusted. Block sensitive applications, particularly when using compatibility mode. Report suspected exposure to your provider and rotate affected credentials.

Unsigned packages should be obtained from the project release page and checked against the manifest. Protect the local Updates folder and any configured feed. Never install an update supplied in an issue comment.
