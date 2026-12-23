# Round38 真实UI端到端验证：翻译中心统一导入/导出（task-210，2026-12-23）

## 0. 结论（全部真实UI通过，未发现产品bug）

- **A（真实导出六格式）PASS**：真实 H1.87.53 安装版 + 独立隔离数据副本，逐一点击「导出译文」六选项并走完系统 `SaveFileDialog` / `PickFolder` → 六格式全部实际落盘；独立 Python 校验 **全部结构/计数/哈希通过**（CSV/JSONL/JSON/分片/g.tbpack/g.tboxpatch；详见§2、`validation.json`、`export-validation.txt`）。
- **B（真实导入）PASS**：安装版升级到 H1.87.54（Host修复，新UI代码与1.87.53相同，lead确认）后，在独立隔离裁剪夹具上真实走完 `ImportTranslationButton`→Windows `OpenFileDialog`→`TranslationTransferDialog` 自动识别确认/损坏/未知 zip 手选六格式→（资产包/补丁）二次确认→结果通知：
  - **CSV / JSONL / JSON 三类真实文本回填全部实际写入项目并持久化**；
  - **分片整套 `_index.csv` 导入全部4片**；**单张 `chapter03.csv` 仅导入该片**，同目录其它分片修改不写入；
  - **损坏zip、有效但未知format zip**：均弹自绘六格式手选（无 `ImportConfirmSuggested`、不自动当 JSON），点取消无数据变化；
  - **资产包 `.gtbpack`**：检测确认→预检Confirm（术语3条、TM48条；预计新增术语1/TM新增48）→真实点确定→术语表重新出现`龙焰→龙之焰`、`translation-memory.json`创建11,142B（Entries48）、项目SHA不变；
  - **汉化补丁 `.gtboxpatch`**：检测确认→预检Confirm（补丁48行精确匹配48/48，未译将填充8、保留已有2、相同38）→真实点确定→**8条已清空段落全部恢复为补丁译文并保存项目**，不改游戏文件。
- 综合独立校验：`validation.json/txt` **42/42 PASS**；自有GTBox进程全部退出（当前0）；隔离临时数据副本已清理（保留外部导出/证据）；H真实data与模板未改（仅只读/从未作为GTBOX_DATA_DIR；最新mtime早于本任务）；未修改产品/版本/未commit/push/联网/未启动Steam/游戏。详细未验/边界见§6。

## 1. 环境、被测版本与数据隔离

| 项 | 实际值 |
|---|---|
| 工作根/HEAD | `H:\File\DeepSeek\GTBox`，任务起始 HEAD `d1eb2699`（1.87.53交付记录） |
| A导出被测H | `H:\Game\Other\GTBox\GTBox.exe`，FileVersion **1.87.53.0**，ProductVersion `1.87.53+38d0f1aabe859d5d8212beb701ba84f78bbb5963`，exe mtime2026-12-23 19:12:46，bytes72,151,232，SHA256 `0E5B1A28C7336BDF796BED2C5D441F57D9AB59D29A601BBC55C68938FB8D5195`；运行19:51:01–19:52:51 |
| B导入被测H | lead在B准备期间将安装版升级为 **1.87.54.0**，ProductVersion `1.87.54+4e0ab423b9267f922ca460a8f41ad1bbf9ed5b5a`，exe mtime20:04:38，bytes72,151,440，SHA256 `52F29A9AB1592E6342D6342E0621F2D0D01FB16D929511EE9DDBC61510B02381`；lead确认仅Host退出确认修复+版本号，新UI代码同1.87.53；B1/B2运行20:12:53–20:14:00 / 20:17:15–20:17:35（日志均记录 ver1.87.54.0/prod1.87.54+4e0ab4…） |
| A数据 | 只读模板 `H:\File\DeepSeek\gtbox-library-test\data-wiring-visual`（139MB级/137文件）robocopy到外部私有 `audit\r38-transfer-e2e\data-A-full`（164,657,542B）；仅修改副本settings：UpdateAutoCheck=false/回环更新源、LastGameId/LastHostGameId=`6491e4d96d1e22c555b4f48249b057c3`（Ashfall RPG v0.6.4，twine，ja→zh-CN，16838段全已译）、Window1280×860；`GTBOX_DATA_DIR`仅指该副本 |
| B夹具（隔离裁剪副本） | robocopy模板到外部 `data-B-fixture`；仅在该副本将Ashfall项目裁剪为**60段/4文件**（`chapter01.txt`..`chapter04.txt`，每文件15段：12已译+3未译，合计**48已译+12空译**；原文/译文取原Ashfall项目前60条干净真实文本，Id/Locator保留，File重映射为4安全相对文件仅为测分片）；副本glossary额外加入启用全局术语`龙焰→龙之焰`（用于资产包导入校验）；清空副本TM/统计缓存。**模板未改** |
| 辅助工具 | `tools\compat-ui-transfer\e2e-r38\E2eUiHelpers.ps1`（真实UIA/Win32/SendKeys/物理点击）、`run-export-e2e.ps1`、`run-import-e2e.ps1`、`make_fixture.py`、`prepare_imports.py`、`validate_e2e.py`；仅使用真实H安装版/真实系统对话框/真实UIA，无mock、无源码修改 |
| 隔离/清理 | 所有H启动用 `GTBOX_DATA_DIR=<外部副本>`、`GTBOX_NEWFRONT_PAGE=1`、临时副本强制关闭自动更新；只结束自有PID；自有GTBox最终为0；外部临时数据副本`data-A-full`（164,656,261B）、`data-B-fixture`（141,183,163B）、`probe-out`已删除；大导出/证据保留外部`audit`；H真实data顶层最新mtime2026-12-21、模板最新mtime2026-12-21（均早于本任务，未写） |

## 2. A：真实导出六格式（H1.87.53，真实系统保存/选择目录对话框）

### 2.1 真实UI操作路径与自动化

每一格式：主窗口真实UIA `InvokePattern` 点 `ExportTranslationButton`→自绘`GTBox 译文交换`窗口（标题「导出译文」）→按 AutomationId 真实点对应选项→等待本进程的 `#32770` 系统对话框：
- SaveFileDialog（CSV/JSONL/JSON/资产包/补丁）：枚举H自有顶层 `#32770`，窗口标题分别为 `导出 CSV（Excel 编辑）`/`导出 JSONL（每行一条，带 id）`/`导出 JSON（{原文: 译文}）`/`导出翻译记忆+术语资产包`/`导出可分享汉化补丁包`（均960×540）；UIA文件名编辑为 **aid=1001, class=Edit**；`SetForegroundWindow`→物理点击Edit中心→`Ctrl+A`→`SendKeys.SendWait(完整路径)`→`Enter`；UIA Name回读与目标路径一致，保存对话框关闭，文件真实生成。
- PickFolder（分片）：`#32770` 标题 `选择导出目录（每份数据文件会生成一个 CSV）`；`SetForegroundWindow`→`Ctrl+L`→SendKeys父目录→Enter导航→物理点击UIA `Pane name='选择文件夹' aid=1 class=Button`；对话框关闭；随后生成时间戳子目录。
- 每格式导出后自绘通知弹窗（标题`GTBox`，`知道了|OkButton`）真实读取并点知道了关闭；分片通知后应用调用打开Explorer目标文件夹（本任务结束该窗口未见残留；未终止其它Explorer）。

### 2.2 实落盘结果（`audit\r38-transfer-e2e\exports\full\`；完整校验见`validation.json`）

| 格式/实际输出文件 | 字节 | 真实UI/结果通知 | 独立结构校验（Python） |
|---|---:|---|---|
| CSV `Ashfall_full.csv` | 2,487,539 | 保存成功；`已导出 16838 条。同目录还写了一份 Ashfall_full.glossary.tsv` | UTF-8 BOM；表头 `id,原文,译文,文件,定位,类型`；16,838数据行全部6列；首行 `tw-pg-1-0 / Barber's Corner / 理发店`；CSV每项含引号/换行解析正常（csv.reader） |
| JSONL `Ashfall_full.jsonl` | 3,330,026 | 保存成功；导出16838 | 共16,839行：首行 `GTBox_Meta_DO_NOT_REMOVE` meta（tool GTBox/version2/game Ashfall/source ja/target zh-CN/count16838/format jsonl）；后续16,838行每行对象，键 `id,src,dst,file,loc,kind`；首条`tw-pg-1-0` |
| JSON `Ashfall_full.json` | 1,596,011 | 保存成功；导出16838 | 顶层 `GTBox_Meta_DO_NOT_REMOVE` meta（version2/engine twine/count16838/protectControlCodes false）+ **16,838个原文→译文键**；首条 `"Barber's Corner":"理发店"`；无重复丢失 |
| 资产包 `Ashfall_full.gtbpack` | 734,293 | `已导出翻译记忆+术语资产包：…术语 2 条；翻译记忆 16838 条…大小 734,293 字节 · 格式版本 v1` | ZIP条目恰 `manifest.json, glossary.json, tm.jsonl`，testzip None；manifest `format=gtbox-asset-pack, formatVersion=1, minReaderVersion=1, glossaryCount=2, tmCount=16838, gameTitle=Ashfall RPG v0.6.4`；manifest列出的glossary.json(288B)/tm.jsonl(4,188,643B) 大小+SHA-256均复算匹配；glossary2条数组（含全局`勇者→勇士`和`You`）；tm.jsonl 16,838行全部非空且含original/translated/sourceLang/targetLang/scope等 |
| 汉化补丁 `Ashfall_full.gtboxpatch` | 822,630 | `已导出可分享汉化补丁包：…含 16808 条已译文本…跳过控制码结构不一致的译文 30 条…` | ZIP条目恰 `manifest.json, translations.jsonl`，testzip None；manifest `format=gtbox-patch, formatVersion=1, minReaderVersion=1, entryCount=16808, sourceLang=ja,targetLang=zh-CN,engine=twine`；translations.jsonl 16,808行全部有非空translated（键 original,translated,file,locator,kind）；manifest列出的translations.jsonl 3,219,537B/大小+SHA-256匹配 |
| 分片目录 `split-parent\Ashfall RPG v0.6.4_分片_20261223-195248\` | — | PickFolder成功；`导出完成：1 个文件、16838 条。`目标路径；说明整套/单片方式 | `_index.csv` 88B（BOM；表头 `源文件,条数,导出文件`；1行 `Ashfall RPG v0.6.4.html / 16838 / Ashfall RPG v0.6.4.csv`）；分片 `Ashfall RPG v0.6.4.csv` 2,487,539B，表头同CSV，**16,838数据行**；`_index.glossary.tsv`旁文件55B。**真实Ashfall项目源只1个html → 整套仅1片**；多片整套/单片行为在§3裁剪夹具验证 |

- 附带 `Ashfall_full.glossary.tsv` 55B（因模板 settings `ExportWithGlossary=True`，应用按设计同目录写入）；结构与分片旁 `_index.glossary.tsv` 一致，不是产品异常。
- 导出通知真实文案包含「填好译文后点『导入译文』回来」等；A全部完成后停止自有H，进程0。

## 3. B：真实导入、确认、回填、资产包/补丁、分片整套/单片、坏zip

### 3.1 裁剪夹具真实导出（B输入来源，全部真实UI导出，`audit\exports\fixture\`）

在隔离`data-B-fixture`（60段/4文件/48已译+12空+额外术语`龙焰`）用同一真实UI脚本导出六格式：**全部PASS**（`evidence\fixture-export\export-summary.json`）：CSV 4,945B、JSONL 8,191B、JSON 3,332B、资产包2,572B（manifest glossaryCount=3、tmCount=48，含`龙焰→龙之焰`）、补丁2,381B（entryCount=48全非空）、分片目录4片（`chapter01.csv`..`chapter04.csv`各15行 + `_index.csv` + `_index.glossary.tsv`）。
修改版输入由`prepare_imports.py`从上述**真实导出文件**复制修改（不复制大游戏资源）：`inputs\import_modified.csv/.jsonl/.json`、`split-whole\`（改chapter02/03各1条）、`split-single\`（改chapter03/04各1条）、`corrupt_unknown.zip`（故意损坏字节）、`valid_unknown_format.zip`（有manifest.json但`format=r38-unknown-format`，非GTBox格式）；`inputs\import-plan.json`记录全部目标/marker/路径。复制修改前的隔离glossary移除`龙焰`条目（用于验证资产包重新导入新增），TM文件届时不存在。

### 3.2 B1真实导入8例全部PASS（H1.87.54；`evidence\import-b1\import-b1-summary.json`）

真实操作序列：主窗`ImportTranslationButton`真实Invoke→Windows `OpenFileDialog`（H自有`#32770`960×540，标题`选择要导入的译文文件（分片整套导入请选择 _index.csv；只导入单张分片 CSV 直接选该文件）`；**OpenFileDialog文件名编辑为 aid=1148 class=Edit（嵌套ComboBoxEx32/ComboBox），地址栏才是aid=1001 ToolbarWindow32**；物理点击Edit中心→Ctrl+A→SendKeys完整路径→Enter）→`GTBox 译文交换`自绘格式检测弹窗→真实点确认/取消→（资产包）二次确认等。

| # | case / 真实输入 | 自绘检测弹窗（实际读取） | 真实点击/通知（实际读取） | 持久化/状态验证（PASS） |
|---|---|---|---|---|
|1| **CSV文本回填** `inputs\import_modified.csv`（改id`tw-pg-1-0`译文→`CSV回填_理发店`）| 标题「导入译文」；`检测到【CSV 表格】格式译文，是否按 CSV 表格 格式导入当前项目？`；按钮 `导入CSV 表格 译文|ImportConfirmSuggested`、`取消|TransferCancel` | 点击ImportConfirmSuggested→Info ThemedDialog仅`知道了|OkButton`：`导入完成。更新 1 条，47 条内容没变`→点知道了并关闭 | 等待项目保存后读隔离项目JSON：`tw-pg-1-0.Translated = CSV回填_理发店`（原理发店）真实持久化；项目hash变化 |
|2| **JSONL文本回填** `inputs\import_modified.jsonl`（改id`tw-pg-7-0` dst→`JSONL回填_谁活下来了？`）| `检测到【JSONL 行式】格式译文，是否按 JSONL 行式 格式导入当前项目？`；按钮`导入JSONL 行式 译文|ImportConfirmSuggested` | Info：`导入完成。更新 2 条，46 条内容没变`（前一步CSV标记被本全量旧行回退1条+本目标1条） | 项目JSON已持久化`JSONL回填_谁活下来了？`；PASS |
|3| **JSON文本回填** `inputs\import_modified.json`（改原文键`Build the man…left of the world.`→`JSON回填_建造…`）| `检测到【JSON 交换】格式译文，是否按 JSON 交换 格式导入当前项目？`；按钮`导入 JSON 交换译文|ImportConfirmSuggested` | Info：`导入完成。更新 2 条，46 条内容没变`（回退前一步JSONL标记+本目标） | 项目JSON对应id`tw-pg-7-1`持久化为`JSON回填_建造那个即将继承世界残余的人。`；PASS |
|4| **分片整套** `inputs\split-whole\_index.csv`（复制真实4片导出，改chapter02 id`tw-pg-29-0`→`WHOLE_A_分片整套_密林`、chapter03 id`tw-pg-68-0`→`WHOLE_B_分片整套_村庄`）| `检测到【分片 CSV】整套索引 _index.csv，是否按分片 CSV 格式导入全部分片到当前项目？`；按钮 **`导入全部分片 CSV 译文|ImportConfirmSuggested`** | Info：`分片导入完成。更新 3 条，45 条内容没变，分片文件 4 个`；各分片：chapter01更新1、chapter02更新1、chapter03更新1、chapter04更新0；点知道了 | 项目JSON两个marker均已持久化（chapter02/03跨片都写入）；整套读取4片PASS |
|5| **单张分片CSV** `inputs\split-single\chapter03.csv`（复制真实4片导出，改chapter03 id`tw-pg-69-0`→`SINGLE_OK_仅本片_废弃的房屋`、chapter04 id`tw-pg-86-0`→`SINGLE_SHOULD_NOT_IMPORT_工业区`）| **识别为CSV表格（非分片整套）**：`检测到【CSV 表格】格式译文，是否按 CSV 表格 格式导入当前项目？`；按钮`导入CSV 表格 译文|ImportConfirmSuggested` | Info：`导入完成。更新 2 条，10 条内容没变`；点知道了 | 项目JSON：chapter03目标已持久化为`SINGLE_OK_仅本片_废弃的房屋`；**chapter04的`SINGLE_SHOULD_NOT_IMPORT`未写入，仍为原`工业区`**；PASS |
|6| **损坏zip** `inputs\corrupt_unknown.zip`（随机损坏字节）| 标题「导入译文」；`无法自动识别该文件的译文格式，请手动选择按哪种格式导入当前项目：` `若文件损坏或格式不符…不会修改数据`；**无ImportConfirmSuggested**；手动六格式按钮全部可见：`ImportFormatCsv/ImportFormatJsonl/ImportFormatSplit/ImportFormatJson/ImportFormatAssetPack/ImportFormatGamePatch` + `取消|TransferCancel` | 真实Invoke `TransferCancel`；弹窗关闭，无ThemedDialog/无自动JSON尝试 | 取消后项目SHA256不变；**不自动JSON** PASS |
|7| **有效但未知format的zip** `inputs\valid_unknown_format.zip`（合法ZIP，manifest.format=`r38-unknown-format`）| 同上：无法自动识别→手动六格式六按钮全可见、无ImportConfirmSuggested | 真实Invoke取消→关闭无后续 | 项目SHA不变；PASS（未知zip不自动JSON） |
|8| **资产包二次确认** `exports\fixture\Ashfall_full.gtbpack`（真实导出，glossary3/TM48；导入前隔离glossary已移除`龙焰`，无TM文件）| `检测到【资产包 .gtbpack】格式译文，是否按 资产包 .gtbpack 格式导入当前项目？`；按钮`导入资产包 .gtbpack 译文|ImportConfirmSuggested` | 点确认→**Confirm ThemedDialog**（`取消|CancelButton`、`确定|OkButton`，标题文本`导入资产包`）：`资产包格式 v1，已通过完整性校验。来源游戏：Ashfall RPG v0.6.4 包内术语 3 条；翻译记忆 48 条。…预计：预检资产包：术语 新增 1、更新 0、无变化 2…翻译记忆 新增 48、替换 0…确认导入吗？`→真实点`确定`→**Info**：`已导入资产包：术语 新增 1…翻译记忆 新增 48…`→点知道了 | 隔离glossary已重新写出并含`龙焰→龙之焰`（sources 勇者/You/龙焰）；`translation-memory.json`真实创建，11,142B，JSON顶层Version/Enabled/UpdatedAt/**Entries（48）**；项目SHA前后相同（资产包只改术语/TM不碰项目）；PASS |

- **B1总结果：8/8 PASS**；日志 `evidence\import-b1\import-e2e-20261223-201253.log`（记录每步UIA按钮/通知原文/项目持久化结果）。

### 3.3 B2补丁二次确认+实际恢复（H1.87.54；`evidence\import-patch\import-patch-summary.json`）

- 在B1完成、自有H退出后，对隔离`data-B-fixture`项目JSON**清空8个已译段落**（原clean indices37–44，chapter04：`tw-pg-85-0`地铁隧道、`86-0`工业区、`90-0`医院、`91-0`急诊室、`92-0`手术室、`94-0`重症监护室、`96-0`地下室、`97-0`医疗舱）；其余保持（此时非空40/空20），记录`import-plan.json.patchTargets`。
- 重新启动自有H1.87.54真实UI：点导入→OpenFileDialog选择真实夹具导出 **`exports\fixture\Ashfall_full.gtboxpatch`**→检测弹窗：`检测到【汉化补丁 .gtboxpatch】格式译文，是否按 汉化补丁 .gtboxpatch 格式导入当前项目？`；按钮`导入汉化补丁 .gtboxpatch 译文|ImportConfirmSuggested`→点击。
- **二次确认ThemedDialog**（`取消|CancelButton`、`确定|OkButton`，标题文本`导入汉化补丁包`）真实预检原文：`补丁包已通过完整性校验（来源：Ashfall RPG v0.6.4，ja → zh-CN）。预检结果：· 补丁共 48 行，匹配当前项目 48 行；未匹配忽略 0 行 · 行匹配分项：精确匹配（File+Locator）48 行 / 按原文回填 0 行 · 未译将被填充：8 条 · 已有译文不同、将被保留（默认 skipExisting）：2 条 · 已有译文与补丁相同（无需改动）：38 条 …确认导入吗？`→真实点`确定`。
- **Info ThemedDialog**：`已导入汉化补丁：补丁匹配 48/48 行，未匹配忽略 0 行；新填充 8 条、覆盖 0 条、保留已有 2 条、已相同 38 条（已有译文不同共 2 条）；行匹配分项：精确匹配(File+Locator) 48 行 / 按原文回填 0 行；已保存到项目文件（未修改游戏文件）…需要时请点「写回游戏文件…」…`→点知道了。
- **结果验证PASS**：项目JSON等待保存后逐段核对8个清空Id均恢复为补丁译文（`tw-pg-85-0`..`tw-pg-97-0`全部ok=True：地铁隧道/工业区/医院/急诊室/手术室/重症监护室/地下室/医疗舱）；**不写游戏文件**、无外部游戏接触；补丁二次确认与填充8条/保留已有2条/相同38条与预检一致。case耗时8.8s，PASS1/1。

## 4. 综合校验与证据文件

- 外部 `audit\r38-transfer-e2e\validation.json/.txt`：**VALIDATION 42/42 passed; failed=[]**，覆盖：
  - A六格式实际文件存在/非空/编码/表头/行数/首行、JSONL/JSON meta、ZIP条目/manifest格式/文件size+SHA256、补丁全非空译文16808、分片_index+行数；
  - 夹具真实六导出全PASS、夹具资产包manifest glossary3/TM48/含龙焰、补丁48行；
  - B1八case PASS及各自checks、TM文件非空48 Entries、glossary重新含龙焰、项目最终保留wholeA/single_ok且other-shard未导入；
  - B2 case PASS、二次确认原文含关键预检统计、8段恢复逐项ok。
- 原始导出验证：`audit\r38-transfer-e2e\export-validation.txt`（A全尺寸结构与首行样例）；真实导出完整文件保留在`audit\r38-transfer-e2e\exports\full\`、`exports\fixture\`（大导出不复制进仓库）；输入/修改/坏zip在`audit\r38-transfer-e2e\inputs\`；完整运行日志/摘要外部`evidence-import-b1/`、`evidence-import-patch/`、`run\e2e-r38\`（外部最终可运行脚本副本）与仓库轻量副本。

## 5. 清理/边界/未验

- **清理**：全部自有H进程已停止（进程检查GTBox=0）；未启动Steam/游戏/联网；只关闭自有H；隔离数据副本`data-A-full`/`data-B-fixture`与`probe-out`已删除（外部audit），未删除大导出/摘要/日志证据；仓库只同步轻量脚本和JSON/log证据，未复制导出大文件/临时data/PNG。
- **H真实data/模板**：本任务从未把真实`H:\Game\Other\GTBox\data`或模板直接作为`GTBOX_DATA_DIR`；两者最新文件mtime2026-12-21（早于本次19:33开始），未改；脚本中的settings只改外部副本；真实H安装版只读启动用于UI；未写产品源码/版本/未commit推送（lead负责收集提交）；无真实游戏/真实库接触。
- **自动化说明（非产品bug）**：
  - 首轮B1 20:09 8例失败是脚本`Set-R38NativeFilePath`只找SaveFileDialog的aid1001 Edit；实测OpenFileDialog文件名控件是**aid1148 class=Edit**（1001是地址栏），适配外部helper后重跑B1 8/8 PASS；仓库最终脚本已同步修复版。
  - 20:12–20:14 B1运行与lead聚焦UIA发生GTBox并发，导致lead那轮Esc前台失败；双方已确认非产品bug，lead单独重跑46/46 PASS；本报告B1只采用隔离空档+自有PID/数据结果，B1日志无其它GTBox选项（脚本启动前预检查/等空档；B1期间无其它H，由lead消息核实）。
- **未验/限制**：
  - 导出选项「取消/Esc不落盘」本轮未重复逐项（Round36已覆盖格式弹窗取消/Esc；本轮A专注六格式成功落盘），SaveFileDialog取消/覆盖已有文件确认未逐项真实点击；
  - 真实Ashfall全量项目只有1个源文件，故分片整套只有1片；**多片整套4片/单片只导chapter03/忽略chapter04**用裁剪夹具（60段/4文件，File字段重映射为安全合成名，原文/译文取真实Ashfall前60干净句）验证，不等同于真实多文件商业项目；资产包/补丁在裁剪夹具上验证，未写回任何真实游戏；
  - 资产包导入后验证了glossary+TM文件Entries48及项目SHA未变；未进一步启动翻译/真实查询TM命中；补丁只在当前项目合并，不触发「写回游戏文件」；未测试实际游戏文件修改；
  - 坏zip/未知format zip只验证手选六格式出现+取消不落数据；未在手工六格式中继续选择某格式强制解析坏文件（超出任务要求的“不自动JSON/可取消”）；
  - B2测试在H1.87.54（Host修复版，UI与1.87.53同）；A在H1.87.53；没有在1.87.53上跑B（lead升级所致），未改变产品版本；
  - 无人工目视；结论全部来自真实UIA元素名/真实窗口/真实文件系统ZIP/CSV/JSON/项目内容校验；未测并发/多实例、不同DPI/缩放、非中文Windows。

## 6. 交付物/索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\translation-transfer-e2e-2026-12-23.md` |
| 脚本（repo，最新修复版） | `tools\compat-ui-transfer\e2e-r38\{E2eUiHelpers.ps1, run-export-e2e.ps1, run-import-e2e.ps1, make_fixture.py, prepare_imports.py, validate_e2e.py}` |
| 轻量证据（repo） | `tools\compat-ui-transfer\e2e-r38\evidence\{export-summary.json, export-e2e-*.log, export-validation.txt, fixture-export\*, fixture-info.json, import-plan.json, validation.json/.txt, import-b1\*, import-patch\*}`（纯文本/JSON；不含大导出/临时data/PNG） |
| 外部审计根（大导出/输入/证据保留） | `H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\{exports\full, exports\fixture, inputs, evidence-import-b1, evidence-import-patch, fixture-meta, validation.json, validation.txt, export-validation.txt, run\e2e-r38}` |
| 外部最终可运行脚本副本（已含修复） | `H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\run\e2e-r38\{E2eUiHelpers.ps1, run-export-e2e.ps1, run-import-e2e.ps1}` |
| H安装版核验 | A:1.87.53 SHA0E5B1A28…5195；B:1.87.54 SHA52F29A9A…2381（当前安装版，未改其文件） |
