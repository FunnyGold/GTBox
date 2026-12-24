# GTBox 1.87.73 更新说明（Round105；ponytail；翻译中心按钮重排 + 更新与关于开源组件说明）

按用户 2026-12-25 新请求，仅改构造前端2文件（`ConstructivistShellWindow.xaml` / `.xaml.cs`，+73/-2 + 版本号7；后端/VM/其它页未改）：

## 1. 翻译中心按钮移位
- 从 header 右StackPanel移除“漏翻检查”（AuditResidueCommand）和“试翻一段”（TrialCommand）；header保留导入译文/导出译文/提取文本。
- 两按钮移至主操作行“重新翻译…”（RetranslateButton）右侧、“翻译任务状态”文本前：`重新翻译… → 漏翻检查 → 试翻一段 → 状态`；保留原 Command/Style/Foreground/文案，补合理ToolTip与AutomationId `AuditResidueButton`/`TrialTranslateButton`。
- 真实Debug H UIA（严格同行容差≤1，9/9 True）：Retranslate left842/top268/h36；漏翻检查 left946/top268/h36；试翻一段 left1038/top268/h36；状态文本 left1130/top279；header导出译文1394/top200、提取文本1486/top200。修复了初版两按钮底部margin差导致低4px（Margin改0,0,8,8）及generic must-fix。

## 2. 更新与关于页新增“OPEN SOURCE · 开源组件”卡片
- 新卡片 `OpenSourceComponentsCard`（AutomationId/Name=开源组件，位于ScrollViewer内右列更新卡之后/联系卡之前，纸底#F5EEE0、粗黑边2px、红色小标题），显示真实使用的开源组件、版本、许可证、用途与上游URL，并配6个安全打开按钮（Tag硬编码https→OnOpenOpenSourceClick Process.Start(UseShellExecute=true)+catch）：
  1. **.NET 10 Runtime / WPF — MIT** — 运行时/桌面UI — https://github.com/dotnet/runtime 、https://github.com/dotnet/wpf
  2. **System.Drawing.Common 10.0.0 — MIT** — 图标/图像处理 — https://github.com/dotnet/winforms （NuGet projectUrl核实）
  3. **ZstdSharp.Port 0.9.1 — MIT** — Zstandard解压（Godot等资源）— https://github.com/oleg-st/ZstdSharp （nuspec projectUrl核实）
  4. **LLVM libunwind（LLVM-MinGW工具链静态链接进 own-locale x64/x86 gtbox_locale_hook.dll）— Apache-2.0 WITH LLVM-exception** — https://github.com/llvm/llvm-project/tree/main/libunwind
  5. 单独说明：**Microsoft Edge WebView2 SDK/Runtime — 微软专有组件（按Microsoft许可，不是开源组件）** — https://learn.microsoft.com/microsoft-edge/webview2/
- 真实Debug H进入更新与关于页：UIA完整读到组件名称/版本/许可证/URL/WebView2非开源说明及6按钮。**首轮H1.87.73 UIA门禁发现新按钮Height28违反全局标准36px（6项control-height-36px违规、page5失败），已把6按钮恢复标准36px并重build**；最终H UIA 97/97、6/6全PASS。
- generic只读复核：按钮同行/开源内容真实/URL/许可/安全最终 **Ship无must-fix**。

## 验收/门禁
- 外部audit Debug build0错；完整隔离selftest **1564/1564 PASS**（源`selftest-20261225-025901.log`含margin修复；开源按钮高度修复后H重测）。
- **H1.87.73最终**：prod `1.87.73+d46d57283496ec86acb2e152ed09c213fd369dbd`；首次selftest **1567/1567 PASS**（`h18773b-selftest\logs\selftest-20261225-032620.log`）；库80/0；全页UIA **97/97、6/6 PASS**（`r105-uia-smoke-H18773-final`）；聚焦UIA **46/46 PASS**（`r105-focused-H18773-final`）；Setup **96,102,202B** / zip **105,522,895B**；H dist仅1.87.73；镜像删68保留 **69–73五版**；build-info clean=True commitd46d5728。
- 报告：`docs\evidence\translate-buttons-opensource-r105-2026-12-25.md`；轻证据 `tools\compat-ui\evidence\chona-r105\`（selftest/UIA/截图/summary）；外部audit `r105-move-buttons-opensource\chona`；`docs\evidence\ui-selection-progress-r101` 的历史不相关。
- 如实未验：真实点击“打开上游”外部浏览器未执行（handler/Tag/URL静态+UIA验证）；窄窗换行/像素观感未人工逐点；100%DPI/1280×860实测。未push/Release/签名。
