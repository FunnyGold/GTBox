# GTBox Godot 原生桥 POC M10 报告：真实GTBox翻译项目JSON → Godot map、Mobhent真实命中率与最小接线设计（2026-12-22）

> 任务 `task-141`（子智能体 `godot-native-bridge-dev`，承接 [M9 报告](godot-native-bridge-m9-2026-12-22.md)）。**先重新加载并遵循 `ponytail` skill**：仅新增一个标准库Python生成工具+自检及文档/证据，未改DLL/injector/controller/主产品；不新增服务/网络/依赖/抽象。只读外部真实GTBox测试项目，未复制完整项目JSON或游戏二进制进仓库；未碰H数据/原件，未commit/push/Release/签名，未联网上传，未复制商业/GPL。

## 0. 结论先行

| 目标 | 状态 | 实证摘要 |
|---|---|---|
| ① **真实GTBox项目JSON→最小map工具** | **通过，4项自检OK** | 新增 [project_to_map.py](../../experimental/godot_bridge/project_to_map.py)：读真实项目`Segments[].Original/Translated`，按GTBox `RuntimeDictionary.Normalize`（NFKC+空白折叠+trim）生成键，跳过空白/原文等值/规范化不保真，wire校验长度/换行控制符/`=>`/`#`/目标边缘ASCII空白，重复同译文去重、异译文冲突整键fail-closed，上限8；`--capture`按真实观察命中频次选条目，原子写UTF-8无BOM LF；输出JSON统计。 |
| ① **真实项目统计** | **通过** | 真实只读项目`new-godot-i18n-verify\data-mobhent\projects\7449be18caf38a476dc32d941cef4405.project.json`（Mobhent-0.2.4, EngineId godot, GameTitle等，2,853,781 B，SHA-256 `C5B2A43A…02A4`）：**项目8849条→语义有效译文8693→wire候选唯一键6890**；规范化改动180、原文>127B476、目标边缘ASCII空白543、重复同译文364键/646额外条、冲突0；observed-ranked只选**1条** `SYSTEM=>【中】汉化测试文本：SYSTEM`（45B）。 |
| ② **真实样本+controller验证** | **通过（Mobhent4.7.2，最终二进制未改）** | 真实UI通过Continue→点击→Skip教程后PrintWindow截图：基线底栏 `SYSTEM` OCR0.85→用项目生成map后同位置 `【中】汉化测试.` OCR0.85（4×裁剪读`【中】汉化测试`0.81，长译文被Label控件宽度截断）；长会话126捕获/103非空/22唯一→**applied1/1**（映射SYSTEM原文，按映射后完整中文回执），drop0/bad0/unconsumed0、clean卸载存活。默认盲选项目前8条真实控制实验：58捕获/39非空/18唯一→**applied0**，证不能直接盲装整项目前8。 |
| ③ **最小产品接线设计与安全边界** | **完成文档设计，不改产品** | 默认关闭实验开关；仅EngineId=godot且verify_bucket四精确桶之一；隔离run-copy；基线观察→生成小map→新controller注入→监控health/stop；不支持/失败回退普通GTBox或不启用native桥；不自动上传/不默认开启。详见§5与README。 |
| 未做/限制 | 如实列明 | 仅一个真实项目+一个真实桶实测；无真实Provider/真实H数据/人类译文项目；只Label精确单行；整项目6890可用但桥容量8；默认first8零命中；OCR为局部/被截断；未做长稳/产品csproj/默认路径。 |

**一句话**：M10把“真实GTBox项目”接到native桥映射上，并实测证明：整项目不能盲装（前8零命中），**用真实基线捕获排序后可把项目条目变为有效map并在真实UI看到中文回填**；同时暴露命中率低（本样本约1%非空调用/约4.5%唯一文本）和容量8是产品化主瓶颈，如实给出接线与回退边界。

---

## 1. 真实项目、schema与工具

### 1.1 只读真实项目

- 文件：`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-i18n-verify\data-mobhent\projects\7449be18caf38a476dc32d941cef4405.project.json`；Mobhent-0.2.4，`EngineId=godot`，SourceLang ja/TargetLang zh-CN，Revision1，2,853,781 B，SHA-256 `C5B2A43A88CA93A189C550CD122F2C86D408B09089EDEB89603CEA51D9FD02A4`。
- 只读解析；完整JSON只在外部，不复制进仓库。项目译文是既有外部测试项目的合成测试译文（前缀`【中】汉化测试文本：`），不是H真实数据/真实Provider结果。归档只含聚合统计、选中条目、生成的1条map与first8对照map。
- Schema来源：[Models.cs](../../src/GTBox.Core/Models.cs) `Segment.Original/Translated/Excluded/Failed/File/Locator`、`TranslationProject.Segments`；键规范化来源：[RuntimeDictionary.cs](../../src/GTBox.Core/Runtime/RuntimeDictionary.cs) `Normalize` = NFKC+空白折叠单空格+trim；`FromSegments`只收非空白Original/Translated、原文Trim != 译文Trim，键相同`TryAdd`先到先得。

### 1.2 生成规则（规范/转义/换行/冲突/统计）

新增工具 [project_to_map.py](../../experimental/godot_bridge/project_to_map.py)（SHA-256 `8EF8C8F3…6B8E0`），标准库仅`json/unicodedata/pathlib/argparse`：

1. **键规范化与GTBox一致**：`unicodedata.normalize("NFKC", Original)`，Unicode空白折叠为单空格+trim（`normalize_key`）。跳过Original/Translated空白或Trim后完全相等的条目（与原RuntimeDictionary一致）。`Excluded`/`Failed`计数，但沿用RuntimeDictionary当前行为：只要译文非空仍可进入候选（本真实项目156 Excluded对应空译文，最终无Excluded有译文条目；合成单测覆盖Excluded空译文）。
2. **native精确匹配差异边界**：GTBox注入会先规范化输入；native桥当前直接对raw `Label::set_text` UTF-8精确比较，**不规范化输入**。因此生成器只接受`normalized_key == Original`逐字节相同（真实样本180条规范化后变化/折叠的原文跳过并计`normalization_not_wire_exact`）。否则生成键看似有译文但raw永远不命中，会虚报可行；不冒充已实现native规范化。
3. **译文保留原字符**（不做NFKC/trim改写），仅做wire安全检查；`[b]…[/b]`等方括号视为普通Label字面量原样输出、不解析不剥离（真实项目78条Original含方括号，仅统计不跳过）。
4. **拒绝无法无歧义表示的条目并计原因**（不是偷偷转义成不同文本）：
   - UTF-8原文>127B（`GTBOX_MAP_FROM_MAX=128`含NUL）→`from_too_long`；译文>255B（`MAX_TO=256`含NUL）→`to_too_long`；真实项目from_too_long **476**、to_too_long0。
   - 含CR/LF/控制字符（含内部newline/tab/NUL等）→`control_char_or_newline`；本项目此类最终没有进入wire候选计数（空译文/from过长等先被分类；真实最终skip计数不含该项）。单测覆盖译文换行、原文换行规范化变化、尾部tab。
   - 原文/译文含`=>`→`contains_arrow_delimiter`；原文以`#`开头→`from_starts_with_hash`。因为parser按行/trim/#/首个`=>`读取，没有可靠转义语法；不生成歧义行。真实项目此类最终skip计数0（如有先被其他原因过滤）。
   - 译文首/尾ASCII空格或tab（injector `trim_ascii`会剥除，导致注入文本与项目译文不一致）→`to_edge_ascii_whitespace`；真实项目 **543**。
   - 原文字节长度/换行/空白规范化问题不写`\n`或`=>`来代替原文；明确跳过并统计，后续若需要应扩DLL/injector格式。
5. **重复/冲突**：按规范化键（本工具只保留raw==norm键）分组；同键相同译文多次出现→仅保留首次，`duplicate_keys_same_translation=364`、`duplicate_occurrences_same_translation=646`额外重复条；同键不同译文→整键fail-closed跳过，计`conflicting_translation_keys/segments`。真实项目冲突0；自检构造冲突两译文确认两条都不输出。注：GTBox RuntimeDictionary当前是TryAdd先到先得，本工具在冲突上更保守，避免任意顺序决定译文。
6. **容量与选择**：硬上限8条（与共享内存`GTBOX_MAP_MAX`一致），最多每行1条、UTF-8无BOM、LF换行、无注释/空行/额外转义。
   - 无`--capture`：按项目顺序取前8个wire候选，确定但盲选；报告`omitted_due_to_8_entry_bridge_cap`。
   - `--capture baseline.jsonl`：只统计`event=="text_captured"`的非空`text`（raw原文），与wire候选key做**精确raw比较**；按出现次数降序、项目顺序tie-break，仅选观察到的键（最多8），不拿未观察条目凑数。报告观察非空事件数/唯一数、命中项目唯一键数/观察命中事件数、选中键覆盖事件数与比例、容量截断数。坏JSON行忽略、text_applied不计入。
   - 输出先写`<out>.tmp`再`os.replace`原子替换，运行中map-file watcher不会读半文件；`--report`写聚合JSON。CLI成功0、输入/IO/JSON错误2并stderr。
7. **自检** [test_project_to_map.py](../../experimental/godot_bridge/test_project_to_map.py)（SHA `2A0EB747…BC89AF`）：4 tests覆盖有效/空白/等值、规范化变化、原文/译文超长、控制符/换行、`=>`、`#`、边缘空白、相同重复去重、冲突排除、富文本保留、正好8条截断、capture频次排序/只选observed、CLI无BOM/LF/错误返回、坏schema。全仓库本轮`unittest test_project_to_map test_controller`：**14 tests OK**。

### 1.3 真实项目统计（工具报告原值）

来源：[mobhent-observed.report.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/maps/mobhent-observed.report.json) / [mobhent-first8.report.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/maps/mobhent-first8.report.json)：

| 统计 | 值 | 说明 |
|---|---:|---|
| project_segments | **8849** | 项目全部条目 |
| excluded_segments / failed_segments | 156 / 0 | 原项目标记 |
| semantic_valid_segments | **8693** | 原文、译文非空且去边不完全相等 |
| empty_translation | 156 | 同Excluded空译文；无其他无效原文/等值 |
| normalization_changed_originals | 180 | NFKC/空白规范化后≠raw，native精确键不保真→跳过 |
| original_with_square_brackets | 78 | 含[]的原文，按普通字面量保留不剥离（仅统计） |
| duplicate_keys_same_translation | 364 | 同键同译文重复组 |
| duplicate_occurrences_same_translation | 646 | 重复额外出现条数 |
| conflicting_translation_keys / segments | **0 / 0** | 真实项目无冲突 |
| skipped from_too_long（occurrences） | 476 | 原文UTF-8>127B |
| skipped to_edge_ascii_whitespace（occurrences） | 543 | 译文首尾空格/tab会被injector trim改义 |
| skipped to_too_long / control / arrow / hash | 0 | 无最终落入这些wire拒绝（部分可能已被前面原因分类） |
| eligible_unique_keys | **6890** | 项目内可用于native精确wire的唯一条目；仍远大于8 |
| map_entries（observed baseline） | **1** | `SYSTEM`→`【中】汉化测试文本：SYSTEM`，first_segment_index6300，pck\|data/hack_words.json locator6300，项目出现1次 |
| map_entries（默认first8） | **8** | 按项目顺序前8个wire键；`omitted_due_to_8_entry_bridge_cap=6882` |

注：skip_reason_counts按出现次数计；重复组/规范化/长度/空白可先互相重叠后归到首个分类，不将各行简单相加当作8849分解。observed模式`omitted_due_to_8_entry_bridge_cap=0`因只有1个observed匹配；first8模式6882=6890-8。

## 2. 生成的map字节与基线一致性

- `mobhent-observed.map`：45字节，SHA-256 `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`；原字节：
```text
53 59 53 54 45 4D 3D 3E E3 80 90 E4 B8 AD E3 80 91 E6 B1 89 E5 8C 96 E6 B5 8B E8 AF 95 E6 96 87 E6 9C AC EF BC 9A 53 59 53 54 45 4D 0A
```
即 `SYSTEM=>【中】汉化测试文本：SYSTEM\n`，UTF-8无BOM、单行LF、`=>`唯一分隔、无转义/注释。
- 工具先用M7真实Mobhent基线捕获生成此map；再用M10真实无映射UI基线`m10-mobhent-baseline-ui/capture.jsonl`重新生成`mobhent-observed-m10capture.map`，SHA-256同为`1A8648…075BC`（identical），证明选择不依赖偶然时钟次数。M10基线capture stats：总捕获81、非空事件62、唯一非空18、matched_project_distinct1、matched事件1、selected事件1、selected coverage=1/62=**1.6129%**。
- first8对照map `mobhent-first8.map` SHA `E1BEF658…75DA`，1006字节8行，均为项目开头测试译文（PocketFun、48 MB、A collection of small games…、俄/德等价文本等），不含观察到的SYSTEM/时钟等标签。

## 3. 真实Mobhent+controller验证

样本：隔离`godot-native\m4-mobhent\Mobhent.exe`，SHA-256 `6908C8C7…8CE5`，bucket`godot_4_7_2_mobhent_x64`；最终controller/injector/DLL为M9最终版，**本轮未重编**。均隔离APPDATA/LOCALAPPDATA、不碰原件。所有M10自己的目标/injector已清理；系统仍有并行遗留`Mobhent.exe pid31476`非本次启动，未处理。

### 3.1 无映射真实基线（UI交互后截图）

- 证据[runs/mobhent-baseline-ui](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-baseline-ui)。
- `controller.py`无map启动Mobhent（最终suspended模式）：pid23940，`requested_suspended_injection=true`；真实窗口流程（仅隔离副本）点击Continue→点击锁屏→Skip教程后`PrintWindow`抓目标窗口1616×939。
- 报告：捕获产生=消费**81**、applied0；非空事件**62**、唯一非空**18**；drop0/unconsumed0/bad0/write0；Hook关键路径均值11.20µs/最大45.1µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`。
- 基线窗口[baseline-after-skip.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-baseline-ui/baseline-after-skip.png)；RapidOCR全文见[ocr/mobhent-ui-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/ocr/mobhent-ui-ocr.json)：底栏`SHOPPING`[605,595–612]、**`SYSTEM`[776,595,840,612] score0.85**、`GAMES`、`RELATIONS`等英文原文。

### 3.2 实时继续运行：真实项目observed map回填 + UI中文OCR

- 证据[runs/mobhent-ui](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-ui)。控制器以项目生成`mobhent-observed.map`启动（同一字节hash与M10基线重生成一致），执行相同UI交互路径后PrintWindow抓图。
- 报告pid48228：`requested_suspended_injection=true,hooks_bootstrap_seen_before_resume=true,primary_thread_resumed=true`；`translation_maps_configured=[{from:"SYSTEM",to:"【中】汉化测试文本：SYSTEM"}]`；捕获产生=消费**79**、非空事件**57**、唯一非空21、empty22；applied产生=消费**1**（seq18,map_index0,`text="【中】汉化测试文本：SYSTEM"`）；drop0/unconsumed0/bad0/write0；QPC均值19.03µs/最大70.3µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，controller退出0/无残留。
- 映射窗口[after-skip.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-ui/after-skip.png)，RapidOCR：
  - 全图底栏原SYSTEM位置识别 **`【中】汉化测试.`** box[753,595,865,612] score**0.85**；基线同位置`SYSTEM` box[776,595,840,612] score0.85。基线`SHOPPING`/`GAMES`/`RELATIONS`等同位置仍原样，证明是选定Label文本替换。
  - 4×裁剪底栏[ocr-crops/mapped-bottom-row-4x.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/ocr-crops/mapped-bottom-row-4x.png) OCR **`【中】汉化测试` score0.8078**；基线同裁剪[baseline-bottom-row-4x.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/ocr-crops/baseline-bottom-row-4x.png) OCR `SYSTEM` score0.8193。
  - OCR原图文字有截断：完整译文应`【中】汉化测试文本：SYSTEM`（回执length36 UTF-8）；实际Label宽度只显示前缀并可能被裁掉后续，OCR读`【中】汉化测试.`/裁剪`【中】汉化测试`。这不是整句完整显示，不能宣称完整译文可见。中文前缀+回执足以确认项目译文实际回填到UI；未映射英文标签保留。

### 3.3 较长映射会话：命中率量化

- 证据[runs/mobhent-observed](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-observed)，pid44516，同一observed map，无UI点击（免责声明/主屏动画期间自然运行），总观察较长。
- 报告：捕获产生=消费**126**、非空事件**103**、empty23、唯一非空**22**；applied产生=消费**1**（seq18,map_index0，完整中文`【中】汉化测试文本：SYSTEM`）；drop0/unconsumed0/bad0/write0；QPC均值12.45µs/最大49.4µs；clean卸载存活。
- 捕获中原文`SYSTEM`恰好出现**1**次，map命中并applied1；其他102个非空捕获事件（时钟`08:00`55次、日期27次、菜单/免责声明等动态或项目未覆盖文本）未命中；empty23不参与翻译也不应算miss。

| 命中率口径（较长映射会话） | 数值 |
|---|---:|
| 项目条目总数 | 8849 |
| 项目语义有效译文 | 8693 |
| wire候选唯一键 | 6890 |
| 实际生成map条数 | **1**（占wire候选0.0145%；占语义有效0.0115%；占全项目0.0113%） |
| 捕获事件产生/消费 | 126 / 126 |
| 非空捕获事件（可翻译观察） | 103 |
| 唯一非空原文 | 22 |
| 命中项目键唯一数 | **1 / 22 = 4.545%** |
| 实际applied / 非空捕获事件 | **1 / 103 = 0.971%** |
| applied / 总捕获事件（含23空串，偏保守非翻译分母） | 1 / 126 = 0.794% |
| 应用成功 / 映射命中（可回填） | **1 / 1 = 100%**（观察到的SYSTEM被正确替换；不是全项目覆盖率） |
| dropped_full / bad / write_errors | 0 /0 /0 |

较短UI交互会话（79总/57非空/21唯一，applied1）：applied/非空事件1.754%，命中唯一键1/21=4.762%；基线生成时observed coverage1/62=1.613%。不同会话观察时长/界面阶段导致分母不同，均列明不混用。**结论：本次真实样本项目只覆盖到约1%的非空Label调用/约4.5%的唯一原文，远不足以称“整项目实时汉化”；大量动态时钟、免责声明、普通菜单不在项目wire候选或非Label路径。**

### 3.4 反例：默认按项目顺序前8个真实运行

- 证据[runs/mobhent-first8](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/runs/mobhent-first8)，pid28944，最终controller用`mobhent-first8.map`运行12s。
- 报告：map8条正确加载；捕获产生=消费**58**、非空事件**39**、唯一非空18；**applied0=0**，drop0/unconsumed0/bad0/write0；clean卸载存活。捕获主要仍是时钟/日期/UI原文字，没有项目前8条（PocketFun/48 MB/商店说明等）出现。
- 证明：工具无capture的first8只是确定性fallback；**产品不应把整项目前8条盲装并期待可见命中**，必须选择策略（基线observed、用户选择或未来更大容量/范围）。

## 4. 自检与最终哈希

- `experimental/godot_bridge`: `python -m unittest test_project_to_map test_controller` → **Ran 14 tests OK**（新增4项生成器测试+既有10项controller健壮性测试；输出[unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10/unit-tests.txt)）。自检为合成fixture不依赖外部项目/游戏。
- 工具/文件哈希：
  - `project_to_map.py` `8EF8C8F3DC9E795EAC3EA3D84BE3F0FD7929892537FE9825FB280CE67CF6B8E0`
  - `test_project_to_map.py` `2A0EB747444C648CE6B8290139DEAC580B1A374BCEEA996C8D850298B8BC89AF`
  - 真实只读项目JSON `C5B2A43A88CA93A189C550CD122F2C86D408B09089EDEB89603CEA51D9FD02A4`
  - 生成 observed map `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`
  - first8 map `E1BEF6582D756CD7351A73A82D97C2C1374F07EF5C6745E30397F2779A1C75DA`
- 最终二进制未改/未重编（同M9最终实际版本）：
  - DLL `6C47D3DF92F744425148EF439264F840557FC784AF968262E0CB9D6ADD776393`（27,648B）
  - injector `3CB2BB939D93036A82B1DA7B4D92F02A2FF2C3A4DECB701FF5B50B5C222646AC`（421,376B）

## 5. 最小产品接线设计与安全边界（只设计，不改主产品csproj/启动流程）

### 5.1 建议调用流程（未来显式实验接点）

```python
# 均为宿主/实验工具侧，本轮不写入 GTBox.App；默认 FeatureFlag=false。
if not experimental_godot_native_enabled or project.EngineId != "godot":
    return fallback_existing_path()                 # 不启动native桥
# 1) 仅隔离run-copy（非原件路径/非H真实进程）；首次由controller验证exe已知四桶。
baseline = GodotBridgeController(run_copy_exe, map_file=None, state_dir=fresh_baseline_dir, game_args=window_args)
h = baseline.start()                                # verify_bucket失败/BridgeError => 禁用native桥回退
# 用户正常进入目标界面；宿主可读取baseline.capture中的text_captured；退出/关闭时：
baseline.stop(timeout_s=20)                          # 失败不谎报clean
# 2) 由真实GTBox项目只读生成小map（不写回项目）
subprocess.run([python, "project_to_map.py", "--project", project_json, "--capture", baseline.capture,
                "--out", session_map, "--report", map_stats_json], check=True)
# 若stats["map_entries"]==0：可回退普通路径/只观测不声称翻译；不要造空译文或盲塞前8。
# 3) 新实例/新空state_dir注入映射；Justan桶自动early，其他三桶suspended由controller校验后决定。
live = GodotBridgeController(run_copy_exe, map_file=session_map, state_dir=fresh_live_dir, game_args=window_args)
health = live.start()                               # running/degraded/failed按controller语义
# 监控health + 保持用户可随时关闭；游戏退出/停用：
report = live.stop(timeout_s=20)                    # 超时保留injector可重试；异常如实上报。
```

- **产品空壳/默认关闭**：本轮不新增主代码；未来仅在显式实验开关/用户同意下，由宿主管理两次controller会话（基线/回填）与隔离目录，不改变默认启动/回退。不能把实验工具当已集成功能。
- **四精确桶**：controller `verify_bucket.py`已四桶fail-closed（4.6.0 pone/4.7.2 Mobhent/4.4.1 GoingFlat/4.7.0 JustanNPC）；外部copy hash、大小、入口字节不符或未知→不注入。Justan外置pck不纳入verify，接入时需同时验证/复制原始相邻pck哈希（本报告记录pck身份但工具未校验pck）。
- **Justan early**：controller仅该桶自动`--early-inject`；不改变其他桶suspended保证，也不能强制Justan挂起硬改。Early模式有极早调用漏钩风险（M9本次100捕获完整但未长稳），产品应降级观测/如实health。
- **失败回退**：工具无有效map/项目无有效译文/全冲突→不启用映射或回退普通GTBox；controller未知桶/BridgeError/hooks_skipped/目标早退→不把状态当running，关闭回填并走现有非native路径/提示用户。`stop()`超时可重试；目标早退/强杀injector按M8风险需终止/重建目标。不得自动改原件、强杀他人进程或对未知版本套RVA。
- **安全/隐私**：只读本地项目与隔离副本；不访问真实H数据/不联网/不上传项目、译文、截图/OCR；map/报告/证据只写本次实验目录。项目JSON可能含用户译文，生成的map是本地临时派生物，产品侧应有清晰缓存/删除策略；测试译文前缀只存在外部项目，本报告只摘录选中测试条目。
- **覆盖诚实**：当前仅Label::set_text精确raw单行；RichText/Font/自绘/Logo未支持；长度限制导致跳过；目标过长会被控件宽度截断（M10 SYSTEM即例）；产品UI应展示统计/0命中，不宣称全量翻译。需要进一步升容量（>8）、native规范化/编码、更多控件类型才能提升覆盖率。

## 6. 未完成/风险/下一步

1. 只验证一个真实项目（Mobhent测试项目）和一个真实桶Mobhent；pone/GoingFlat/Justan未重跑本项目工具映射（Justan无对应真实项目文件）。工具自检覆盖边界但不等于真实多项目泛化；未用人类真实译文/大语种混合项目长稳。
2. 覆盖率低：项目语义有效8693但native onlyLabel+wire限制后eligible6890仍远>8；observed仅1匹配，实测约1%非空调用/4.5%唯一文本。默认first8零命中。大量动态时钟/免责声明等未被项目覆盖或非Label。需产品层选择策略/扩表/扩展路径，本轮不夸成绩效。
3. 生成器保守跳过规范化可命中但raw不等价180条、目标边缘空白543、from过长476等；GTBox本身规范化注入可能能覆盖更多，本native桥尚未集成规范化。未来若要扩展必须设计和测试native键规范化，不能只删校验。
4. UI OCR仅验证SYSTEM替换的前缀，完整译文被Label宽度截断；OCR对竖线/装饰字体有噪声。仅一张基线/映射帧，无逐像素/人工视觉审核（当前模型不支持图像输入）；回执完整文本`【中】汉化测试文本：SYSTEM`与OCR前缀一致。
5. 未做自动基线阶段的功能代码/产品服务；最小接线是设计伪代码与已有工具串联能力。未验证生成map运行中热重载更新（M8机制支持但本轮只启动加载）；未做本项目多轮稳定性。
6. 下一步：在真实GTBox opt-in实验接点验证两阶段流程；扩共享表容量/规范化/标签路径或采用引擎级资源方式；为项目选择策略增加用户可见统计；其他三桶用真实对应项目复测。

## 7. 证据索引（`tools/compat-godot-native/evidence/m10/`）

| 路径 | 内容 |
|---|---|
| `maps/mobhent-observed.map`、`maps/mobhent-observed.report.json` | 从真实项目+真实捕获生成的1条map/完整聚合统计；M10基线重生成map同hash |
| `maps/mobhent-observed-m10capture.*` | 用M10无映射UI基线再生成，map hash与observed相同，覆盖率1/62 |
| `maps/mobhent-first8.map`、`.report.json` | 无capture项目顺序前8条1006B对照map/统计（omitted6882） |
| `runs/mobhent-baseline-ui/` | 真实无map基线：81捕获/62非空/18唯一/applied0/clean；`baseline-after-skip.png`基线UI截图（SYSTEM） |
| `runs/mobhent-ui/` | 真实项目map运行+UI Continue/tap/Skip：79捕获/57非空/21唯一/applied1/clean；`after-skip.png`映射UI截图（SYSTEM→中文前缀） |
| `runs/mobhent-observed/` | 较长项目map运行：126捕获/103非空/22唯一/applied1/clean；完整回执/capture/报告 | 
| `runs/mobhent-first8/` | 默认first8真实运行：58捕获/39非空/18唯一/applied0/clean |
| `ocr/mobhent-ui-ocr.json`、`ocr-crops/` | RapidOCR基线/映射整图JSON及4×底栏裁剪图（SYSTEM0.819→【中】汉化测试0.808） |
| `unit-tests.txt` | 生成器4项+controller10项共14 tests OK |

> 回执：本轮已重新加载并遵循`ponytail`，只写一个最小生成工具/自检和文档；没有把完整项目/外部样本收进仓库，没有把1条命中率夸为全项目支持。
