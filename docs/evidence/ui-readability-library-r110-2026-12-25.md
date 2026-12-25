# Round110：运行方式弹窗可读性提升 + 游戏库选中横幅移除重复「打开翻译中心 →」

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `e9822734`（1.87.77；未 bump/未 commit/push；未碰 ElectronAdapter/RuntimeInjection）。改动仅 2 文件：`src\GTBox.App\RunModeDialog.cs`（重写可读性）、`src\GTBox.App\Views\ConstructivistShellWindow.xaml`（LibrarySelectedBanner 移除按钮及第4列）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r110-ui-readability\chona\`（build-debug、work\worldA、out\截图/UIA、before-r109-dialog.png）；轻证据 `tools\compat-ui\evidence\chona-r110\`（selftest-r110-debug.log、r110-summary.json、r110-library-banner.png、r110-dialog-after.png、r110-translate-center.png、r110-uia-*.json、r110-console.txt、chona-r110-evidence.json）。

## A. 运行方式弹窗可读性重做（RunModeDialog.cs）
- 字体明确 `new FontFamily("Microsoft YaHei")`（不再逗号混合 family），窗口 `UseLayoutRounding=true`、`SnapsToDevicePixels=true`、`TextOptions.SetTextFormattingMode(Display)`、`TextRenderingMode=ClearType`，并给每个 TextBlock/Button/RadioButton 同样显式设置（窗口不透明纸底 #F5EEE0、粗黑边3px 保留构成主义）。
- 尺寸：Width 840/Height 730，MinWidth 700/MinHeight 520；内容放 ScrollViewer（纵向 Auto/横向 Disabled）防溢出；标题/选项/底部按钮分层布局。
- 字号/对比度：kicker `RUN MODE · 运行方式` 12.5 粗红 #C8251C；标题 26px 粗 #17140F LineHeight36；说明 14px #3A3428 LineHeight22；主选项 RadioButton 标题 16px 粗 #17140F Height/MinHeight **40px**；描述 13.5px #453E32 LineHeight21 TextWrapping；禁用原因 13.5px **粗体 #A51F16**（不浅灰，带“禁用原因：”）；选项行白暖底 #FFF9EC + #C9BFA9 1px 边框、Padding12,9,12,10、行间距10；次级入口 label12.5 红粗、按钮40px/14.5粗、描述13.5深色；底部按钮 Height/MinHeight **40px**、FontSize14.5 粗体（取消 CButtonPaper #17140F、确认 CButtonSignal 白字）。无11px小字。
- 保留全部 AutomationId/Name：RunModeDialog、RunModeEmbedButton、RunModeLaunchAttachButton、RunModeLaunchOnlyButton、RunModeAttachExistingButton、RunModeCancelButton、RunModeConfirmButton；默认第一可用/不记忆、禁用原因、Cancel/Esc/确认行为原样。
- 旧截图 `r109-dialog.png` 留作对比（audit `before-r109-dialog.png`）；截图 `dialog-after.png`。本机 modlens 无视觉 provider（`modlens failed: No vision provider is set up on this machine`），本代理未做 OCR/肉眼像素确认；可读性由代码字号/颜色/40px控件尺寸与真实H UIA实读+截图供 lead 人工复核。

## B. 游戏库选中横幅去冗余
- `LibrarySelectedBanner` Grid 列定义删除第4 Auto列；移除 `LibrarySelectedOpenTranslationButton`「打开翻译中心 →」按钮及 Tooltip/Click。保留：红 chip「当前选中」、`{Binding GameTitle}`（`LibrarySelectedTitle`）、`{Binding GameEngineText}` + `· 翻译中心正在使用此游戏` 状态文案（纯 TextBlock 不暗示可点）；banner 黑底红边高度/位置不变；卡片「开始翻译」仍触发导航到翻译中心；其它页面按钮不动。`OnOpenTranslationForSelectedClick` 变为未使用私有方法（保留兼容，无XAML引用；可后续清理）。
- 依赖检查：`grep` `tools\release-ui-smoke` 无 `LibrarySelectedOpenTranslationButton/打开翻译中心` 引用；其 uia-rules 已期望卡片 `运行方式…/开始翻译`；`SelfTest*.cs` 无旧横幅按钮引用；历史 evidence/旧脚本里的引用未改（历史归档）。本次未运行完整 release-ui-smoke 门禁；执行了构建+隔离selftest+真实H定向UIA。

## C. 验证
- 外部audit Debug构建 **0错误**（17:31:44）；完整隔离selftest **1591/1591 PASS**（exit=0，源 `selftest-20261225-173350.log` 17:33:50；日志 `chona-r110\selftest-r110-debug.log`）。
- **真实 Debug H（隔离 worldA Sunmeadow；已安装H 1.87.77 进程未被干预，仅用本Debug exe自己的PID/窗口）**：
  - 游戏库主窗 UIA names 实读：`当前选中`、`Sunmeadow Ranch-win32-x64`（`LibrarySelectedTitle`）、引擎/` · 翻译中心正在使用此游戏`；**无 `LibrarySelectedOpenTranslationButton`、无名称 `打开翻译中心` / `打开翻译中心 →` 任何元素**；`RunModeButton`「运行方式…」enabled、`开始翻译` enabled；截图 `library-banner.png`。注：`LibrarySelectedBanner` 是 Border（WPF Border 无 AutomationPeer），UIA元素列表里没有该 aid，属既有表现；banner 可见性由上述文本/DOM确证；脚本初版按aid判banner=0，已以names复核修正结论，非产品失败。
  - 点 `RunModeButton`→弹窗标题 `选择运行方式 · Sunmeadow Ranch-win32-x64`；UIA 6个ID全部保留；`RunModeEmbedButton` disabled 且禁用原因文本可读（`禁用原因：Electron 独立窗口引擎不支持嵌入 GTBox 窗口；请选择「启动游戏后附加运行」或「仅打开游戏」`）；三选项+底部入口+取消/确认全部可见；实读控件矩形：RadioButton 690×40（嵌入 left608 top358；启动后附加 left608 top500；仅打开 left608 top595），附加按钮168×40 left595 top722，取消108×40 left1078 top818，确认129×40 left1196 top818；元素最大 right1325 / bottom858 在屏幕内且内容区有ScrollViewer；截图 `dialog-after.png`。
  - 取消后点卡片 `开始翻译`→主窗 UIA 出现 `TRANSLATION · 翻译`、`当前游戏`、`PROGRESS · 进度` 等→成功进入翻译中心；截图 `translate-center.png`；验证后 taskkill 自启Debug H/Sunmeadow，未触碰用户已安装H进程（PID32712仍为 H:\Game\Other\GTBox\GTBox.exe 原样）。
- **未验/限制**：无OCR/视觉模型，未肉眼复核截图文字渲染/是否有锯齿或模糊（仅代码字号/颜色/Display+ClearType/40px控件/UIA bounds/真实截图留档）；多DPI/窄窗仅 MinWidth 700/MinHeight520/ScrollViewer 防溢出未逐DPI真机；未重跑完整 release-ui-smoke/聚焦46；曾被拦因用户已安装H正在运行，已改只检本Debug exe并成功验证；未 bump/未 commit/push。
