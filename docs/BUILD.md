# 开发与测试 · Build and test

Windows x64 · PowerShell 7 · Git · .NET 8 SDK · .NET Framework 4.8 SDK (x64 TlbImp.exe) · NuGet.org · WebView2

在源码根目录运行。Run in the source root. Use separate folders for clean builds. No provider keys are needed for these tests.

```powershell
.\build.ps1 -Lite -Test
.\build.ps1 -Test
dotnet run --project validation/Validation.csproj -c Release
```

- Lite 编译到 `build-lite`。默认构建在 `build` 中额外生成离线工作进程，源码不含权重。Lite outputs to `build-lite`. The default build includes a worker but no model.
- 找不到 TlbImp 时指定 `-TlbImpPath`。If the .NET Framework SDK is in another location, pass the full path to x64 TlbImp.exe.
- 使用完整便携包的 `current\Offline\Balanced` 可重跑本地接续测试。Use that folder from a verified full release for the local fallback suite.

```powershell
.\build.ps1 -ModelDir 'D:\Apps\VoxH\current\Offline\Balanced' -Test
```

[模型来源和转换记录 / Original model and conversion details](../Notices/NOTICE.txt) · [模型文件校验 / Model hashes](../tools/Balanced.sha256) · [发布流程 / Packaging](RELEASE.md)

| 文件 / File | 职责 / Role |
| --- | --- |
| `src/Live.cs`, `EditorTarget.cs` | 快捷键、焦点与写入 / Hotkey, focus and output |
| `src/Core.cs`, `RevisionControl.cs`, `EditBoundary.cs` | 会话、临时结果和手打边界 / Session, partials and edit protection |
| `src/Connection.cs`, `CloudStreams.cs` | 连接与云端协议 / Connections and adapters |
| `src/Control`, `src/Offline` | 设置界面与按需工作进程 / Settings and on-demand worker |
| `validation` | 合成音频和输入框夹具 / Synthetic audio and editor fixtures |

离线工作进程退出、实际输入法选词、实体麦克风和快捷键冲突需要在目标设备验证。Automated tests use simulated services. Test physical microphones, input methods, hotkey conflicts and worker exit on target devices.

## 5.0 可复现实验 · Reproducing the checks

完整构建执行后，在源码根目录用 PowerShell 7 运行。每次使用独立输出目录。模拟套件使用内存连接和内置合成语音。控件及渲染测试需要可用的 Windows 桌面。模型测试会读取默认录音端点状态，不采集声音。

After a full build, run from the source root. The fixtures use in-memory services and synthetic audio. Use an interactive Windows session for UI checks. The hybrid suite inspects endpoint state without recording.

~~~powershell
$root = (Get-Location).Path
$run = New-Item -ItemType Directory -Path ("lab/check-" + [guid]::NewGuid().ToString("N"))
Copy-Item validation/fixture.pcm $run.FullName
foreach ($case in '/v5-test','/controls-test','/route-bench','/hybrid-test','/soak-test') {
    $p = Start-Process "$root\build\VoxH.exe" -ArgumentList $case -WorkingDirectory $run.FullName -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode) { throw "$case failed ($($p.ExitCode))" }
}
foreach ($case in '/render','/render-en') {
    $dir = New-Item -ItemType Directory -Path (Join-Path $run.FullName $case.Substring(1))
    $p = Start-Process "$root\build\VoxH.Settings.exe" -ArgumentList $case -WorkingDirectory $dir.FullName -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode) { throw "$case failed ($($p.ExitCode))" }
    Get-Content "$dir\ui-state.txt"
}
~~~

- `v5.txt` 覆盖停顿换段、强制换段、回执缺失、排队时停止、账号隔离、词典、设备偏好与下载校验。`soak.txt` 以每帧 20 ms 发送 15,250 帧，约 305 秒，检查顺序、次数和两段回执。
- 5.0.1 新增受损输入权限、按应用选择模型、快捷键冲突、耳机重连、双语诊断与短句结束帧模拟。完整版 `hybrid-results.json` 的 `invalidJson` 和 `stuckSend` 场景使用内存 WebSocket 和真实本地模型，验证损坏响应与音频发送停滞后的结果。
- `hybrid-results.json` 使用固定的 2.73 秒样本和相同的 Balanced 权重。`first` 是模拟会话到首个回调的毫秒数。`timings.txt` 记录失效连接和四账号无响应。分别在 4.8 和 5.0 的独立目录执行后两项，保留原始输出供对照。
- `/route-bench` 的 `synthetic` 行使用相同样本和内存连接，新连接延迟设为 550 ms。先测没有上一段回执的情况，再测 5 次 120 ms 后可复用和 1 次 720 ms 后可复用。比较 `first` 时分开统计三种情况。`other` 必须为 0，接收方须逐字节匹配全部样本。模拟服务收到首包即返回，耗时不代表真实云端识别速度。
- The 305-second run checks frame order and task boundaries. Use the same fixture, weights and host for both builds. The hybrid suite measures first callback from session start. It does not measure physical microphone latency or real cloud accuracy.

| 本机观察 / Local observation (ms) | 4.8.0 | 5.0.0 开发版 / Development |
| --- | ---: | ---: |
| 纯离线首个回调 / Offline first result | 1763 | 1768 |
| 云端静默转本地 / Silent cloud to local | 5435 | 5399 |
| 复用连接失效后重连 / Stale connection | 665 | 660 |
| 四账号无响应 / Four stalled accounts | 3209 | 3214 |
| 主动中止至工作进程退出 / Abort to worker exit | 67 | 21 |
| 静音停止至退出 / Quiet stop to exit | 24 | 16 |

连接类两行取三次中位数，其余各一次。均在同一台 Windows x64 机器测得，负载与缓存状态可能不同。数据不足以证明持续提速。The two connection rows are medians of three trials. Other rows are single runs. Load and cache state can affect results.

### 兼容性检查 · Editor coverage

| 输入场景 / Scenario | 验证内容 / Coverage |
| --- | --- |
| WebView2 输入框、搜索框、多行、聊天与富文本 | 允许可编辑字段，验证选区与光标前缀 / Editable fields, selection and text before caret |
| Windows TextBox、RichTextBox | 常规输入与快速切换 / Standard fields and rapid switching |
| 密码、只读、禁用、普通按钮和非编辑列表 | 拒绝写入 / Reject writes |
| 延迟创建、焦点丢失、窗口切换 | 重试、停止和丢弃迟到结果 / Retry, stop and discard stale results |
| 真实聊天软件、游戏、自绘控件、实体快捷键与输入法 | 需在目标应用人工复核。兼容模式仅追加 / Manual verification needed. Compatibility mode appends only. |

独立测试共 63 项，运行后查看 `browser-fixtures.txt`。真实麦克风切换、音乐外放、千问长会话与无停顿切词仍需实机试用。The 63 fixture checks cannot establish behavior in every third-party app or at actual speech boundaries.
