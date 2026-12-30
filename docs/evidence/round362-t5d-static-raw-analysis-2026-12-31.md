# Round267 证据：T5-D 2.1 四桶历史 capture/map 静态 raw 规范化分析（只读，不启动游戏）

日期：2026-12-31 07:0x；轮次：Round267；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r362-t5d-static-raw-analysis`。

## 1. 方法
- 只读解析四桶历史 `capture.jsonl` 的 `text_captured` 非空文本（去重）与对应 map 键，统计：unique 文本数、map 条数、raw 精确命中、未命中、首尾空白、控制字符(<0x20/0x7F)、U+3000、`GodotNativeMap.NormalizeKey` 改动（Python 等价：NFKC + 根据 `IsPySpace` 把连续空白压成单空格并 trim）、NFKC 改动、UTF-8 >127B/>255B。
- 输入（只读）：Justan `r354.../out/live/capture.jsonl` + `live.map`；pone `r345.../state-artifacts/capture.jsonl` + `pone-valid.map`（仅 A=>B，非真实项目 map）；Mobhent `r346.../state-artifacts/capture.jsonl` + `mobhent-valid.map`；GoingFlat `r347.../state-artifacts/capture.jsonl` + `goingflat-valid.map`。未启动游戏/未注入/未触碰 APPDATA。
- 输出：`r362-t5d-static-raw-analysis/summary.json`。

## 2. 结果
| 桶 | capture 事件 | text_captured | unique 非空文本 | map 条数 | raw 命中 unique | 未命中 unique | 首尾空白 | 控制字符 | U+3000 | NormalizeKey 改动 | NFKC 改动 | >127B | >255B |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Justan | 114 | 47 | 35 | 14 | 14 | 21 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| pone | 182 | 100 | 44 | 1 | 0 | 44 | 0 | 1 | 0 | 1 | 0 | 1 | 0 |
| Mobhent | 64 | 40 | 22 | 1 | 1 | 21 | 0 | 0 | 0 | 0 | 2 | 2 | 0 |
| GoingFlat | 39 | 9 | 9 | 7 | 7 | 2 | 0 | 1 | 0 | 1 | 0 | 0 | 0 |

- Justan：`live.map` 14 条全部命中；21 条未命中为未进入 map 的其它捕获文本（map 是 observed_capture_ranked 选 14 条项目条目）。
- pone：map 为测试占位 `A=>B`，44 条全部未命中（非真实项目 map，仅用于 raw 特征统计）；其中 1 条为含换行的多行文本（143B：`Pregnant: Yes ...` 多行状态），触发控制字符/规范化改动/超 127B。
- Mobhent：1 条 `SYSTEM` 命中；22 unique 中 2 条 >127B（207B 成人内容提示、149B 年龄确认；不含控制字符/规范化改动）。
- GoingFlat：7/9 命中；未命中 2 条（含 `GOING\r\nFLAT`，11B，含 CR/LF 控制字符且 NormalizeKey 改动）。

## 3. 结论（T5-D 输入）
1. 四桶历史捕获中未出现首尾空白/U+3000/NFKC 改动；但存在 **含换行/CRLF 的多行文本（pone、GoingFlat）** 与 **>127B 长文本（pone 1、Mobhent 2）**。
2. 当前 `GodotNativeMap.Generate` 明确对 `NormalizeKey(original) != original` 跳过（`normalization_not_wire_exact`），因此含内部换行/CRLF/多空格的原文不会进入 map；>127B 文本也会因 `from_too_long` 被跳过（需核对项目实际剔除统计）。这些文本是当前 raw-exact map 的**透明未覆盖缺口**——不会错译，但也不会被翻译。
3. Justan 21 条/GoingFlat 2 条未命中主要是仅选择部分 observed 条目/测试 map 未包含，不等同于规范化问题；需在下一阶段结合项目统计区分“未选中/未译/长度或规范化被跳过”。
4. 下一步（T5-D 2.1 后续）：在 `GodotNativeMap` 的 stats 中输出 `normalization_not_wire_exact`/`from_too_long` 计数与样例（只读报表，不改匹配行为）；评估是否在 map 生成端保留“原始 raw 等同”策略，还是引入受控规范化匹配（必须补精确测试与回滚，不得误匹配）；对 >127B 文本考虑拆分/分段或明确不支持清单。

## 4. 边界
- 本轮仅静态分析，不修改产品/不启动游戏；pone map 为占位测试 map，pone 命中率不代表真实项目覆盖；Mobhent/GoingFlat map 为历史 1/7 条测试 map；样本量有限。
- 未升版、未 push（下一节点 Round275，记录提交领先3）。
