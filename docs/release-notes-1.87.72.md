# GTBox 1.87.72 更新说明（Round103；ponytail；游戏库选中零重排 + 导出保存默认游戏目录）

按用户 2026-12-25 追加请求（11文件 +84/-37；未改 VM 业务逻辑/其它页面）：
1. “点击后整个游戏库的框都会有变化”→ 修复选中样式导致全库重排；
2. “导出时弹出的保存默认在那个游戏的目录下”→ 所有导出保存/目录对话框默认初始定位当前所选游戏 RootDir。

## A 游戏库选中零重排
- 卡片 BorderThickness 固定2；IsSelected 仅改变 `Background #FFE1A6` + `BorderBrush #C8251C`，不再从2→3改变内容尺寸；hover原样。
- `✓ 已选中` 徽标从卡片标题StackPanel移出，改为覆盖在固定100×100封面 Grid 左上角（Margin4/Padding5,1/Font10.5，默认Collapsed，仅IsSelected可见）；不占文档流、不加高卡片、不触发WrapPanel换行/行高变化；HiddenBadge底部保留。
- 真实Debug H隔离两卡：点击第二测试游戏前后所有LibraryCard ListItem矩形完全相同（card0 `579,471,298,215` before=after；cards-before/after.json逐字节同220B），选中徽标可见数1、当前选中横幅更新第二测试游戏；截图library-before-select/after-select-second.png。

## B 导出默认目录=当前游戏RootDir
- `IUiService.PickFolder/SaveFile` 增加可选 `initialDirectory`（默认null，旧调用兼容）；三实现（ConstructivistShellWindow/NullUi/YesUi）同步；Shell只在目录非空且存在时设对话框 `InitialDirectory`，不覆盖用户已选路径/筛选/文件名。
- `ResolveExportDefaultDirectory(GameEntry?)` + `ExportDefaultDirectory`：SelectedGame.RootDir存在则返回，缺失/空/无选中回退null。
- 已传入导出路径：ExportAsync（CSV/JSONL/JSON SaveFile）、ExportSplitAsync（PickFolder）、AssetPack SaveFile、GamePatch SaveFile、ExportXUnityAsync PickFolder、Portable导出SaveFile；导入/存档/选择游戏根/glossary/外部文本/Server等不传。
- must-fix修复：Portable还原包原defaultName含父目录绝对路径会覆盖InitialDirectory；改为纯文件名 `BuildPortableRestoreDefaultName(displayTitle)` → `${safeTitle}-GTBox还原包.zip`，InitialDirectory=RootDir生效。
- 真实Debug H Going Flat→翻译中心→导出→CSV：原生保存框 title`导出 CSV（Excel 编辑）`，UIA实读地址精确 `E:\Other\Game\F95Zon\完结\Going Flat`（=RootDir），默认文件名 `Going Flat_译文`，save-initial-dir-game-root=True。
- generic只读复核：发现Portable must-fix后确认修复，最终Ship无剩余must-fix。

## 验收/门禁
- 外部audit Debug build0错；完整隔离selftest **1564/1564 PASS**（源`selftest-20261225-013208.log`）。
- H1.87.72：prod `1.87.72+8888ddc1d797918858e924f8cda4317f1bc1ffad`；首次seselftest **1567/1567 PASS**（`h18772-selftest\logs\selftest-20261225-014629.log`）；库80/0；全页UIA **97/97、6/6 PASS**；聚焦UIA **46/46 PASS**；Setup **96,101,336B** / zip **105,512,958B**；H dist仅1.87.72；镜像删67保留 **68–72五版**；build-info clean=True commit8888ddc1。
- 报告：`docs\evidence\ui-selection-no-reflow-r103.md`、`docs\evidence\export-default-game-dir-r103-2026-12-24.md`；轻证据 `tools\compat-ui\evidence\chona-r103\`（三张PNG/selftest/UIA/cards before-after/summary等）；外部audit `r103-selection-reflow-exportdir\chona`。
- 如实未验：真实保存框仅CSV（其它格式共用实现）；Portable保存框未真机（纯文件名+RootDir由helper/代码验证）；分片/XUnity目录对话框未真机；窄窗/高DPI/人工逐像素目视未验。未push/Release/签名。
