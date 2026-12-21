# 贡献指南

1. 新服务要有独立的配置标识、固定的加密连接地址、密钥文件和鉴权逻辑。保持旧配置的枚举编号，未知服务按仅本地处理。
2. 流式协议应将临时文本、最终文本及毫秒时间戳交给同一套输入逻辑。不得将音频转发给未选择的厂商。默认禁用空闲预热。
3. 用模拟连接覆盖鉴权、分包、句子修订、停止、断线和密钥隔离。通过 `./build.ps1 -Test`。若涉及焦点兼容，构建后运行 `dotnet run --project validation/Validation.csproj -c Release`。
4. 提交前检查依赖许可证和 Notices。避免提交真实音频、密钥、个人配置、测试截图、模型权重或生成目录。

## 回归检查

- 使用 /providers-test 覆盖同一服务多个账号、密钥隔离、备用顺序、应用权限、口令处理。请勿向真实平台发送测试语音。
- 在独立可写目录运行 VoxH.Settings.exe /render，检查 ui-state.txt 和 Welcome-1 至 Welcome-3。系统关闭动画时允许静态画面。背景源文件为 src/Control/soundfield.js，直接嵌入设置程序。
- 自动化夹具覆盖 WebView2 和原生编辑控件。发布前另在浏览器、Codex、Antigravity 和常用聊天软件验证第一次聚焦、手打混入、切换目标、Enter 停止、密码框拦截。不要把模拟连接或控件测试标作厂商实测。

## Pull requests

从最新主分支创建小范围改动，说明使用场景、验证步骤和已知限制。涉及可见行为时更新中英文首页、相关文档和 CHANGELOG 的 Unreleased 小节。请遵守现有 MIT 授权以及第三方素材许可。

Start with a focused change on the current main branch. Include the use case, test steps and known limitations. Update both READMEs and the Unreleased section for visible changes. Keep third-party attribution intact. Contributions are submitted under the project MIT license.

Run `./tools/Check-Project.ps1` and `./build.ps1 -Test` on Windows. For focus changes run the [editor fixtures](docs/BUILD.md). Include a regression case for stop, late output or manual edits when applicable. Use synthetic services and sample phrases. Never submit provider credentials, recordings, private dictionaries or identifying screenshots.

When adding a provider, isolate account credentials and test authorization, partials, finals, cancellation, disconnects and failover. Avoid sending audio to another service after transmission starts. Do not introduce idle microphone capture or paid background requests.
