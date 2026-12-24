# Round105：翻译中心「漏翻检查/试翻一段」移入主操作行 + 更新与关于页「开源组件」卡片

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `b7c70c72`（H1.87.72）；**仅改 2 文件 `+73/-2`**：`src\GTBox.App\Views\ConstructivistShellWindow.xaml`(+65/-2)、`src\GTBox.App\Views\ConstructivistShellWindow.xaml.cs`(+10)；未改版本/未 commit/push/Release/其它页。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r105-move-buttons-opensource\chona\`（build-debug/runner/evidence\ui-real）；轻证据 `tools\compat-ui\evidence\chona-r105\`（selftest-r105-debug.log、ui-real-summary.json、ui-real-uia-translate-center.json、ui-real-uia-about.json、ui-real-translate-center.png、ui-real-about-opensource.png、ui-r105-console.txt、chona-r105-evidence.json）。

## 1. 实现
### A. 翻译中心按钮移位
- 从 header 右 StackPanel（Import/Export/Extract 所在高行）移除 `AuditResidueCommand`「漏翻检查」与 `TrialCommand`「试翻一段」；header 保留 导入译文/导出译文/提取文本 原顺序/样式。
- 在主操作行 `WrapPanel` 中 `RetranslateButton`（「重新翻译…」）之后、`TranslationTaskStateText`（「翻译任务状态」）之前，依次插入：
  1. `Command="{Binding AuditResidueCommand}"`，Style `CButtonPaper`，Foreground `#17140F`，Margin `0,0,8,8`（must-fix 对齐原主行按钮），TextBlock「漏翻检查」，补合理 ToolTip「漏翻检查：扫描当前项目里残留的未译 / 漏翻条目…」，新增 `AutomationId="AuditResidueButton"`、`Name="漏翻检查"`；
  2. `Command="{Binding TrialCommand}"`，Style `CButtonPaper`，Foreground `#17140F`，Margin `0,0,8,8`（must-fix 对齐原主行按钮），TextBlock「试翻一段」，补 ToolTip「试翻一段：先用少量条目试翻预览效果…」，新增 `AutomationId="TrialTranslateButton"`、`Name="试翻一段"`。
- 顺序：重新翻译… → 漏翻检查 → 试翻一段 → 翻译任务状态文本；命令/旧可见文案/样式/Foreground 保留。
### B. 更新与关于页「OPEN SOURCE · 开源组件」卡片
- 在 `UpdateAboutPage` ScrollViewer 左列 StackPanel 的 `YOUR DATA · 关于数据` Border 之后插入 `OpenSourceComponentsCard`（Background `#F5EEE0`、BorderBrush `#17140F`、2px、Padding16,14，`AutomationProperties.AutomationId="OpenSourceComponentsCard"`、`Name="开源组件"`），沿用纸底粗黑边+红色 Consolas 小标题「OPEN SOURCE · 开源组件」；在现有 ScrollViewer 内可滚动，不挤右列。
- 仅列实际使用并核实组件：
  1. **`.NET 10 Runtime / WPF — MIT`**（按 generic 建议明确 .NET 10 版本）— 用途「GTBox 运行时 / 桌面 UI」— URL 文本 `https://github.com/dotnet/runtime`、`https://github.com/dotnet/wpf` — 两个按钮 `OpenSourceDotnetRuntimeButton`/`OpenSourceDotnetWpfButton`。
  2. **`System.Drawing.Common 10.0.0 — MIT`** — 用途「图标 / 图像处理」— `https://github.com/dotnet/winforms` — `OpenSourceSystemDrawingButton`。
  3. **`ZstdSharp.Port 0.9.1 — MIT`** — 用途「Zstandard 解压（Godot 等资源）」— `https://github.com/oleg-st/ZstdSharp` — `OpenSourceZstdSharpButton`。
  4. **`LLVM libunwind（来自 LLVM-MinGW 工具链，静态链接进 own-locale x64/x86 gtbox_locale_hook.dll）— Apache-2.0 WITH LLVM-exception`** — 用途「own-locale 原生栈回溯 / 异常展开支持」— `https://github.com/llvm/llvm-project/tree/main/libunwind` — `OpenSourceLibunwindButton`（LLVM 版本按工具链表述，不虚构版本）。
  5. 单独一行说明：**`Microsoft Edge WebView2 SDK/Runtime：微软专有组件（按 Microsoft 许可，不是开源组件）`** + `https://learn.microsoft.com/microsoft-edge/webview2/` + `OpenSourceWebView2Button`（不列为开源）。
- 每个打开按钮 `Style=CButtonPaper` 小号 Height/MinHeight 28，`Tag=真实URL`，`Click="OnOpenOpenSourceClick"`，`AutomationId`/`Name`/ToolTip；各组件名称/许可证/用途/URL 为独立 TextBlock 可完整 UIA 读取。
- Code-behind 新 `OnOpenOpenSourceClick(object sender,RoutedEventArgs e)`：`sender is FrameworkElement { Tag: string url }` 非空→`Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })`，try/catch→`ThemedDialog.Error("打开链接失败："+ex.Message)`；不自动打开任何链接；不改其它逻辑。

## 2. 编译/自检/真实 Debug H
- 外部 audit 构建 Debug：**0 错误**；完整隔离 selftest 原 **1564/1564 PASS**（未新增后端断言；margin 对齐修复后源 `selftest-20261225-025901.log`，02:59:01；日志 `chona-r105\selftest-r105-debug.log`）；临时 `*_wpftmp.csproj` 清，repo 无 build；本代理无残留进程。
- 真实 Debug H（`r105…\build-debug\GTBox.exe`，隔离 Going Flat seeded Hdata/home，`GTBOX_NEWFRONT_PAGE=1`；H PID27012 主窗 `0x30FF8`；未启动游戏/未碰真实数据）：
  - **翻译中心 UIA 几何（9/9 checks True）**：`RetranslateButton` left=842 top=268 w96 h36；`AuditResidueButton` left=946 top=268 w84 h36；`TrialTranslateButton` left=1038 top=268 w84 h36；状态文本 left=1130 top=279。即 漏翻/试翻 位于重新翻译**右侧同一行**（三者 top 全=268、height 全36，完全同排；左缘单调递增 842→946→1038→状态1130；新按钮 Margin 已修 `0,0,8,8` 与原主行按钮一致）；两者不在 header 高行（header 的 导出 left1394 top200、提取 left1486 top200），header 仍留有 导入译文/导出译文/提取文本。`audit-trial-right-of-retranslate-same-row=True`、`audit-trial-not-in-header-high-row=True`、`header-keeps-import-export-extract=True`、`status-after-trial=True`。截图 `ui-real-translate-center.png`。
  - **更新与关于页 UIA**：点击导航「更新与关于」→`OpenSourceComponentsCard` 可见；完整读到 `.NET 10 Runtime / WPF — MIT`、`System.Drawing.Common 10.0.0 — MIT`、`ZstdSharp.Port 0.9.1 — MIT`、`LLVM libunwind…Apache-2.0 WITH LLVM-exception`、五组 URL、WebView2 专有组件（不是开源组件）与地址；6 个 OpenSource* 按钮 AutomationId 全部存在。`about-opensource-card-visible / about-four-components-licenses / about-urls-and-webview2-note / about-open-buttons / about-nav-clicked` 均 True。截图 `ui-real-about-opensource.png`；UIA 完整 names 保存在 `ui-real-uia-about.json`。
  - 两张截图及 UIA 存外部 audit+轻证据（本代理无图像输入未目视像素；坐标/文本由 UIA 实读；PNG 供 lead/library 视觉复核）。

## 3. 未验/风险（如实）
1. 仅 100%DPI/1280×860 真实 H；窄窗口/主操作行 WrapPanel 换行后布局未逐宽度截图；三按钮 top 全268/height36 完全同排（UIA 严格差≤1 通过）；header 高行不残留两按钮由 UIA rect 验证。
2. 未真实点击打开按钮（避免启动外部浏览器/违反不自动打开；Tag/URL/handler `UseShellExecute=true`+catch 通过静态+编译；UIA 已读地址文本与按钮 AutomationId）；未逐一验证浏览器可达性；卡片长文本在窄窗/ScrollViewer 内实际换行/滚动像素观感交 library 截图复核；未改 VM/版本/其它页。
3. 组件列表仅含指定核实项（未添加其它依赖）；.NET 明示 `.NET 10`（通用 `.NET 10 Runtime / WPF` 合并条目，两个上游 URL 分别按钮）；WebView2 专有组件说明不列入开源；LLVM 版本以 LLVM-MinGW 工具链静态链接表述，不虚构具体版本号；H1.87.73 build/library 回归待做；无本代理残留进程。
