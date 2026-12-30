# Round147 证据（注入主线，T5-C）：Godot 原生桥 C# `project→map`（`godotnative --map`）与实验生成器差分全等（1.88.95）

日期：2026-12-30 16:4x–17:0x（Asia/Shanghai）
轮次：Round 147（承接 Round146；非推送节点，下一节点 **Round155**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r291-t5c-godotnative-map`
产品：**1.88.95**（`8d25de03a0b5327f618ab537506038d88f44e9c7`）；H 安装 `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`
性质：**注入主线（T5-C）**：C# `project→map` 离线生成器进入 CLI，作为 native 桥 map 的正式生成路径候选；本轮未启动游戏、未注入、未改原样本。

## 1. 实现（1.88.95，`8d25de03`）
- 新增 `src/GTBox.Core/Engines/GodotNativeMap.cs`：
  - `GodotNativeMapResult`；常量 `MaxEntries=64`/`MaxFromBytes=127`/`MaxToBytes=255`（对应 `experimental/godot_bridge/src/shm_ring.h` 的 `GTBOX_MAP_MAX`/`FROM_MAX-1`/`TO_MAX-1`）。
  - `NormalizeKey(text)`：`NormalizationForm.FormKC` + 折叠空白 + trim（`char.IsWhiteSpace` + U+001C–U+001F 以对齐 Python `str.isspace`）。
  - `WireProblem(key, translated)`：from >127B/ to >255B → 逐字符控制（<32 或 127）→ `=>` → key 以 `#` 开头 → 译文首尾空格/Tab；顺序与 Python `_wire_problem` 相同。
  - `Generate(projectPath, capturePath?)`：严格 UTF-8 读项目（非法字节抛 `InvalidDataException("project is not valid UTF-8")`，自动剥 BOM）；根须为对象且 `Segments` 为数组；遍历段：
    - 非对象→`non_object_segment`；`Excluded`/`Failed` 仅 JSON `true` 计数并在类型检查后**优先剔除**（`excluded`/`failed`，残留旧译文不参与分组/冲突/入 map）；
    - `Original`/`Translated` 非字符串→`non_string_field`；原文全空白→`empty_original`；译文全空白→`empty_translation`；去首尾空白后相等→`same_as_original`；`semantic_valid_segments++`；原文同时含 `[` `]` 计数；
    - 规范化键为空→`normalized_key_empty`；规范化键与原文字节不等→`normalization_changed_originals++` + `normalization_not_wire_exact`（raw 桥不做规范化）；
    - 按 key 首次出现顺序分组（first_segment_index/出现次数/译文集合/File/Locator 原始 JSON 节点）；同键多译文→`conflicting_translation_key` 剔除（按出现次数累计）；同译文重复→计数 duplicate_keys/duplicate_occurrences；线缆不合格→按原因累计出现次数；其余为 safe（eligible_unique_keys）。
  - capture：逐行 `File.ReadLines(..., UTF8 replacement)`，坏行/非对象行忽略；仅 `event=="text_captured"` 且 `text` 为非空字符串计数；无 capture 时项目顺序取前 64（`selection_mode=project_order`）；有 capture 时仅取 observed>0 的 safe 键，按频次降序 + first_segment_index 升序，截断 64（`observed_capture_ranked`）；统计 `distinct_nonempty_captured_texts/captured_event_count/matched_project_distinct_keys/matched_project_captured_events_before_cap/selected_keys_observed_events/selected_unique_event_coverage`。
  - stats JSON 字段与 Python 版一一对应（schema=1、project{game_title,engine_id,revision,source_lang,target_lang}、skipped_reason_counts 按 key 排序、selected 条目含 key/translated/first_segment_index/occurrences_in_project/file/locator 及 capture 时的 observed_captured_count、wire_limits）；仅 `tool` 字段不同（`GTBox.Core/Engines/GodotNativeMap.cs (C# port of experimental/godot_bridge/project_to_map.py)`）。
  - `Write`：创建父目录；map 以 UTF-8 no BOM/LF 原样写入 `out.tmp` 后 `File.Move(..., overwrite:true)`；report 以 pretty JSON + `\n` 同法原子写入。
- `GodotNativeCommand.cs`：新增 `--map` 分支：需 `--project` 与 `--out`（缺→用法+exit1）；可选 `--capture`/`--report`；成功打印 `OK map_entries=… eligible_unique_keys=… omitted_due_to_bridge_cap=… selection_mode=…` 与 `map=… report=…`；捕获 JSON/IO/无效数据/编码异常→`godotnative map 错误：…` + exit2；帮助新增说明。
- 版本六文件 1.88.95；`SelfTest.cs` 注册 `TestGodotNativeMap()`；新增 `src/GTBox.App/SelfTest.GodotNativeMap.cs` 5 条断言（夹具与 Python `test_project_to_map.py` 相同）：
  1. 过滤/冲突/规范化/线缆限制：entries=11/eligible=11/len=76；duplicate keys=1/occurrences=1；conflict keys=1/segments=2；normalization_changed=3；brackets=1；excluded=1；skip `excluded`1/`empty_translation`2/`empty_original`1/`same_as_original`2/`normalization_not_wire_exact`3/`contains_arrow_delimiter`2/`from_starts_with_hash`2/`from_too_long`1/`to_too_long`1/`to_edge_ascii_whitespace`1/`control_char_or_newline`1/`conflicting_translation_key`2。
  2. 64 槽 + 127B/255B 边界 + 溢出：64 行 Key00..Key63、eligible 65、omitted 1、from_too_long 1/to_too_long 1；边界单条 `A*127=>B*255\n`；65 键截断 64 不含 Key64。
  3. capture 频次排序：`C=>丙C\nA=>甲A\nB=>乙B\n`；mode observed_capture_ranked；distinct 4/events 6/matched distinct 3/matched events 4/selected events 4/coverage 4/6；selected counts [2,1,1]；坏行忽略。
  4. Excluded/Failed：Keep/Keep2/Normal3 三条；excluded_segments 5、failed_segments 5、conflict 0；skip excluded 5/failed 4（BothFlags 计入两 flag 总数但 skip 取 excluded 优先）。
  5. 无效 schema/缺失文件抛出；换行译文→空 map（control_char_or_newline 1）；BOM 项目可读；合法输出字节恰为 UTF-8 no BOM `Start=>开始\n`；规范化/线缆函数断言。

## 2. 差分验证（Debug CLI 12 组；H 1.88.95 CLI 8 组真实项目）
- 方法：同一 `--project/--capture` 分别运行 Python `experimental/godot_bridge/project_to_map.py --project P --out py.map --capture C --report py.json` 与 `gtbox-cli godotnative --map --project P --out cs.map [--capture C] --report cs.json`；比较 map 原始字节 SHA-256 与 report JSON（忽略 `tool`）。脚本 `run-map-diff.py`、结果 `map-diff.json`（Debug 12 组）与 `map-diff-h.json`（H 8 组）、输出 `diff.out.txt`/`h-cli-diff.out.txt`。
- **结果：Debug 12/12 map 字节全等且 stats 全等；H 8/8 map 字节全等且 stats 全等**（`ALL_MAP_EQUAL True ALL_STATS_EQUAL True`）。表（H CLI 结果，SHA 为 map 字节）：

| 数据集 | 项目（真实） | capture | 退出 | map 条数 | eligible | omitted | map 字节 / SHA-256 前缀 | 模式 |
|---|---|---|---|---|---|---|---|---|
| mobhent_m10baseline | Mobhent-0.2.4（8,849 段） | M10 `mobhent-baseline-ui/capture.jsonl` | 0 | 1 | 6,890 | 0 | 45B / `1a864879c81d3081` | observed_capture_ranked（`SYSTEM`） |
| mobhent_nocapture | 同上 | 无 | 0 | 64 | 6,890 | 6,826 | 7,912B / `ac6c3cb8008c9268` | project_order |
| justan_m9baseline | JustanNPC0.2（975 段） | M9 `baseline-controller/capture.jsonl` | 0 | 14 | 636 | 0 | 1,441B / `781b1e88b4688247` | observed_capture_ranked |
| justan_nocapture | 同上 | 无 | 0 | 64 | 636 | 572 | 6,783B / `5f12e61c192a4292` | project_order |
| goingflat_m7 | Going Flat（23,451 段） | M7 `goingflat-controller/capture.jsonl` | 0 | 7 | 20,103 | 0 | 510B / `94b0cbcf79376186` | observed_capture_ranked |
| goingflat_nocapture | 同上 | 无 | 0 | 64 | 20,103 | 20,039 | 5,349B / `f73605954a160dbe` | project_order |
| pone_m9 | pone-pinkie（410 段） | M9 `pone-regression/capture.jsonl` | 0 | 0 | 267 | 0 | 0B / `e3b0c442…`（空 map） | observed_capture_ranked（真实观察无匹配） |
| pone_nocapture | 同上 | 无 | 0 | 64 | 267 | 203 | 8,008B / `1beb47fb5e9d4256` | project_order |

- Debug 额外 4 组（H 未跑，与 Python 全等）：mobhent_m14real（1 条/45B，同 `1a864879…`）、justan_m14real（14 条/1,441B，同 `781b1e88…`）、synthetic_m13_mobhent64（64 条/2,535B，`051c4c71f6a70b09…`）、synthetic_m13_justan64（64 条/2,938B，`bdcc3fd0a8ac801c…`）。
- 与历史记录交叉一致：Mobhent observed map 45B SHA `1A8648…075BC`（M10/M14）；Going Flat M7 map 510B `94B0CB…5DC36`（M14）——C# 产物与历史实验产物一致。
- 完整 SHA（各组均见 `map-diff.json` 的 `csMapSha`；H 见 `map-diff-h.json` 的 `mapSha`）：
  - mobhent observed 45B `1a864879c81d3081025a6cfc638cbf5ce55135bfca85251898c0588b9d6075bc`（与 M10/M14 记录一致）
  - mobhent nocapture 7,912B `ac6c3cb8008c92681c15513173e7e2b259d257e25f28db4165d2ccdaeb065905`
  - justan observed 1,441B `781b1e88b46882471abc920e570c8fd3c945d4d075bd14b2daa8785ade8d4690`；nocapture 6,783B `5f12e61c192a429265f586c7a8720bd3bdfd5c086a2379bfb410d118ea06a205`
  - goingflat observed 510B `94b0cbcf793761861940d1d3036137cb4ed73764cc22979235ad0ff275d5dc36`；nocapture 5,349B `f73605954a160dbe1c01e566cbd63c5aa88f44971e3d49a150239c69e0303a5e`
  - pone observed 0B `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`；nocapture 8,008B `1beb47fb5e9d425673aa92a6a35823117484c9f15a201ff441bdef96a9bf7223`
  - synthetic M13 mobhent64 2,535B `051c4c71f6a70b092fc3037b824882b0c03ea90f445d100f86aec05ee201aad5`；justan64 2,938B `bdcc3fd0a8ac801cc6d8b7e5659478c119b12b3c47b4f047b170309128bc0b5c`

## 3. fail-closed / IO
- H CLI：`godotnative --map` 无参 → exit **1**（用法）；`--project absent.json` → exit **2**（Could not find file）；`{"Segments":3}` → exit **2**（not a GTBox TranslationProject）；非法 UTF-8 项目字节 → exit **2**（`project is not valid UTF-8`，`verify/invalid-utf8.out.txt`）。
- 自测验证：换行译文→空 map；BOM 项目可读；输出严格 UTF-8 no BOM/LF；原子写 `.tmp` 替换。
- 全程未启动游戏/未注入/未改样本/未联网；未写 H/audit 之外的产物。

## 4. 边界
- `--map` 纯离线只读生成；不自动接入 `godotnative --run`（运行仍需显式 `--map-file`）；无 C# 两阶段编排（baseline 观察→生成 map→再起游戏 live），对应实验 `run_project.py` 尚未移植。
- 未用 C# 控制面真机 Mobhent/GoingFlat/Justan（early）；未真机验证 `--map-file` 的 applied>0 / 热更新；未复测强杀/超时。
- 差分覆盖 4 个真实项目（各 1 个项目文件版本）+2 个合成项目 + 它们的真实捕获子集，不等于全部历史项目/全 Unicode；NFKC 结果依赖 .NET 运行时 Unicode 版本（与 Python 的 Unicode 版本差异可能在极新字符上出现）；控制字符判定按 UTF-16 码元（与 Python `ord(c)` 对增补平面码点均 >127 等价）。
- 实验二进制仍不嵌入产品/不自动下载；T5-B 六项产品化门槛仍适用；不替换默认 `godotscript`。

## 5. 门禁与状态
- Debug **1797/1797**（`selftest-debug\logs\selftest-20261230-164701.log`，新增 5 条均 PASS）；H **1796/1796**（`verify\h-selftest\logs\selftest-20261230-165635.log`，5 条均 PASS）。
- CLI bridge：PID 9136、`echo:h-r147`、exit 0、328ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`；E dist **1.88.91–1.88.95**（移除 1.88.90）；G/E 同步 clean；未 push（远端 main `ac791ef52fc494de86928e1472cc9d6482a33fcf`；提交后本地/E 领先 **5**；下一节点 **Round155**）；无残留/无 in_progress。
- 文档：本证据、`release-notes-1.88.95.md`、`计划-T5-Godot原生桥-2026-12-30.md` §11；README/交接/目标 §5.68/路线图/P0/主计划 §62。

## 6. 下一步（Round148）
- 用 C# 生成的真实 map（Justan M9 baseline 14 条 1,441B）经 `godotnative --run --game <Justan副本> --map-file <C# map> --observe-ms …` 真机验证 applied>0 与安全卸载（early-inject 路径首测）；或 Mobhent/GoingFlat 副本逐个 C# 控制面冒烟。
- 设计/实现 C# 两阶段编排（`--run` 的 baseline→map→live 或独立编排命令，复用 GodotNativeMap/GodotNativeSession）；`--map-file` 热更新/坏 map 真机；强杀/超时用例；六项门槛（构建可复现/哈希/许可声明、资源嵌入/完整性）。
