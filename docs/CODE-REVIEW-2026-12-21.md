# VoxH 代码审查报告（2026-12-21）

审查范围：v4.8.0 全仓源码只读审查（安全 / 正确性 / 工程发布三路）。
总评：安全无高危，发布流水线扎实；正确性有三个确定性问题需修。

## 高优先级（正确性）

### 1. 豆包 / Deepgram / 自定义流式服务停止时丢尾字
- `src/Core.cs:141-147` 只有千问在 settle 时延迟取消，其他服务立即取消。
- `src/Core.cs:382-406` 麦克风停止后适配器仅在 `!discard && !mic.IsCancellationRequested` 时发结束帧，正常停止必然已取消，于是结束帧发不出。
- Deepgram `CloseStream`、豆包负序号结束包见 `src/CloudStreams.cs:47-49,102-105`。
- 触发：Win+H / Enter / 点击结束听写，最后约一句话 final 被截断。千问有 2.2 秒收尾，其他服务需等价路径。

### 2. 自绘应用兼容模式可能绕过密码框防护
- `src/EditorTarget.cs:96-104` UIA 异常时 `IsHardBlocked` 返回 `!IsFastFallback(...)`。
- `src/EditorTarget.cs:70-85` Flutter/Qt/微信/Terminal/Console 视为自绘兼容目标。
- `src/EditorTarget.cs:106-112` `TryFallback` 不再确认密码框；`src/FieldReview.cs:17-19` 兼容模式进入 fallback。
- 触发：自绘密码框 UIA 识别不了或 provider 抛异常时，听写文字可能打进密码框。建议 fail-closed。

### 3. 网络卡住约 14 秒整场失败且不切离线
- `src/Core.cs:162-164` 通道 720 帧约 14.4 秒；`src/Audio.cs:60-65` 满时抛 MicFailure。
- `src/Core.cs:140` FailMic 取消 cancel；`src/Core.cs:211-213` 离线 fallback 要求未取消，故不能切离线。
- `src/Core.cs:380` ready 后超时 6 分钟，单次 SendAsync 无停滞超时。
- 建议：发送停滞检测、丢弃旧音频或重连、允许切离线。

## 中优先级

- UIA Verify 超时后后台读取堆积：`src/Live.cs:392,408,443,462`，持续 Verify 无并发上限。
- Append-only 焦点 TOCTOU：`src/Live.cs:44-45,470-480,501-502`，145ms 窗口内同 HWND 切字段可能误写。
- 纯云端无停滞监控：`src/Core.cs:309,380`，服务端不返回可持续数分钟。
- 旧 session 清理无超时可与新 session 重叠占用麦克风：`src/Live.cs:445-448`、`src/Core.cs:170-176`。
- 跨线程字段竞态：`stamp`（`src/Core.cs:52-53,418` / `src/Live.cs:564-567`）、`cfg`（`src/Core.cs:249-251` / `src/Live.cs:506`），部分字段非 volatile。
- SendInput 部分成功后状态不一致：`src/Live.cs:497-503`。
- 豆包/Deepgram 去重可能重复或丢句：`src/CloudStreams.cs:62-65,141-148`。
- 千问单条结果超 64KB 终止且不切链路：`src/Core.cs:342,347-354,244-245`。
- UIA 选区/组词查询失败默认未选中未组词：`src/EditorTarget.cs:238-259`，与只读 fail-closed 不一致。

## 安全

- 【中】更新无代码签名、无清单签名，自动下载+自动应用：`src/Updates.cs:11-12,29-33` Trusted 只校验 https 任意 host；`src/Local.cs:31` AutoUpdate 默认开。推广前上签名或域名锁定+清单签名。SECURITY.md 已披露。
- 【低】自定义 WSS 允许内网/回环 host：`src/Local.cs:39-46`。密钥与地址强绑定（DPAPI entropy），风险低，可加私网二次确认。
- 【低】本机 endpoint 可 POST 任意回环端口/路径：`src/LocalEndpoint.cs:45-52`，localhost 钉死 127.0.0.1 防重绑定做对了。
- 【低】DPAPI 同用户可读、千问旧格式无 entropy、options.json 明文不含密钥：已披露。
- 【低】本地 IPC 命名对象无显式 ACL：`src/Bridge.cs:8,20-38`，同会话进程可触发/抢占。
- 查过没问题：WebView2 CSP 锁死、无 XSS 注入面、Process.Start 无命令注入、无路径穿越、日志不记密钥/音频/文本、全仓无写死真密钥。

## 工程 / 发布

- 【P1】确认 v4.8.0 Release 已公开且六资产齐全再推广，否则 README 下载链接 404。
- 【P1】代码签名缺失：SmartScreen 拦截 + 本地更新 feed 无签名校验。
- 【P2】NuGet 无锁文件/nuget.config/global.json，构建不可复现；Actions 未钉 commit SHA；dotnet-version 浮动。
- 【P2】`build.ps1 -Package` 非 Lite 不强制 ModelDir，可能打出装不上的完整包。
- 【P2】validation 依赖 src/obj/NativeUI.dll 构建顺序未写明；TlbImp 前置条件建议给报错对照。
- 【P3】Dependabot 版本更新未开；Offline csproj 硬编码 NuGet 路径；Lite zip 重跑覆盖；.gitignore *.png 全局排除。
- 强项：版本一致性强制校验、源码白名单导出+密钥扫描、模型哈希、源码重建验证、安装脚本 SHA256 校验、LICENSE/Notices 齐全、四个被排除旧文件不影响 clone 构建。

## 修复顺序建议

1. 尾字收尾（豆包/Deepgram/自定义）——用户可感知。
2. 密码框 fail-closed——安全底线。
3. 网络停滞与离线切换。
4. 更新签名（推广前）。
5. 其余中低项排期。
