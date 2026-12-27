# 隐私与安全

- 最近听写默认关闭。开启后最多在当前进程保留 10 条识别结果，每条最多 4096 个 UTF-16 代码单元。结果可能包含未写入或已删除的文字。锁屏、休眠、退出、关闭该选项或手动清空时释放引用。程序不会将历史写入文件、诊断或剪贴板。已识别的搜索、兼容和敏感窗口跳过历史。对敏感应用建议显式禁止听写。
- 按应用指定的模型只从现有配置选择。明确选择本地时该应用的音频仅在本机处理。全局仅本地覆盖应用的云端偏好。指定云端账号的应用不复用全局连接或备用云端。Codex 桌面版由 Windows 包身份识别，继承旧 ChatGPT 规则的禁止或严格检测限制。
- 按下听写快捷键后，部分已初步确认可写的标准输入框会在进一步检查焦点时并行开启麦克风。音频先在内存暂存，确认是同一输入框后才交给识别服务。检查失败或取消时清空未消费的缓冲。输入框检测独立运行，不启动麦克风，不保存检测结果。
- 默认只向当前所选服务发送音频。启用备用云端后，主服务发送音频前连接失败时，会尝试将本轮语音交给指定的备用账号。备用连接不带词典热词。Deepgram 使用境外地址。启用千问云端热词会额外发送部分词条。仅本地模式暂停云端识别、预热、云端握手测试、模型对比与在线更新检查。联网模式下手动确认测试连接会发送对应服务的鉴权信息。
- 每个账号的密钥分别受 Windows 当前用户 DPAPI 保护。其作用范围是当前用户，无法阻止同账户运行的软件读取凭据。不要提交或复制个人配置目录。
- 复现问题时优先用模拟服务和合成语音。提交问题只需写系统版本、VoxH 版本、服务名称、现象和脱敏步骤。不要附密钥、真实录音、个人词典、聊天正文或带鉴权信息的网络记录。
- 泄露密钥时立即在对应平台撤销并换新。安全问题请通过仓库的私密漏洞报告渠道联系维护者，若尚未开放该渠道，请勿公开敏感细节。
- 自定义服务必须使用可信的 WSS 地址。不要把密钥放在 URL 中，修改地址、模型或协议后应重新授权。导出的个人词典是明文文本，分享前检查内容。
- 更新包将执行本机代码。仅从可信渠道获取清单和软件包，保护安装路径和发布目录，维护者应在正式发布前配置代码签名。
- 应用规则按进程名匹配。兼容模式也要求能确认输入框类型和非密码状态。应用可能提供错误的辅助功能信息，建议为敏感应用选择禁止听写。报告包含版本、服务类型、设备状态和计时，不含密钥、录音、词典和窗口标题。

选择「公网 API」会向指定 HTTPS 转写端点发送分段 WAV、模型名、可选语言和独立的 Bearer 密钥。测试会发送一秒静音。请核对界面预览的端点和服务商的数据政策。公网转写不跟随重定向。密钥通过 Windows DPAPI 加密保存，绑定当前用户、端点和模型。「仅本地」不会调用此接口。

本机服务只连接本机回环地址。测试会发送一秒静音和可选密钥。请仅连接可信的本地服务。服务自身可能保存或转发音频，VoxH 不管理第三方服务的存储或模型驻留。

## 5.0 数据范围 · Data handling

- 选词纠错仅在按下 Ctrl + Alt + F8 后尝试读取短选区，最多接受 64 个字符。密码框和受限应用跳过。确认后会把替换规则存入个人词典。开启千问热词时，符合条件的词条可能发往千问。
- 模型对比只在确认后启动，向所选两个服务分别发送内置合成语音和各自的鉴权信息。可能计费，取消不能撤回请求。设备试音只在本机采集。
- 设备偏好含本机端点标识。选择保存统计时，累计文件包含数字和用于分组的账号摘要。诊断复制只使用已预览的项目，排除账号、地址、录音和词典。清除统计会移除历史。请勿分享原始配置或累计文件。
- GitHub 启动检查默认关闭。检查会向 GitHub 请求版本清单并携带 VoxH 版本。下载仅走允许的 HTTPS 主机，核对长度和摘要，取消后清理临时文件。摘要无法证明发布者身份。安装更新源独立运行。

Correction is explicitly triggered and accepts selections of up to 64 characters. Confirmed entries can be eligible for optional Qwen vocabulary uploads. The model comparison sends a synthetic sample to two chosen accounts and may be billed. Cancelling cannot undo requests. Device profiles contain local endpoint IDs. Optional on-disk statistics include numbers and opaque grouping keys. Copied diagnostics omit account identities, endpoint URLs, audio and dictionary entries. GitHub startup checks are opt-in and send the application version. File verification alone cannot authenticate the publisher.

## 安全报告 · Private reporting

如果仓库已启用私密报告，请用 [Report a vulnerability](https://github.com/zhong23e/VoxH/security/advisories/new)。暂未开启时，可公开请求开启该渠道，请勿透露问题细节。当前优先维护最新发布版本。

Use private vulnerability reporting when available. If it is unavailable, request a private channel without disclosing the issue. Fixes target the latest release. Do not post keys, account information, audio, window titles, logs containing authorization headers, or exported dictionaries.

Cloud mode sends audio to the selected provider. Optional backup accounts can receive speech if the primary fails before receiving audio. Optional Qwen vocabulary uploads transmit selected terms. Local-only recognition does not use cloud transcription. Cloud connection tests require an online mode.

Keys are protected for the current Windows user with DPAPI. This does not protect against programs running as that same user. Custom endpoints must be trusted. Block sensitive applications, particularly when using compatibility mode. Report suspected exposure to your provider and rotate affected credentials.

Unsigned packages should be obtained from the project release page and checked against the manifest. Protect the local Updates folder and any configured feed. Never install an update supplied in an issue comment.
