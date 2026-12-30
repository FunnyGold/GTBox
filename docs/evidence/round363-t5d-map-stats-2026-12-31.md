# Round268 证据：T5-D 验证 `GodotNativeMap` stats 已输出跳过类别/覆盖率（只读，不启动游戏）

日期：2026-12-31 07:0x；轮次：Round268；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r363-t5d-map-stats`（只读读取历史 stats；无新运行）。

## 1. 验证对象
Round267 提出的下一步是“在 GodotNativeMap stats 中输出 normalization_not_wire_exact/from_too_long 计数与样例”。只读检查历史 `*.stats.json` 发现该统计**已经存在**：
- `skipped_reason_counts`：按原因计数；
- `normalization_changed_originals`、`project_segments`、`semantic_valid_segments`、`eligible_unique_keys`、`map_entries`、`omitted_due_to_bridge_cap`；
- `capture.distinct_nonempty_captured_texts`、`capture.matched_project_distinct_keys`、`capture.selected_unique_event_coverage`、`capture.selected_keys_observed_events`。
无需新增代码。

## 2. 历史 stats 数值（只读汇总）
| 桶/来源 | project_segments | semantic_valid | eligible_unique | map_entries | normalization_not_wire_exact | from_too_long | to_edge_ascii_whitespace | excluded | capture distinct | matched project | selected coverage |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Justan（r354/r295） | 975 | 975 | 636 | 14 | **188** | **11** | 36 | 0 | 35 | 14 | 0.2979 |
| GoingFlat（r296 reuse stats） | 23,451 | 21,924 | 20,103 | 7 | **19** | **160** | 1,522 | 1,527 | 9 | 7 | 0.7778 |
| Mobhent（r296 launch stats） | 8,849 | 8,693 | 6,890 | 1 | **180** | **476** | 543 | 156 | 22 | 1 | 0.0357 |

- `omitted_due_to_bridge_cap` 三桶均 0（当前 capture 选择均未超 64 槽上限；不代表 whole-project 条目数）。
- 说明：r296 的 GoingFlat/Mobhent stats 是历史测试 map（7 条/1 条），其 map_entries 与 coverage 不代表全量覆盖；Justan r354 为自动 baseline 选择 14 条，selected coverage 0.2979。
- 统计直接量化了 raw-exact 透明未覆盖的规模：规范化不等原文、>127B 与译文边缘空白等原因均有真实计数（Justan 188/11/36；GoingFlat 19/160/1522；Mobhent 180/476/543）。这些条目被 map 生成明确跳过而非误译。

## 3. 结论与下一步
- T5-D 的“跳过计数”能力已由现有 `GodotNativeMap.Generate` stats 提供，无需新增报表字段；后续 T5-D 重点转为：
  1. 针对 `normalization_not_wire_exact`：决定是否在 bridge 匹配前做受控规范化（或保持 raw-exact 并在 UI 明示未覆盖），任何改变须新增精确测试与回归；
  2. 针对 `from_too_long`（Justan11/GoingFlat160/Mobhent476）：评估拆分/分段或明确不支持清单；
  3. 针对 `to_edge_ascii_whitespace`（译文首尾空白被拒）：评估是否属于合法译文需求（否则在项目编辑端提示修正）。
- 未启动游戏/未注入/未触碰 APPDATA；无代码改动；未升版；未 push（下一节点 Round275，记录提交领先4）。

## 4. 边界
- 历史 stats 来自不同测试 map/时点；Justan 使用 r354 自动 baseline，pn？不涉及 pone；未重新生成新 stats，仅只读验证字段存在与历史数值；未评估真实项目全量词条规模。
