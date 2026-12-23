# Round36：翻译中心统一「导入译文 / 导出译文」与工作区重排

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `1521171c`（1.87.51 installed，只读）；任务 task-204。**未改版本/未 commit/push/Release/签名；未碰游戏/Steam/真实库。**
**结论：统一导入/导出译文、六格式弹窗、旧独立入口与 01-04 流水线清理、工具栏两行重排均已落盘并构建通过；fresh Debug selftest 1526/1526 全过；library 聚焦 UIA 45/45 PASS（lead 回报：六选项/取消/Esc/旧入口缺失）；本代理隔离 Debug 启动翻译中心截图与 UIA 按钮清单落盘。**

## 1. 改动文件（本代理；不含 generic/library 的 tools/release-ui-smoke 与审查文档）
- 新增：`src\GTBox.App\TranslationTransferDialog.xaml`、`.xaml.cs`（自绘 WPF Window 统一弹窗）；`src\GTBox.App\MainViewModel.Transfer.cs`（统一 Import/Export 分派、ImportText/ImportSplit）；`src\GTBox.App\SelfTest.TranslationTransfer.cs`（+9 断言）。
- 修改：`src\GTBox.Core\Translation\PortableText.cs`（DetectTranslationFormat/ReadZipManifestFormat、Import(…,format) 重载、ImportResult.Files/FileSummaries/MissingShards/SplitDetail、ImportSplit）；`src\GTBox.App\MainViewModel.cs`（IUiService 新默认方法、构造函数命令注册/属性替换、删除 `_translateAndExport/_lastTranslationCompleted` 相关赋值）；`MainViewModel.Export.cs`（删除 `_lastTranslationCompleted`/`TranslateAndExportJsonAsync`/`ExportAllTranslatedJsonAsync`；旧导出 helper 保留 private；分片完成提示更新）；`MainViewModel.AssetPack.cs`、`MainViewModel.GamePatch.cs`（删公开旧命令字段/属性；Import 支持已有 path；GamePatch 无 Project 明确提示）；`Views\ConstructivistShellWindow.xaml`（标题行按钮/两行工具栏/删旧按钮/删 01-04/进度卡文案）；`Views\ConstructivistShellWindow.xaml.cs`（实现 `ChooseTranslationTransferFormat`）；`SelfTest.cs`（注册 `TestTranslationTransfer()`）。
- 大致 diff：Core PortableText +157 行左右；App 多个 partial 净改动；XAML 大块重排/删除（见最终 `git diff --stat`；工作树中 `tools/release-ui-smoke/*` 是 library 的 task-206 改动，不在本代理范围）。

## 2. 旧入口删除清单（最终全仓 grep 核对）
- XAML 绑定全部移除：`ExportCsvCommand`、`ExportJsonLinesCommand`、`ExportSplitCommand`、`ExportJsonCommand`、`ImportCommand`、`ExportAssetPackCommand`、`ImportAssetPackCommand`、`ExportGamePatchCommand`、`ImportGamePatchCommand`、`TranslateAndExportJsonCommand`、`ExportTranslatedJsonCommand`。对应旧按钮删除：导出 CSV/JSONL/分片/JSON、导入资产包…、导出资产包…、导入汉化补丁…、导出汉化补丁…、翻译并导出 JSON（标题行与右侧进度卡各一处）、仅导出已译 JSON（右侧进度卡）、旧单一「导入译文…」按钮；01 提取/02 翻译/03 导出 JSON/04 运行（注入）UniformGrid 整块删除。
- MainViewModel：构造函数中上述旧命令注册全部删除，仅新增 `ImportTranslationCommand = new AsyncRelayCommand(ImportTranslationAsync, () => !Busy)`（**不要求 Project**，资产包无项目仍可导入）与 `ExportTranslationCommand = new AsyncRelayCommand(ExportTranslationAsync, () => Project != null && !Busy)`；旧公开属性全部删除；`TranslateAndExportJsonAsync`、`ExportAllTranslatedJsonAsync`、`_lastTranslationCompleted` 字段及 `TranslateAsync` 中两处赋值删除；`ExportAssetPackCommand/ImportAssetPackCommand/ExportGamePatchCommand/ImportGamePatchCommand` 懒属性/字段删除。
- 最终 grep：旧命令名仅出现在新自测的“确认旧属性不存在”字符串数组里；`ImportCommand` 仅命中 `GlossaryImportCommand`（术语导入，保留）与 XAML 同样。XAML 不再出现「翻译并导出 JSON」「仅导出已译 JSON」，右侧提示改为“翻译完成后点「导出译文」选择格式导出/备份”。
- 保留但用途收窄：旧导出 helper（`ExportAsync`/`ExportJsonAsync`/`ExportCsvAsync`/`ExportJsonLinesAsync`/`ExportSplitAsync`、`ExportAssetPackInteractiveAsync`、`ExportGamePatchInteractiveAsync`）保留 private，仅由统一 `ExportTranslationAsync` 在弹窗选择后分派；导入 helper `ImportAssetPackInteractiveAsync(string? existingPath)`/`ImportGamePatchInteractiveAsync(string? existingPath)` private，仅统一分派调用（仍也可交互回退 PickFile，但旧 XAML 入口已无）。

## 3. 新流程
### 只读识别（`PortableText.DetectTranslationFormat`，UI 在 Task.Run 调用）
- `.csv`：**仅文件名 `_index.csv` → `split`；其他 CSV（含分片目录内普通分片 CSV）→ `csv`**（单张分片只导该片）。`.jsonl/.ndjson → jsonl`；`.json → json`；`.gtbpack/.gtboxpatch/.zip` 只读打开 ZipArchive，限制 `manifest.json` ≤512KB，解析顶层 `format`：`gtbox-asset-pack → assetpack`、`gtbox-patch → gamepatch`；未知/损坏 zip、manifest 超限、无文件 → null（绝不回退按 JSON 译文导入）。不执行文件、不解压到磁盘。
### 弹窗 `TranslationTransferDialog`（自绘 WPF Window，Owner=Shell、CenterOwner、ShowTaskbar=False、WindowStyle=None，纸底/墨条/红主键）
- 导出模式：标题“导出译文”，六张选项（CSV 表格 / JSONL 行式 / 分片 CSV / JSON 交换 / 资产包 .gtbpack / 汉化补丁 .gtboxpatch，每项含一句说明）；AutomationId `ExportFormatCsv/Jsonl/Split/Json/AssetPack/GamePatch`，UIA Name `导出为 …`；点击即返回 key，取消/ Esc 返回 null。
- 导入模式：识别到格式时显示“检测到【…】格式译文，是否按…导入当前项目？”+ 文件路径 + 说明，主按钮红键“导入 … 译文”（AutomationId `ImportConfirmSuggested`；split 整套文案为“导入全部分片 CSV 译文”）；无法识别（如未知/损坏 zip）显示六项手选（AutomationId `ImportFormatCsv` 等）+ 取消；取消/Esc 返回 null。选项按钮显式 `Height=double.NaN` + `MinHeight=78`，覆盖 CButtonPaper 的固定 Height=36，避免说明被裁切（generic 复审 must-fix 已修）。
- `IUiService.ChooseTranslationTransferFormat(string mode, string? suggested, string? detail) => null;` 默认方法（NullUi/YesUi 不破坏，不自动确认）；Shell 实现 new dialog { Owner=this }.ShowDialog()==true ? SelectedFormat : null。
### 统一导入 `ImportTranslationAsync`（CanExecute `!Busy`）
- PickFile 合并 filter `*.csv;*.jsonl;*.ndjson;*.json;*.gtbpack;*.gtboxpatch;*.zip`，标题“分片整套导入请选择 _index.csv；只导入单张分片 CSV 直接选该文件”；后台只读检测→UI 线程弹窗确认/选择→按 chosen key 分派：
  - `csv/jsonl/json`：`ImportTextAsync(path, format)` → `PortableText.Import(project,path,format)`（显式按所选格式；Project null/0 段给原有提示）→ 保存队列 `ProjectSaveQueue.Enqueue(project,"import")` → ApplyFilter/RefreshStats/Status；成功 Info；0 匹配保留 PeekKeys+当前项目样例+“原文已是中文”looksTranslated 诊断；错误统一 Ui.Error（含格式）。
  - `split`：`ImportSplitAsync` → `PortableText.ImportSplit(project,path)`；若 path 是单个非 `_index.csv` 文件只导入该片（`Files=1`，**不枚举/覆盖同目录其它分片**）；若是 `_index.csv` 或目录，则以 `_index.csv` 的「导出文件」列作为权威清单逐片 `ImportCsv`（排除 `_index.csv/.glossary.tsv`、拒绝带路径分隔/`..`/越界文件名、缺失分片入 `MissingShards`），聚合 Updated/Matched/Unmatched/RestoredCodes/Stray/Files/FileSummaries；无索引不回退枚举目录；空/无有效分片报错并展示缺失/跳过项；一次导入完成后只保存一次。
  - `assetpack`：`ImportAssetPackInteractiveAsync(path)`（**无 Project 也允许**；不再二次 PickFile）→ 保留原 `ReadAndVerify` 完整性校验、dry-run 预检、`Ui.Confirm("导入资产包")`（范围/冲突策略/锁定保护/TM 独立库说明）、确认前捕获的同一 strategy 才 `ImportAssetPackAsync`；失败/取消不改数据；成功后原 ReloadGlossary/状态逻辑保留。
  - `gamepatch`：`ImportGamePatchInteractiveAsync(path)` → Project null 给明确提示；保留原 `Project` 捕获、`exactOnly=GamePatchExactOnly` 确认前捕获、`GamePatch.Preview`、LanguageMismatch/Changed==0、详细风险/保留已有/控制码跳过文案、`Ui.Confirm("导入汉化补丁包")`、同 strategy `ImportGamePatchAsync(path,preview,strategy)`（SHA、ProjectSaveQueue、回滚）、成功后提醒写回游戏文件；不写游戏文件。旧「补丁仅精确匹配」复选框保留在次级工具栏。
### 统一导出 `ExportTranslationAsync`（CanExecute `Project != null && !Busy`）
- 先弹 `ChooseTranslationTransferFormat("export", null, null)`；取消返回。分派：csv→`ExportCsvAsync()`、jsonl→`ExportJsonLinesAsync()`、json→`ExportJsonAsync()`（均走原 `ExportAsync`：当前筛选、只导未译/控制码/术语 sidecar、默认名 `_译文`、原提示“填好译文后点「导入译文」回来”）；split→`ExportSplitAsync()`（PickFolder+时间戳子目录+已存在确认+OpenFolder；完成提示更新为“整套请选 _index.csv；只改一张分片直接选该 CSV 只导入该片”）；assetpack→`ExportAssetPackInteractiveAsync()`（默认 `<safeTitle>.gtbpack`，原导出流程）；gamepatch→`ExportGamePatchInteractiveAsync()`（默认 `<safeTitle>.gtboxpatch`，原导出流程）。
### XAML 重排
- 标题行原「翻译并导出 JSON」位置→「导入译文」(CButtonPaper, AutomationId `ImportTranslationButton`, Name 导入译文) +「导出译文」(CButtonSignal, `ExportTranslationButton`)；保留「漏翻检查」「试翻一段」。
- 主操作行：提取文本/开始翻译/停止/暂停继续/重新翻译…+任务状态（左），写回游戏文件/撤销上次写回/还原最近备份（右）；次级辅助工具栏：整包翻译/扫描重复原文/补齐重复译文/重复状态｜地图与队列…/查找替换…/剪贴板翻译/OCR语言/截图取词…/预估费用…/预估结果｜补丁仅精确匹配/启用翻译记忆/队列摘要。原有地图队列面板、查找替换面板、列表、右侧进度卡保留；空余空间归还列表区域。
- 过程中曾误将 LIBRARY 页头（搜索框/标签管理/补全封面/扫描文件夹/＋添加游戏）替换为新按钮，已从 HEAD 原样恢复并经 grep/截图确认；仅翻译中心页头有新按钮（generic/lead must-fix 已修）。

## 4. 自检与 UI 验证
- **fresh Debug 构建**：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-ui-transfer\build-debug`：0 错误。最终（分片提示文案更新后重建，18:07）隔离 `--selftest`：**1526 / 1526 全部通过**（原 1517 + 新增 9）。日志 `tools\compat-ui-transfer\evidence\selftest-r36-debug.log`（源 selftest-20261223-180752.log）。首轮 1525/1526 唯一 FAIL 来自自测 fixture（plain.csv 写成 e1/a 与项目 s1/s2/s3 不符），已改测试数据 s3/别处文本/他处译文，未改产品逻辑，重跑全过。
  新增 9 条 PASS：六类格式自动识别（csv/jsonl/ndjson/json/gtbpack/gtboxpatch/旧 zip manifest）；未知/损坏 zip/不存在文件返回 null；仅 _index.csv→split 且普通分片 CSV→csv；单分片 CSV 只导该片不覆盖其它段（files=1 更新1）；_index.csv 按导出文件列整套导入/不含 _index 自身/汇总缺失分片（files=2 更新2，missing_ghost.csv）；重复整套导入幂等（files=2 更新0 匹配2，不误改其它段）；显式 csv 单文件按 id 只回填对应段；旧命令属性全部移除且新统一命令存在；统一导入无项目 CanExecute=true、导出无项目=false、NullUi 默认弹窗方法返回 null。
- **library 聚焦 UIA**（lead 回报；library stream 独立执行，非本代理运行）：**45/45 PASS**，覆盖导出译文弹窗可见/六选项/取消/Esc 关闭不崩及旧入口缺失；release-ui-smoke 全六页 `20261223-180814-release-ui-debug` summary PASS（page-0..5 全 PASS，含 page-1 新翻译中心）。
- **本代理 UI 截图/按钮清单**：隔离数据启动最终 Debug `GTBOX_NEWFRONT_PAGE=1`（空项目翻译中心，无真实库/无游戏），UIA 列出可见按钮：标题「漏翻检查」「试翻一段」「导入译文 [ImportTranslationButton]」「导出译文 [ExportTranslationButton]」，主操作「提取文本/开始翻译/停止翻译/暂停或继续翻译/重新翻译[RetranslateButton]/写回游戏文件/撤销上次写回/还原最近备份」，辅助「整包翻译/扫描重复原文/补齐重复译文/展开地图与队列面板[QueueMapToggleButton]/展开查找替换面板[ProofreadToggleButton]/剪贴板翻译/截图取词翻译/预估翻译费用」；清单 `tools\compat-ui-transfer\evidence\ui-translate-buttons.txt`，窗口截图 `tools\compat-ui-transfer\evidence\r36-translate-center.png`（1280×860，非空 76KB）。截图因本模型无图像输入未由我逐像素目视，交 lead/generic/library 审阅；排版结论以 UIA 可见性/无旧入口清单+library UIA 结果为准。
- 说明：本代理自己的 UI 进程已全部停止（曾有一次无项目空壳 probe PID31924 在 library smoke 收尾被列“已有进程”，已停止；最终无本代理 GTBox 残留）。

## 5. 未验/风险（如实）
1. 本代理未做真实鼠标文件选择/保存的端到端导入导出（空项目截图无法启用导出；真实项目/文件操作未由我跑）；仅 library UIA 45/45 弹窗交互 + 自测检测/分片/命令 + 代码分派覆盖。资产包/补丁仍走原方法、原有 ReadAndVerify/Preview/Confirm/回滚代码未重写，但统一入口后的真实大包导入/补丁导入/导出写盘未在本轮真机全链路实测。
2. IUiService 默认方法返回 null：自定义/测试 IUiService 未实现新方法时统一导入导出点下去只会静默取消（不自动确认）；当前生产 Shell 已实现真模态。NullUi/YesUi 未被破坏。
3. 分片语义已按复审收紧：只有精确文件名 `_index.csv` 识别 split；普通分片 CSV 识别 csv → 走 ImportTextAsync 单文件按 id/原文回填，不枚举其它分片。`ImportSplit` 直接以非 index 单文件/单张调用只导该片；仅 `_index.csv`/目录才整套按索引；无 `_index.csv` 的目录调用 ImportSplit 返回空（不枚举）。索引中缺失/越界分片只记 `MissingShards` 并在 UI info/err 展示；合法分片仍导入（可能部分成功），不因缺一片整体回滚。分片原文兜底时若多段同原文仍会全部更新（沿用 ImportCsv 既有语义）。
4. 旧 UIA/自动化规则可能仍依赖已删除按钮名（「导入译文…」「导出 CSV」等）；library task206 已更新 tools/release-ui-smoke（非本代理修改），外部脚本需同步改用新入口。XAML 在较小窗口宽度下两行 WrapPanel 会换行但均已用 WrapPanel 布局，不裁切；未在 1100×900 之外分辨率逐像素测。
5. 旧 `ExportAllTranslatedJsonAsync`/「仅导出已译 JSON」已删除（用户的“仅导出已译”旧能力不再独立存在；统一导出沿用当前筛选/设置，未新增同功能按钮）；`_lastTranslationCompleted` 与自动导出逻辑已移除，翻译完成后不再自动弹 JSON 保存框（提示已改）。未实现新“仅导出已译”开关（任务未要求）。
6. 未改版本/未 commit/push/Release/签名/未联网/未动 H 真实库/游戏/Steam；未改 tools/release-ui-smoke。测试临时数据都在 tools/compat-ui-transfer，验证后删除 build-debug/selftest/ui-data/ui-home 等缓存，保留 evidence（selftest 日志/截图/按钮清单）。
