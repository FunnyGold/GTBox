# Round102：导出译文对话框选项左对齐 + 资产包/汉化补丁导出置前

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `dba4ab1e`（H1.87.70，代码 465f108a）；**改动 3 文件 +61/-7**：`src\GTBox.App\TranslationTransferDialog.xaml`(+32/-1)、`src\GTBox.App\TranslationTransferDialog.xaml.cs`(+22/-5)、`src\GTBox.App\SelfTest.EmbedDisplay.cs`(+14，新增1断言；任务允许纯断言)；未改全局主题/VM/后端/其它页/版本；未 commit/push/Release。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r102-export-dialog\chona\`（build-debug、runner、evidence\ui-real：export-dialog.png、uia-export-dialog.json、summary*/console）；轻证据 `tools\compat-ui\evidence\chona-r102\`（selftest-r102-debug.log、ui-real-summary-corrected.json、ui-real-summary-raw.json、uia-export-dialog.json、ui-r102-console.txt、export-dialog.png、chona-r102-evidence.json）。generic 静态复核 **Ship 无 must-fix**。

## 1. 实现
### 左对齐（仅译文交换弹窗，不改全局 CButtonBase）
- `TranslationTransferDialog.xaml` Window.Resources 新增局部 `TransferOptionButton`（`BasedOn="{StaticResource CButtonPaper}"`）：
  - Template 与全局 `CButtonBase` 同构：同 Border/TextElement 模板绑定、同 Font/颜色/边距；**仅把 ContentPresenter 从 `HorizontalAlignment=Center VerticalAlignment=Center` 改为 `HorizontalAlignment=Stretch VerticalAlignment=Stretch`**；保留同 3 个 opacity 触发器（IsMouseOver 0.90 / IsPressed 0.86 / IsEnabled=False 0.84）与 TextBlock 前景绑定；不改 Themes/Constructivist.xaml，全站其它按钮零影响。
- `TranslationTransferDialog.AddOption`：
  - `Style = (Style)FindResource("TransferOptionButton")`（原 CButtonPaper）；按钮原有 `HorizontalContentAlignment=Stretch`/`HorizontalAlignment=Stretch`/MinHeight78/Padding 12,9,9 保持。
  - `StackPanel { HorizontalAlignment=Stretch, VerticalAlignment=Center }`；Label TextBlock：`HorizontalAlignment=Left, TextAlignment=Left, TextWrapping=Wrap`；Desc TextBlock：`HorizontalAlignment=Left, TextAlignment=Left, TextWrapping=Wrap`（原 Foreground/FontSize/Margin 保持）。内容贴按钮左内边距并正常换行，不再因面板自然宽度窄而被 ContentPresenter 居中。
### 导出顺序（仅导出；导入保持原顺序）
- 新增 `ExportFormats`：`assetpack, gamepatch, csv, jsonl, split, json` → **资产包 .gtbpack、汉化补丁 .gtboxpatch 最前**，其后 CSV 表格、JSONL 行式、分片CSV索引、JSON交换；导出 ctor `foreach (var f in ExportFormats) AddOption(f,isExport:true);`。
- `Formats` 原顺序 `csv,jsonl,split,json,assetpack,gamepatch` 不动：导入自动识别（`Formats.FirstOrDefault(f=>f.Key==suggested)`）、无法识别手动回退（`foreach Formats`）逻辑完全不变。
- `Format` record 的 `ExportId/ImportId`、AutomationId、Name（`导出为 …`）、ToolTip、SelectedFormat key、Click 逻辑全部保留未改（新增 internal `ExportFormatKeysForTest/ImportFormatKeysForTest/ExportFormatIdsForTest` 纯访问器供自检）。
### 自检
- `SelfTest.EmbedDisplay.cs` +1断言（Debug 1562→**1563**）：Export keys == assetpack,gamepatch,csv,jsonl,split,json；Import keys == csv,jsonl,split,json,assetpack,gamepatch；ExportIds == ExportFormatAssetPack,ExportFormatGamePatch,ExportFormatCsv,ExportFormatJsonl,ExportFormatSplit,ExportFormatJson。
- 外部 audit Debug build **0 错误**；完整隔离 selftest **1563/1563 PASS**（源 `selftest-20261225-002702.log`，00:27:02；日志 `chona-r102\selftest-r102-debug.log`）；临时 `*_wpftmp.csproj` 清、repo 无 build。

## 2. 真实 Debug H 验证（H1.87.70 代码+R102 Debug；隔离数据/home；未碰真实 APPDATA/Hdata/游戏文件；无残留）
- 第一次试跑问题（非产品 bug）：复制 R101 隔离数据后默认选中的是「第二测试游戏」（generic，无 Project）→ `ExportTranslationButton` UIA enabled=False，点击不弹窗；诊断确认后改用 **Going Flat seeded 项目**（只含 Going Flat 的 r84 Hdata 副本，22204条合成译，独立 data/home），等导出按钮 enabled=True 再 RealClick。
- 最终真实 H（PID37040 主窗 `0x20E30` rect `320,110,1280×860`）：翻译中心点 `导出译文` →真实弹出对话框 `title='GTBox 译文交换'` rect `600,306,720×468`；UIA/截图保存：
  - **按钮视觉顺序（按 top/left grid 行主序）**：`ExportFormatAssetPack` (625,443) → `ExportFormatGamePatch` (960,443) → `ExportFormatCsv` (625,529) → `ExportFormatJsonl` (960,529) → `ExportFormatSplit` (625,615?) → `ExportFormatJson` (960,615?) —— **AssetPack,GamePatch 最前**，其余原顺序；`order-assetpack-gamepatch-first=True`。
  - **全部 6 项 label 左对齐**：从保存的 `uia-export-dialog.json` 实读 TextBlock：AssetPack label left=639 vs button left=625 → indent **14px**；GamePatch 974 vs 960→14；CSV 639 vs625→14；**JSONL label「JSONL 行式」left=974 vs button left=960→14px**；Split / JSON 同为14；6项 indent 全=14、spread=0；`all-labels-left-indented-consistently=True`。
  - **JSONL 描述也左对齐换行**：JSONL desc「每行一条、带 id；适合脚本与 AI 流式校对。」left=974（同 indent14），位于 label 下方 top=571；按钮高78；`jsonl-label-desc-inside-button-left-aligned=True`；所有6项均有1条 desc TextBlock 在按钮内同左缘缩进。
  - 说明：raw 运行脚本首次匹配 label 时对换行行取到了 desc（labelRows 原值显示 desc）；已用**同一份保存的 UIA** 离线按 top 排序重新解析（首个 Text=label）写入 `summary-corrected.json`，raw `summary.json` 也保留在轻证据供核对；非产品问题。真实截图 `export-dialog.png` 保存在外部 audit 与轻证据目录（本代理模型无图像输入未目视像素，只读 UIA 坐标/文本；PNG供lead/library视觉复核）。

## 3. 未验/风险（如实）
1. 真实 H 仅 100%DPI 1280×860 一窗口；窄窗口/长描述换行/高DPI布局由 WPF Stretch+Wrap 逻辑及截图交 lead/library 视觉复核；截图本代理未目视（模型无图像输入），但 UIA 文本/坐标证明 6项 label/desc 左缘缩进一致（14px）且顺序正确。
2. 未真机逐一打开资产包/汉化补丁的后续保存路径（仅验证对话框按钮顺序/左对齐/Click逻辑未改；导出格式 key/ExportId/Name/ToolTip原样由静态+selftest覆盖）；导入模式自动识别/手动回退页面未本轮重新截图，但代码路径/Formats顺序未改、selftest断言原导入顺序；XAML局部样式仅此弹窗，未测 disabled 状态视觉（模板保留原opacity触发器）。
3. 未改版本/未commit/未push/Release；产品仅2 UI文件 + selftest 测试文件；H1.87.71 build/library 回归待做；无本代理残留进程（cleanup 校验无 GTBox/GoingFlat）。
