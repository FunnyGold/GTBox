# GTBox 1.87.70 更新说明（Round101；ponytail；游戏库选中反馈 + 翻译中心布局）

本版按用户 2026-12-24 22:25 请求，仅修改构成主义前端构造页 `ConstructivistShellWindow.xaml/.xaml.cs`（合计 +145/-47；后端/VM/其它页未改）：
1. 游戏库选中游戏时反馈明显、选中后持续可见；
2. 翻译中心【提取文本】移到【导出译文】右边，总条目/已译/待译/失败移入右侧 PROGRESS 卡并删重复信息。

## A 游戏库选中反馈
- 卡片 Border Style 增加 IsSelected（RelativeSource AncestorType=ListBoxItem）DataTrigger，声明在 hover 后：选中卡片背景 #FFE1A6、边框 #C8251C 3px；鼠标移开仍保持；未选/hover现有不变。
- 选中卡片标题上方显示红底白字 `✓ 已选中` 徽标（仅 IsSelected 可见）。
- LibraryListBox 命名；SyncLibrarySelection() 防重入同步 SelectedGame↔ListBox.SelectedItem（按 Game.Id；RefreshLibraryCards 末尾、SelectedGame变化、PageIndex回0时调用；ScrollIntoView；筛选/删除无匹配时清列表选择不改VM）。
- 游戏库列表上方新增持续横幅（无选择折叠）：红chip `当前选中` + GameTitle + 引擎 + `翻译中心正在使用此游戏` + `打开翻译中心 →` 按钮。行重排：Banner Row6、ListBox/EmptyState Row7、footer Row8、TagEditor RowSpan9；扫描进度 Row5保持。
- 关键旧 AutomationId/Name 保留，新增 LibrarySelectedBanner；卡片徽标 UIA 文本可读。

## B 翻译中心重排与去重
- 【提取文本】从主操作行移除，移到头部右StackPanel紧跟【导出译文】之后（同一行，Margin 8,0,0,0，CButtonInk白字，Command/ToolTip/AutomationProperties.Name保留，新增AutomationId ExtractTextButton）。
- 删除左表格上方五指标 UniformGrid（总条目/已译/进度/待译（见项目进度）/失败），左表格 Grid 上移填满左列。
- 右侧 PROGRESS 卡保留标题、大字 ProjectProgressPercent%（44号）、进度条；删除重复 ProjectProgressText；新增 2×2 指标网格：总条目 Project.Total、已译 Project.DoneCount（红）、待译 PendingValueText、失败 FailedValueText（字号22/标签10.5）；PendingValueText/FailedValueText名称及UpdateTranslateMetrics保留；"待译（见项目进度）"改"待译"，删重复说明；保留下一步/本地模型说明并收紧间距。
- 翻译中心头部删除重复进度，改为红chip `当前游戏` + GameTitle + `· 翻译中心正在使用此游戏`。

## 验收
- Debug外部audit build 0错；完整隔离selftest **1562/1562 PASS**（chona-r101，未改后端）。
- 真实Debug H（隔离2游戏，1280×860，PID32800）UIA/几何 **10/10 True**：横幅可见/卡片徽标/真实点第二测试游戏→横幅更新/点回GoingFlat/打开翻译中心header当前游戏=Going Flat+翻译中心正在使用此游戏/提取文本 left1486 > 导出译文 left1394同一行/总条目+已译+待译+失败四标签存在/无"见项目进度"重复/四指标left1300位于右侧290卡内；截图外部audit r101-ui-selection-progress\chona：library-initial.png、library-selected-second.png、translate-center.png。
- **H1.87.70门禁**：prod `1.87.70+465f108a0bfff10f302dc0f5c1882cfbc7bbb87a`；首次selftest **1565/1565 PASS**（h18770-selftest\logs\selftest-20261224-230727.log）；库80/0；全页UIA **97/97、6/6 PASS**；聚焦UIA **46/46 PASS**；Setup **96,083,571B** / zip **105,502,396B**；H dist仅1.87.70；镜像删65保留 **66–70五版**；build-info clean=True commit465f108a。
- generic只读复核 **Ship 无 must-fix**；报告 `docs\evidence\ui-selection-progress-r101-2026-12-24.md`（9,645B）；轻证据 `tools\compat-ui\evidence\chona-r101\`；外部audit PNG保留。
- 如实未验/非阻断：极端窄窗/超长引擎名横幅中列挤压（1280×860正常）；选中徽标增高约20px轻微重排；无人工像素逐点目视；筛选/删除后选中同步未单独真机专测。未push/Release/签名。
