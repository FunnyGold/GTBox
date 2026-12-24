# GTBox 1.87.71 更新说明（Round102；ponytail；导出译文弹窗左对齐 + 资产包/汉化补丁置前）

按用户 2026-12-25 00:17 请求，仅改译文交换弹窗相关（3文件 +61/-7；未改 VM/后端/全局主题）：
- `TranslationTransferDialog.xaml` +32/-1：Window.Resources 新增局部 `TransferOptionButton`（BasedOn CButtonPaper），模板与全局 CButtonBase 同构，仅 ContentPresenter HorizontalAlignment/VerticalAlignment 改为 Stretch；保留全部 TemplateBinding 配色/字体/边框/Padding 与相同 hover0.90 / pressed0.86 / disabled0.84 opacity 触发器。`AddOption` 改用局部 style；StackPanel HorizontalAlignment Stretch/VerticalAlignment Center；Label/Desc 均 HorizontalAlignment=Left、TextAlignment=Left、TextWrapping=Wrap（Label 新增 Wrap）→ 所有选项文本贴左内边距，不再因 StackPanel 自然宽度较窄被全局 Button 居中模板整体居中（JSONL 原因此前看起来居中）。
- `TranslationTransferDialog.xaml.cs` +22/-5：新增 `ExportFormats` 导出顺序 **资产包 .gtbpack → 汉化补丁 .gtboxpatch → CSV 表格 → JSONL 行式 → 分片 CSV 索引 → JSON 交换**，仅导出模式遍历；导入自动检测/手动回退仍用原 `Formats`（csv,jsonl,split,json,assetpack,gamepatch）顺序；所有 ExportFormat*/ImportFormat* AutomationId、Name、ToolTip、SelectedFormat key、Click 逻辑保留。
- `SelfTest.EmbedDisplay.cs` +14：新增1断言校验导出 keys/ExportIds 新顺序（assetpack,gamepatch 前）与导入顺序原样 → Debug **1563/1563 PASS**；H **1566/1566 PASS**。

## 真实验收
- 外部audit Debug build0错+隔离selftest1563/1563 PASS（源 selftest-20261225-002702.log）。
- 真实Debug H（Going Flat seeded 隔离data/home，Export按钮 enabled 后真实点击）：打开 `GTBox 译文交换` 对话框 rect600,306,720×468；UIA 按视觉顺序按钮：**ExportFormatAssetPack → ExportFormatGamePatch → ExportFormatCsv → ExportFormatJsonl → ExportFormatSplit → ExportFormatJson**；6项 label 左缩进全部 **14px、spread=0**（buttonLeft625/960→labelLeft639/974）；**JSONL label `JSONL 行式` left974=button960+14，desc left974位于label下方**，所有6项desc同左缘14px；summary-corrected **3/3 True**（raw脚本首次label取到desc的误匹配保留raw+离线corrected，不影响原始UIA事实）。
- 首轮“未出现对话框”为测试选中的“第二测试游戏”未加载Project导致 Export 按钮disabled（diag3实读enabled=False），换 Going Flat 后正常，非产品bug。
- generic只读复核 **Ship 无 must-fix**（局部模板不污染全局CButtonBase；导入检测/fallback/AutomationId/Name/Click保留；selftest覆盖顺序）。
- 报告 `docs\evidence\export-dialog-align-order-r102-2026-12-24.md`（6,928B）；轻证据 `tools\compat-ui\evidence\chona-r102\`（selftest日志、raw/corrected summary、uia-export-dialog.json、export-dialog.png、console等）；外部audit `r102-export-dialog\chona`。

## H1.87.71门禁/交付
- prod `1.87.71+26ee2a0dce5d9503f492e2cb3a8d6815aa034ad9`；第一次 selftest **1566/1566 PASS**（`h18771-selftest\logs\selftest-20261225-004526.log`）；库80/0；全页 UIA **97/97、6/6 PASS**；聚焦UIA（含真实导出/导入按钮查找）**46/46 PASS**；Setup **96,093,236B** / zip **105,507,594B**；H dist仅1.87.71；镜像删66保留 **67–71五版**；build-info clean=True commit26ee2a0d。
- 如实未验/非阻断：无人工像素逐点目视（UIA坐标/文本/截图为准）；极端窄窗/高DPI缩放视觉挤压未专测；本轮只验证弹窗打开/顺序/左对齐，实际点选格式后的保存路径由既有导出/后续覆盖；导入自动检测未在本轮重跑后续保存。未 push/Release/签名。
