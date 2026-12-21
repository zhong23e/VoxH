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
