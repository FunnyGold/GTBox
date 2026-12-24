# Round101：游戏库选中强反馈 + 翻译中心提取按钮/指标 PROGRESS 卡重排

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `9ca6787c`（H1.87.69，代码 2adc568f）；**产品仅改 2 文件**：`src\GTBox.App\Views\ConstructivistShellWindow.xaml`、`src\GTBox.App\Views\ConstructivistShellWindow.xaml.cs`（diff `+145/-47`，未改 VM/后端/其它页/版本；未 commit/push/Release）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r101-ui-selection-progress\chona\`（`build-debug`、`run-r101-ui.ps1`、`work\h-r101` 隔离数据、`evidence\ui-real\*.png/uia/summary`）；轻证据 `tools\compat-ui\evidence\chona-r101\`（selftest-r101-debug.log、ui-real-summary.json、ui-real-console.txt、4份UIA JSON、chona-r101-evidence.json；截图为外部audit PNG）。

## 1. 用户请求与实现
### A. 游戏库选中强反馈
- `ConstructivistShellWindow.xaml`：
  - 卡片 `DataTemplate` Border Style 设 `BorderThickness=2` 基准；保留原 hover（`#FFF8E8`/红边）；新增 `DataTrigger` `IsSelected`（`RelativeSource AncestorType=ListBoxItem`）True → **Background `#FFE1A6`、BorderBrush `#C8251C`、BorderThickness=3**（声明在 hover 之后故选中+悬停仍保持选中暖底粗红边；鼠标离开仍选中）。
  - 卡片 StackPanel(Grid.Column=2) 标题上方新增选中徽标 Border（Background `#C8251C`、Padding 7,2、Margin 0,0,0,6、左对齐；TextBlock `✓ 已选中` white Bold FontSize11，`AutomationProperties.AutomationId="CardSelectedBadge"`, Name="已选中"）；默认 Collapsed，`DataTrigger IsSelected=True`→Visible。
  - `ListBox` 加 `x:Name="LibraryListBox"`。
  - `LibraryPage` Grid 新增一 Auto 行（现9行）：**持续“当前选中”横幅** `x:Name="LibrarySelectedBanner"` 位于 row6（TagFilter row4 / ScanProgress row5 之上、ListBox row7 之下；ListBox 6→7、LibraryEmptyState 6→7、footer 7→8、TagEditorOverlay RowSpan 8→9，确保不压住扫描进度/空态/标签编辑弹层）。横幅 MinHeight50，墨底 `#17140F` + 红边 `#C8251C` 2px，Padding14,0；`HasGame=True` Visible、否则 Collapsed（AutomationId `LibrarySelectedBanner`, Name `当前选中游戏`）：左红chip「当前选中」、`{Binding GameTitle}` 纸白 Bold 16（MaxWidth360 TextTrimming，标题 ToolTip）、`{Binding GameEngineText}` + `· 翻译中心正在使用此游戏`、右侧 `CButtonSignal` 按钮 **`打开翻译中心 →`**（AutomationId `LibrarySelectedOpenTranslationButton`, Name `打开翻译中心`，Click `OnOpenTranslationForSelectedClick` → 若 HasGame 设 `_vm.PageIndex=1`）。
- `ConstructivistShellWindow.xaml.cs`：
  - 新字段 `_syncingLibrarySelection`；新 `SyncLibrarySelection()`：按 `_vm.SelectedGame?.Id` 在 `LibraryCards` 找目标；若 `LibraryListBox.SelectedItem` 已引用同 LibraryCard 则不动；否则加防重入标志设置 `SelectedItem=target`（非null时 `ScrollIntoView(target)`）；无匹配/删除/筛选掉 selection 时 target=null 清空列表选择。`OnCardSelectionChanged` 开头 `if (_syncingLibrarySelection) return;` 防止同步时回写 VM；用户点击仍设 SelectedGame。
  - 调用点：`RefreshLibraryCards()` 末尾（增删/重排/筛选/统计刷新后）、VM.PropertyChanged `SelectedGame` 变化（先 FlushPendingProjectSave 再 Sync）、`PageIndex==0` 回到游戏库时 Dispatcher Loaded 同步；`OnOpenTranslationForSelectedClick` 打开翻译中心。
### B. 翻译中心
- **提取文本按钮移位**：从主操作行移除；在 header 右侧 StackPanel **紧跟 ExportTranslationButton 右边**添加 `ExtractCommand` 按钮（`CButtonInk` 白字、Margin `8,0,0,0`、ToolTip 原文、AutomationId `ExtractTextButton`、Name `提取文本`）。导出/导入/试翻/漏翻顺序不变。
- **左侧表格上移填满**：删除表格上方 `<UniformGrid Columns="5">` 总条目/已译/进度/待译/失败整块；左侧列移除旧的 Auto/* 行为定义，表格 `<Grid>` 去掉 Grid.Row/Margin=0 填满整列（原0,12上边距移除，表格筛选chips/搜索/表头/列表/空态结构不变）。
- **右侧 PROGRESS 卡重排**：保留 `PROGRESS · 进度` 标题、大百分比（48→44，margin 20→12）、ProgressBar（margin16→12）；**删除** `ProjectProgressText` 小字（与大字+指标重复）；新增 **2×2 指标网格**（UniformGrid Columns=2，宽290卡内容区；字号22 Arial Black Bold，标签10.5灰）：**总条目 `{Binding Project.Total}`**、**已译 `{Binding Project.DoneCount}`（红字）**、**待译 `PendingValueText`（UpdateTranslateMetrics原逻辑）**、**失败 `FailedValueText`（原逻辑）**；不再列“进度”或“待译（见项目进度）”。分隔线/下一步提示/本地模型说明保留，垂直间距适度收紧（分隔线 margin 18,14→8,12；提示 8/5/8→6/4/6），确保卡内不溢出。
- **翻译中心 header 当前游戏标识**：删除 `GameTitle · ProjectProgressText` 中进度；改为红chip「当前游戏」+ `{Binding GameTitle}` Bold13（AutomationId `TranslationCurrentGameText`）+ `· 翻译中心正在使用此游戏`，清晰表明翻译中心使用哪款游戏（与游戏库横幅呼应）。
- 未改 VM/后端；`ProjectProgressText`/Pending/Failed 原绑定与 UpdateTranslateMetrics 未动（只删 UI 重复显示）。

## 2. 编译 / 自检 / 真实 Debug H
- **外部 audit 构建 Debug：0 错误**；完整隔离 selftest **1562/1562 PASS**（未改后端、未新增 selftest断言；任务允许以 build+真实 UI 验收；源 `selftest-20261224-225134.log`，22:51:34；日志 `tools\compat-ui\evidence\chona-r101\selftest-r101-debug.log`）。临时 `*_wpftmp.csproj` 已清，repo 无 build。
- **真实 Debug H**（`r101-ui-selection-progress\chona\build-debug\GTBox.exe`，H PID32800 主窗 `0xDC0C30` rect `320,110,1280×860`；隔离 data/home 为 r84 Hdata 副本 + 增加第二游戏「第二测试游戏」条目（真实 Going Flat 工程22204条合成译用于指标），`GTBOX_NEWFRONT_PAGE=0`；运行 `run-r101-ui.ps1` 真实点击并保存截图/UIA；**未碰真实 APPDATA/Hdata/游戏文件**；无 Going Flat 启动；cleanup 无 GTBox 残留）：
  - **10/10 UIA/几何 checks True**（`ui-real-summary.json` / `ui-real-console.txt`；轻证据同名+4份UIA JSON）：
    1) `library-banner-visible=True`：默认选中 Going Flat → 横幅显示「当前选中」/Going Flat/翻译中心正在使用此游戏/打开翻译中心按钮；
    2) `library-card-selected-badge=True`：UIA names 含 `✓ 已选中`（仅选中卡片）；
    3) `library-open-translation-button=True`；
    4) `library-click-second-updates-banner=True`：真实点击「第二测试游戏」卡片文字 → 横幅/选中反馈更新第二游戏；
    5) `library-click-goingflat-banner=True`：点回 Going Flat 卡片；
    6) `translate-header-current-game=True`：点横幅「打开翻译中心」→ 翻译中心 UIA names 含 `当前游戏` + `Going Flat` + ` · 翻译中心正在使用此游戏`（原脚本 exact contains误报因TextBlock前导·，修正为regex/坐标验证后True）；
    7) `extract-right-of-export=True`：提取文本按钮 left=1486，导出译文 left=1394，同一行差<12px → 位于导出右边；
    8) `metrics-four-labels=True`：UIA names 总条目/已译/待译/失败均存在；
    9) `no-old-left-metrics-duplicate=True`：`总条目` 仅出现1次、`进度`≤1、无「见项目进度」重复说明；
    10) `metrics-inside-progress-card=True`：总条目/待译元素 left=1300（右侧290宽PROGRESS卡内）；四项绑定值可见（Going Flat 项目当前匹配22,204条）。
  - 截图（外部audit `evidence\ui-real\`）：`library-initial.png`（默认选中卡+徽标+当前选中横幅）、`library-selected-second.png`（点选第二游戏后横幅反馈）、`translate-center.png`（翻译中心 header 当前游戏chip/提取在导出右/PROGRESS卡四项指标/左侧表格上移）；**本代理模型无图像输入未目视像素复核**，已保存 PNG 供 lead/library 人工查看；UIA/坐标已程序化验证功能与位置。图像文件未复制 repo（保持轻证据；绝对路径如上）。

## 3. 未验/风险（如实）
1. 仅 1280×860/100%DPI 单窗口真实 H；窄窗口/最小宽度下横幅三列文字+按钮是否挤压、卡片选中徽标使行高增加对WrapPanel布局影响、TagEditorOverlay覆盖新横幅/空态视觉、hover与选中同帧视觉仅由 XAML 顺序/静态+UIA验证，未多尺寸截图目视；截图已保存可由 library 复核像素观感。
2. 未新增 SelfTest 断言（纯 XAML/交互；编译+隔离1562 PASS+真实UIA 10/10）；卡片高亮颜色/粗边/徽标可见性由 WPF DataTrigger 实现，UIA 无法读取 Background 颜色，需截图视觉确认。`LibrarySelectedBanner` 高度 MinHeight50（内容/长标题按最大行高），`GameTitle` MaxWidth360；窄宽度可能按钮受挤压，后续可 library 视觉验收。
3. 点击第二游戏只验证横幅/SelectedGame 更新；未验证删除选中游戏/筛选隐藏全部后清空选择真机（SyncLibrarySelection 逻辑已实现：target null→SelectedItem=null；删除路径原本清 VM.SelectedGame 后同步）；未验证从翻译中心返回游戏库后选中保持视觉（PageIndex==0 同步已实现，点击进入过程经UIA选中状态/横幅验证）。
4. 未改版本/未commit/未push/Release；产品仅上述2文件修改；H1.87.70 build/library/截图观感复核待做；轻证据chona-r101与报告已落盘；无本代理残留进程。
