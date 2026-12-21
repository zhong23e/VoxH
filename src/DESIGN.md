# VoxH Settings — DESIGN.md

> 基于 `nexu-io/open-design` 9 段式设计契约规范，融合 **Notion 桌面端无框暖灰列表**、**Radix / Base UI 无障碍桌面交互语义** 与 **Emil Kowalski 高频工具动效克制法则** 制定。本文件为 `VoxH.Settings.exe`（WebView2 + HTML/CSS）的唯一视觉与交互真相源。

---

## 1. Visual Theme & Atmosphere

- **设计定位**：安静、精准、像文档与系统设置一样“零存在感”的 Windows 桌面实时听写配置面板。
- **核心美学原则**：
  - **0% 彩度（无跳色）**：全界面严格禁止任何金色、绿色、蓝色、橙色等高饱和装饰色与彩点；开关、滑块、进度条、选中态、主按钮全部只在暖中性灰阶的明度梯级内变化。
  - **去卡片化（Flat Editorial List）**：摒弃“大圆角深灰卡片套卡片”的 AI 模板感；主内容区采用纯净底色平铺、分组小标题 + `1px` 极细水平线 + 单行配置列表。
  - **原生独立感**：设置窗口独立于后台听写引擎 `VoxH.exe`，关闭后即释放 WebView2 进程，不影响 `Win + H` 常驻听写。

---

## 2. Color Palette & Roles

所有视觉颜色必须通过语义 CSS 变量消费，严禁在组件中硬编码十六进制色值。默认跟随 Windows 系统深色/浅色主题，支持用户在侧栏底部手动切换（跟随系统 / 浅色 / 深色）。

| 语义令牌 | 用途 | 浅色模式 (Soft Matte Light) | 深色模式 (Dark) |
| :--- | :--- | :--- | :--- |
| `--bg-canvas` | 主内容区画布底色 | `#EDECE8` | `#191918` |
| `--bg-sidebar` | 左侧导航栏与底栏底色 | `#E5E4DF` | `#20201F` |
| `--bg-subtle` | 轻量说明栏 / 输入框默认底 | `#E6E5E0` | `#222220` |
| `--bg-hover` | 行悬停 / 次按钮悬停底 | `#DEDCD6` | `#2C2C2B` |
| `--bg-active` | 侧栏当前页选中底 | `#DAD8D1` | `#2B2B29` |
| `--bg-seg-track` | 分段控制器外槽底 | `#E2E1DC` | `#232321` |
| `--bg-seg-thumb` | 分段控制器选中块底 | `#F4F3F0` | `#333330` |
| `--bg-popover` | 下拉菜单与居中模态框底 | `#F2F1ED` | `#222220` |
| `--border-hairline` | 区域与列表 `1px` 分割线 | `#DBD9D2` | `#2E2E2C` |
| `--border-control` | 按钮 / 输入框 / 预览框描边 | `#CECCC4` | `#353532` |
| `--border-focus` | 输入框聚焦实线描边（无发光） | `#3A3936` | `#8A8883` |
| `--text-primary` | 页面标题、行标题、主正文 | `#262523` | `#E6E6E4` |
| `--text-secondary` | 选项说明、次要文字 | `#5E5C57` | `#9B9A97` |
| `--text-muted` | 分组标题、占位符、弱提示 | `#86837C` | `#6E6D69` |
| `--control-on` | 开关打开 / 主按钮底 / 滑块进度 | `#2E2D2B` | `#D9D9D6` |
| `--control-on-ink` | 主按钮文字 / 开关打开圆点 | `#F2F1ED` | `#191918` |
| `--control-off` | 开关关闭滑槽 / 进度条底槽 | `#C6C4BC` | `#3A3A38` |
| `--control-off-thumb` | 开关关闭圆点 | `#F4F3F0` | `#B8B7B2` |
| `--bar-fill` | 耗时普通阶段进度条 | `#98958D` | `#6A6965` |
| `--bar-fill-final` | 耗时最终「首次上屏」进度条 | `#2E2D2B` | `#D9D9D6` |
| `--text-danger` | 仅限保存拦截/格式报错提示文字 | `#8F342D` | `#D47A72` |

---

## 3. Typography

- **字体栈**：
  - 正文与界面：`"Segoe UI", "Microsoft YaHei UI", -apple-system, sans-serif`
  - 等宽与规则：`Consolas, "Cascadia Mono", "Segoe UI", monospace`
- **字阶规范**：
  - `Page Title`：`20px` / Weight `600` / Line-height `1.35` / Letter-spacing `-0.01em`
  - `Page Subtitle`：`12.5px` / Weight `400` / `--text-secondary`
  - `Section Header`：`12px` / Weight `600` / `--text-muted`
  - `Row Title`：`13.5px` / Weight `500` / `--text-primary`
  - `Row Description`：`12px` / Weight `400` / `--text-secondary` / Line-height `1.45`
  - `Control Text`：`12.5px` / Weight `500`
  - `Metric Value`：`18px` / Weight `600` / `font-variant-numeric: tabular-nums`

---

## 4. Spacing & Layout

- **基准网格**：严格 `4px / 8px` 栅格。
- **窗口尺寸**：默认 `880 × 620`，允许调整大小（最小 `780 × 540`），DPI 自适应。
- **结构划分**：
  - 左侧导航栏：固定宽度 `196px`，内边距 `14px 10px`，右侧 `1px solid var(--border-hairline)`。
  - 右侧主内容区：单栏流式垂直滚动（定制极细暖灰滚动条），内容最大宽 `620px`，内边距 `28px 32px 36px`。
  - 底部常驻栏：固定高度 `52px`，背景 `--bg-sidebar`，顶部 `1px solid var(--border-hairline)`，左侧状态文案，右侧「取消」与「保存设置」。
- **页面信息架构（3 组 6 页）**：
  1. 核心体验：`听写与快捷键`、`识别与云端`、`输入与标点`
  2. 外观与词库：`悬浮与声音`、`个人词典`
  3. 监控与系统：`设备与用量`
  - 侧栏底部固定：`主题模式切换`、`关于与许可`。

---

## 5. Components

- **Button（三档）**：
  - Primary：高 `32px`，圆角 `6px`，实心 `--control-on` + `--control-on-ink`，无阴影。
  - Secondary：高 `30px`，圆角 `6px`，透明底 + `1px solid var(--border-control)`，悬停 `--bg-hover`。
  - Ghost：高 `30px`，圆角 `6px`，无框无底，悬停 `--bg-hover`。
- **Switch**：`34 × 20px` 胶囊槽 + `14 × 14px` 圆点；整行标题区可点切换；0 彩色、无发光。
- **Segmented Control（2–3 项短选）**：`--bg-seg-track` 底槽，内边距 `2px`，圆角 `6px`，滑块底 `--bg-seg-thumb`，无彩色描边。
- **Select Dropdown（4 项及以上）**：按钮外观 + 右侧 `▾`，正下方锚定展开轻量菜单，选中项左打 `✓`，支持键盘上下键与 `Esc`。
- **Input / Textarea**：高 `32px`，圆角 `6px`，`--bg-subtle` 底 + `1px solid var(--border-control)`；聚焦仅边线加深为 `--border-focus`，禁用外发光环。API Key 内置明文/密文眼睛切换；词典编辑区带细腻滚动条。
- **Slider**：`3px` 轨道 + `12px` 圆柄（拖拽扩至 `14px`）+ 右侧 `tabular-nums` 百分比。
- **Capsule Picker（4 选 1）**：四格等宽小预览窗，圆角 `6px`，选中态 `1.5px solid var(--text-primary)`，不染彩底。
- **Stats Strip & Modals**：4 项 KPI 用一整行 `1px` 竖线分隔条呈现；「速度详情」「关于与许可」「清空确认」全部采用同配色轻量居中模态框，消灭原生白底 `MessageBox`。

---

## 6. Motion & Animation

遵循 Emil Kowalski 高频桌面工具克制法则：
- **唯一缓动曲线**：`--ease-out: cubic-bezier(0.23, 1, 0.32, 1)`。严禁 `ease-in` 与弹簧回弹（bounce）。
- **允许动效（仅 5 处，时长 ≤ 150ms）**：
  1. 开关圆点横移与底色变化：`140ms var(--ease-out)`
  2. 分段控制器滑块横向移动：`150ms var(--ease-out)`
  3. 按钮按下微缩：`scale(0.98)`，`90ms var(--ease-out)`
  4. 下拉菜单与模态弹窗展开：`scale(0.98 → 1)` + `opacity(0 → 1)`，`140ms var(--ease-out)`（收起 `100ms`）
  5. 滑块拖拽手柄微扩（`110ms`）与悬停底色过渡（`100ms`）
- **零动画禁区（去 AI 味核心）**：
  - 切换左侧导航 Tab 时页面内容**零位移、零淡入漂移**（瞬间直切）。
  - 严禁空闲呼吸动画、假声纹跳动、流光边框、卡片悬停上浮阴影、底部弹出式 Toast。
- **系统适配**：强制支持 `@media (prefers-reduced-motion: reduce)` 自动归零全部动画。

---

## 7. Voice, Tone & Content

- 使用**简体中文**，技术专有名词保留英文（`Win + H`、`Message`、`Streaming`、`X-ASR`、`DPAPI`）。
- 文案直白、克制、不说教、不营销；大标题与状态提示去掉多余末尾句号，保持视觉干净。
- 禁用态选项明确在说明行内给出原因（例如「仅 Message 模型提供口语整理」「仅本地模式已暂停预热」）。

---

## 8. Brand Motifs & Assets

- 沿用 VoxH 3.1.4 的 `VH` 几何斜体连字图形（无底板、无方框，深浅主题分别使用 `#E6E6E4` / `#2C2C2B`）。
- 图标统一采用 `15 × 15px` 极细单色线性 SVG（`stroke-width: 1.5`，`linecap: round`），不填充彩色。

---

## 9. Implementation Rules

- 前端界面以单份自包含内嵌资源 `Control/ui.html`（内联 CSS + 原生 ES Module JS，零外部 CDN 依赖、完全离线秒开）打包进 `VoxH.Settings.exe`。
- WebView2 用户数据目录固定至 `%LOCALAPPDATA%\ZhongVoice\SettingsWebView2`，不在程序目录生成临时文件夹。
- C# 宿主窗体同步设置 `DWMWA_USE_IMMERSIVE_DARK_MODE` 与 `WebView2.DefaultBackgroundColor`，彻底消除启动闪白。
- 严格保留原有单实例互斥锁、`Bridge.cs` 共享内存指标同步、`/probe` 探针与 `/render` 自动截屏回归能力。
