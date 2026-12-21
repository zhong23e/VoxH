# 更新记录 · Changelog

[简体中文](README.md) · [English](README.en.md)

## Unreleased

## 4.4.0

- 手打、粘贴、退格或移动光标后，仅允许回改随后新写入且可核对的听写内容。Corrections resume on verified speech after a manual edit.
- 在可确认的输入框中并行准备麦克风。停顿时将尾字等待上限从 100 毫秒缩短到 35 毫秒。Prepare capture during focus checks and reduce tail buffering during pauses.
- 输入法提交后重新核对组词状态。断网接续时避免按字符数猜测并跳过新词。Recheck stale composition after commit and preserve new words during offline recovery.
- 支持中文口述版本号、显卡型号和可选单位换算，保护更多文件名和标识符。Format spoken versions, GPU models and optional units while preserving technical literals.
- 增加一次性输入框检测，服务对比列出上次成功的首字耗时与连续失败次数。Inspect a field without typing and review recent latency and failure streaks by service.

## 4.3.0

- 同一输入框中延长组词保护，隔离粘贴和撤销。Protect active composition, paste and undo in the focused editor.
- 减少退格后补字以及临时结果回跳。Reduce echoed deletions and unstable interim rewrites.
- 增加分应用词典预览并保护网址、路径和代码。Preview vocabulary by app and preserve literal URLs, paths and code.
- 提供 MIT 授权、双语指南、校验清单和安装脚本。Add MIT licensing, bilingual guides, checksums and a Windows installer helper.

## 4.2.0

改进连接复用、无结果恢复和延迟诊断。Adaptive connection reuse, silent-cloud recovery and timing diagnostics.

## 4.1.0

新增语音快捷短语与 Lite 包。Voice shortcuts and a cloud-only Lite distribution.

## 4.0.0 – 4.0.1

新增首次使用引导、多账号和应用规则，修正标题栏主题。First-run setup, multiple accounts, per-app policies and title bar fixes.

[历史技术记录 / Earlier technical notes](src/README.md)
