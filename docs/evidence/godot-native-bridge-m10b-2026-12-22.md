# GTBox Godot 原生桥 M10b（P1修复）：project_to_map 跳过 Excluded/Failed 旧译文本报告（2026-12-22）

> 任务 `task-148`（Round15 ponytail-review P1，子智能体 `godot-native-bridge-dev`）。**已重新加载并遵循 `ponytail` skill**：只修 `project_to_map.py` 语义筛选与对应自检，不加选项/抽象/服务；仅写 `experimental/godot_bridge/project_to_map.py`、`test_project_to_map.py`、README、`tools/compat-godot-native/evidence/m10b`、本报告。未改DLL/injector/controller/主产品/版本/csproj，未commit/push/Release/签名，未碰原件/H真实数据/未联网，未复制完整外部项目或样本进仓库。**本报告为M10工具语义的权威更正；M10初版报告保留为历史，其中“Excluded/Failed非空仍可进入候选”的旧行为已被本修复替换。**

## 0. 结论先行

| 项目 | 修复前（ponytail-review P1） | 修复后（M10b） |
|---|---|---|
| `Excluded=True` 且 `Translated` 非空 | 只计flag，旧译文仍进入分组/候选map | **直接跳过**，计 `skipped_reason_counts.excluded`，不进map |
| `Failed=True` 且 `Translated` 非空 | 同样进入候选 | **直接跳过**，计 `skipped_reason_counts.failed` |
| 被排除/失败旧译文与正常条目同原文不同译文 | 误触发整键冲突，正常译文也被整键删除 | 禁用条目在分组前排除，**不触发冲突，正常译文保留** |
| 真实验证 | — | 生成器 **5 tests OK**；全套 **15 tests OK**；真实Mobhent项目重算 observed-ranked仍**1条SYSTEM**，map 45B哈希与修复前**逐字节相同**；first8 map哈希也相同。二进制/controller未改，M10真实Mobhent回执/OCR证据仍对应相同map字节，本轮未重跑游戏。 |

## 1. 根因与最小修复

- 旧代码在循环中仅 `marked_excluded/marked_failed` 统计flag，没有在语义筛选处`continue`；只要Original/Translated非空且不相等就进入`semantic_valid`与`groups[key]`。因此禁用旧译文可能：
  1. 自身成为可输出map条目（若键未被观察/顺序选中也可能进入first8或其他项目observed）；
  2. 与同key正常译文`translations`集合不同→被判定`conflict`→整键排除，连正常译文一起丢失。
- **修复位置**：[project_to_map.py](../../experimental/godot_bridge/project_to_map.py) `generate()` 遍历Segments。类型检查后、空白/等值/规范化/分组之前：
```python
if is_excluded:
    skip["excluded"] += 1
    continue
if is_failed:
    skip["failed"] += 1
    continue
```
`marked_excluded/marked_failed`仍按flag统计所有置真条目（包括两flag都置真者）；skip原因按`excluded`优先，其次`failed`。空/空白Translated的Excluded/Failed条目现在归入`excluded/failed`而不是`empty_translation`，计数更符合“禁用条目”根因。其余规范化/wire/去重/冲突/容量逻辑未改，未增加任何CLI选项或新文件格式。
- 顶部注释更新注明Excluded/Failed disabled even with stale Translated；未新增shortcut（这不是临时绕过，而是语义修复）。

## 2. 新增/调整自检

[test_project_to_map.py](../../experimental/godot_bridge/test_project_to_map.py)：

1. 原有`test_filters_conflicts_normalization_and_cap`中唯一Excluded条目是空译文SkipMe，修复后其跳过原因从`empty_translation`改为`excluded`；断言同步为`excluded=1, empty_translation=2`，其余规范化/wire/冲突/容量断言不变。
2. **新增** `test_excluded_and_failed_skipped_even_with_nonempty_stale_translations`，12条fixture覆盖：
   - 正常`Keep=>保留正常` + `Keep`的`Excluded=True, Translated="禁用旧译文"`：旧译文不输出、不冲突，正常`Keep=>保留正常`保留；
   - 仅Excluded且非空`Disabled=>禁用译文`：不进map；
   - 正常`Keep2=>正常二` + `Keep2`的`Failed=True, Translated="失败旧译文"`：旧失败译不冲突，正常保留；
   - 仅Failed且非空`Broken=>失败旧译文`：不进map；
   - `ExcludedEmpty`/`ExcludedSpaces`/`FailedEmpty`/`FailedSpaces`（空或仅空白译文）：仍按flag跳过，不计`empty_translation`；
   - `BothFlags`同时Excluded+Failed且非空旧译：不输出；两flag总数各+1，skip按excluded优先；
   - 断言输出恰为 `Keep=>保留正常\nKeep2=>正常二\nNormal3=>正常三\n`；`semantic_valid_segments=3, eligible_unique_keys=3, map_entries=3, conflicting_translation_keys/segments=0`；`excluded_segments=5, failed_segments=5`（含BothFlags两处）；`skipped_reason_counts.excluded=5, failed=4`，无`empty_translation`/`conflicting_translation_key`。
3. 该新测试在旧代码上会失败（旧输出包含Disabled/Broken/BothFlags且Keep/Keep2会被冲突整键删除）；修复后全通过。
4. 实际重跑：
   - `python -m unittest -v test_project_to_map` → **Ran 5 tests, OK**。
   - `python -m unittest -v test_project_to_map test_controller` → **Ran 15 tests, OK**（0.385s，生成器5+controller10）。日志归档 [unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10b/unit-tests.txt)。

## 3. 真实Mobhent项目重算与哈希核对

只读外部真实测试项目同M10：`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-i18n-verify\data-mobhent\projects\7449be18caf38a476dc32d941cef4405.project.json`（Mobhent-0.2.4，SHA-256 `C5B2A43A88CA93A189C550CD122F2C86D408B09089EDEB89603CEA51D9FD02A4`，2,853,781B，只读未复制入仓库）。

用修复后工具重跑：
```powershell
python experimental\godot_bridge\project_to_map.py --project <真实Mobhent项目> `
  --capture tools\compat-godot-native\evidence\m10\runs\mobhent-baseline-ui\capture.jsonl `
  --out <m10b>\mobhent-observed.map --report <m10b>\mobhent-observed.report.json
python experimental\godot_bridge\project_to_map.py --project <真实Mobhent项目> `
  --out <m10b>\mobhent-first8.map --report <m10b>\mobhent-first8.report.json
```
修复后报告：[mobhent-observed.report.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10b/maps/mobhent-observed.report.json)、[mobhent-first8.report.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10b/maps/mobhent-first8.report.json)。

### 3.1 统计变化（真实项目）

| 指标 | M10修复前 | **M10b修复后** | 说明 |
|---|---:|---:|---|
| project_segments | 8849 | **8849** | 不变 |
| excluded_segments / failed_segments | 156 / 0 | **156 / 0** | flag总数不变；直接只读核对：156 Excluded的Translated均空；Failed0；无同时flag |
| semantic_valid_segments | 8693 | **8693** | 此真实项目Excluded旧译文全为空，旧代码也在空译文处跳过，因此有效数/候选数不变；P1风险在带残留非空旧译文的项目，由新单测覆盖 |
| skipped `excluded` | 未计（旧归empty_translation） | **156** | 修复后优先计Excluded；真实旧代码不会把这些非空?（此处均空）放进map，但统计更准确 |
| skipped `empty_translation` | 156 | **0**（不出现） | 空译文都是Excluded，先按Excluded跳过 |
| skipped `from_too_long` | 476 | **476** | 不变 |
| skipped `normalization_not_wire_exact` | 180 | **180** | 不变 |
| skipped `to_edge_ascii_whitespace` | 543 | **543** | 不变 |
| duplicate_keys_same_translation / occurrences | 364 / 646 | **364 / 646** | 不变 |
| conflicting_translation_keys / segments | 0 / 0 | **0 / 0** | 真实项目无冲突 |
| eligible_unique_keys | 6890 | **6890** | 不变 |
| observed map_entries | 1 | **1** | `SYSTEM=>【中】汉化测试文本：SYSTEM` |
| first8 map_entries / omitted | 8 / 6882 | **8 / 6882** | 不变 |

**结论**：此真实外部测试项目中P1缺陷未被触发（Excluded156全部空译文、Failed0），所以M10真实统计/命中率/回填结果不变；修复后真实统计仅跳过原因归类更准确。对其它含禁用/失败旧译文的真实项目，修复消除误入map/误冲突删正常译文的P1风险（新合成单测强制覆盖）。

### 3.2 生成map哈希/字节核对

| 文件 | 旧M10哈希 | M10b修复后哈希 | 结果 |
|---|---|---|---|
| `mobhent-observed.map`（45B） | `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC` | **同左** | 逐字节相同（`equal_old=True`，SHA256同） |
| `mobhent-first8.map`（1006B） | `E1BEF6582D756CD7351A73A82D97C2C1374F07EF5C6745E30397F2779A1C75DA` | **同左** | SHA256同 |

观测map内容仍为单行 `SYSTEM=>【中】汉化测试文本：SYSTEM\n`，UTF-8无BOM/LF/45B（[map](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10b/maps/mobhent-observed.map)）。observed capture覆盖仍为1/62=1.6129%，selected `SYSTEM` first_index6300 pck\|data/hack_words.json locator6300。

### 3.3 真实Mobhent运行证据是否仍有效

- 本轮**未重跑**Mobhent真实游戏/controller；原因：仅生成器语义改动，DLL/injector/controller/out二进制未改（最终哈希与M10相同：DLL `6C47D3DF…6393`，injector `3CB2BB93…46AC`）；修复后重生成observed map与M10真实验证所用map**字节完全相同**。因此M10真实游戏会话（pid44516：126捕获/103非空/22唯一/applied1 SYSTEM/clean；pid48228：UI映射OCR `【中】汉化测试`；基线pid23940；first8反例pid28944 applied0）对同一map字节与同一二进制依然适用，本轮不声称新跑游戏或新OCR。
- M10原始回执/截图证据仍在 [evidence/m10](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10)，未改旧证据；修复后的报告/map/单测新归档 [evidence/m10b](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m10b)：
  - `maps/mobhent-observed.map`, `.report.json`, `.stdout.txt`
  - `maps/mobhent-first8.map`, `.report.json`, `.stdout.txt`
  - `unit-tests.txt`

## 4. 文件哈希与修改边界

| 文件 | 修复后SHA-256/说明 |
|---|---|
| `experimental/godot_bridge/project_to_map.py` | `9205443F2C1360BB3912CA57E8B0CE7EB36F0358AF29B5A2C695EECF36E6F024` |
| `experimental/godot_bridge/test_project_to_map.py` | `4F3429E724FD1B51702546F25D48FA3173D33F9631ECDC1705F9B316D8BE21C0` |
| `evidence/m10b/maps/mobhent-observed.map` | `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`（未变） |
| `evidence/m10b/maps/mobhent-first8.map` | `E1BEF6582D756CD7351A73A82D97C2C1374F07EF5C6745E30397F2779A1C75DA`（未变） |
| DLL | `6C47D3DF92F744425148EF439264F840557FC784AF968262E0CB9D6ADD776393`（未重编，同M10） |
| injector | `3CB2BB939D93036A82B1DA7B4D92F02A2FF2C3A4DECB701FF5B50B5C222646AC`（未重编，同M10） |

只修改工具/自检与README/本报告/m10b证据；controller、verify_bucket、bridge、injector、shm_ring、out二进制、旧m10证据、外部项目/游戏副本均未改；未写产品/版本/原件/H数据，无commit/push。无本次新启动的游戏/injector需清理。

## 5. 边界/未做

1. 真实验证只重算生成报告/map哈希，未再次真实启动Mobhent/OCR；因map字节和二进制相同，M10实跑证据继续代表同一产物，但本轮严格未新跑。
2. 真实合成项目未含非空旧译文的Excluded/Failed，P1 fix的正确性由合成单测保证；仍建议未来用带禁用旧译文/失败残留的真实项目回归。
3. `Excluded`/`Failed`语义现为强制排除，优先于空/空白/等值检查；两者同时置真时skip原因归`excluded`但两flag总计数都计入（已写README/单测）。这是工具自己的失败关闭语义（比RuntimeDictionary当前仅看非空更严格），产品接入时应以本工具报告为准。
4. 其余M10边界不变：仅Label精确单行/容量8/规范化保真限制/命中率约1%非空调用/长译文截断/未接产品/无真实Provider；本次不改任何DLL/controller行为，不宣称扩大覆盖。

> 回执：本轮已重新加载并遵循`ponytail`，最小两处continue+单测/README/证据，无新抽象；P1缺陷在真实项目未触发但已由新单测锁住修复，未新跑游戏的部分已明确说明。
