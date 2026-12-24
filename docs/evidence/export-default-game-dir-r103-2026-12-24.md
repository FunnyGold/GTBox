# Round103 B：导出/选择输出目录默认定位到当前所选游戏 RootDir

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `73d1ac44`（H1.87.71）；**B 改 MainViewModel 接口/实现/调用 + 2 个 SelfTest stub + Shell SaveFile/PickFolder**（与 A 同批共 11 文件 `+72/-33`，未改版本/未 commit/push/Release）。轻证据 `tools\compat-ui\evidence\chona-r103\`；外部 audit `r103-selection-reflow-exportdir\chona`。

## 实现
- `IUiService`（MainViewModel.cs）：`PickFolder(string title, string? initialDirectory = null)`、`SaveFile(string filter, string defaultName, string title, string? initialDirectory = null)`（可选参数，旧调用兼容）；同步更新 `ConstructivistShellWindow` 实现与 `SelfTest.Commands.cs NullUi` / `SelfTest.GlossaryAdvanced.cs YesUi` 两个 stub。
- `ConstructivistShellWindow` 实现：`OpenFolderDialog`/`SaveFileDialog` 仅当 `initialDirectory` 非空且 `Directory.Exists(initialDirectory)` 时设置 `d.InitialDirectory = initialDirectory`，否则不设→系统默认；不改变 Filter/FileName/Title/用户可改路径/取消语义。
- `MainViewModel.Export.cs`：新纯 helper `internal static string? ResolveExportDefaultDirectory(GameEntry? game)` → `game?.RootDir` 非空且 `Directory.Exists(root)` 返回该目录，否则 null（try/catch 不崩）；新属性 `ExportDefaultDirectory => ResolveExportDefaultDirectory(SelectedGame)`。
- **所有当前游戏导出/输出目录调用传 `ExportDefaultDirectory`**：
  - `MainViewModel.Export.cs` `ExportAsync`（CSV/JSONL/JSON）`Ui.SaveFile(..., ExportDefaultDirectory)`；
  - `ExportSplitAsync`（分片CSV导出目录）`Ui.PickFolder(..., ExportDefaultDirectory)`；
  - `MainViewModel.AssetPack.cs` `ExportAssetPackInteractiveAsync` SaveFile 传；
  - `MainViewModel.GamePatch.cs` `ExportGamePatchInteractiveAsync` SaveFile 传；
  - `MainViewModel.XUnity.cs` `ExportXUnityAsync`（导出 Translation 目录，仅导出；ImportXUnityAsync 不传）；
  - `MainViewModel.Portable.cs` 导出便携还原包 SaveFile 传；**must-fix 修复**：`BuildPortableRestoreDefaultName` 只生成纯文件名 `${safeTitle}-GTBox还原包.zip`（不再 `Path.Combine(parent,…)` 带绝对父路径，否则会覆盖 InitialDirectory 回到游戏父目录），注释同步改为保存默认游戏目录；selftest helper 断言该文件名非绝对路径且精确等于 `Going Flat-GTBox还原包.zip`。
- **未误传**：导入相关 PickFolder/SaveFile（导入外部、导入XUnity、选择旧数据目录、选择游戏根目录、选择/恢复存档目录、glossary 导出、外部文本提取、Server 解包/PickFolder/Godot pck 保存——非本轮翻译导出默认目录范围）保持原调用不传；非导出路径默认行为不变。
- 自检：`SelfTest.EmbedDisplay.cs` +1 断言（Debug 1563→**1564**）：临时真实目录 `ResolveExportDefaultDirectory(existing)=dir`；不存在目录/空RootDir/null 均 null；外部 audit Debug build **0 错误**；完整隔离 selftest **1564/1564 PASS**（Portable修复后重跑源 `selftest-20261225-013208.log`，01:32:08；日志 `chona-r103\selftest-r103-debug.log`）。

## 真实 Debug H 验证
- 隔离数据（Going Flat seeded 项目 22204条 + root=`E:\Other\Game\F95Zon\完结\Going Flat`）；H 翻译中心点导出译文→`GTBox 译文交换`对话框→真实点击 `ExportFormatCsv`→弹出原生保存对话框 **title=`导出 CSV（Excel 编辑）`** rect `320,110,960×540`（`uia-save-dialog.json`/`save-dialog.png` 已存）；
- 对话框 UIA 实读：**地址: `E:\Other\Game\F95Zon\完结\Going Flat`**（精确等于 SelectedGame.RootDir）；文件名默认 `Going Flat_译文`（原默认文件名/筛选保持不变）；`save-dialog-opened=True`、`save-initial-dir-game-root=True`；`save-dialog.png` 截图存外部audit+轻证据。
- 无选中/目录不存在 fallback 系统默认由纯 helper 断言覆盖（null→不设 InitialDirectory），未单独真机无选中弹对话框；其它导出格式（资产包/补丁/分片/JSONL/JSON/XUnity/还原包）传入相同 helper 与接口，编译+静态覆盖，未逐一真机弹保存框。

## 未验/风险
- 真实对话框仅验证 CSV 格式；其它 SaveFile/PickFolder 调用传参未逐一打开原生对话框真机（共用同一 Shell 实现+helper，selftest/静态）；`OpenFolderDialog.InitialDirectory` 实现编译通过但本轮未真机分片/XUnity 弹框；Portable 已修为纯文件名+InitialDirectory=RootDir（helper断言；未真机点还原包保存框，代码仅此改动，仍需 library 真机复核）；非导出调用刻意未传（避免误定位）；仅 100%DPI。A 几何无重排见 `ui-selection-no-reflow-r103.md`。
