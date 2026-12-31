# Round317 证据：H1.89.9 `godotnative --map` 真实项目/捕获端到端验证 `skipped_samples`

日期：2026-12-31；轮次：Round317；产品/H **1.89.9**（源码 `c8bba427…`，本轮无代码/版本改动）；T5-D 2.1 跳过可见性真实验证（纯离线 project→map；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r417-t5d-skip-samples-real`。

## 1. 方法
- 用 H1.89.9 CLI：`gtbox-cli.exe godotnative --map --project <真实 project.json> --out <file.map> --capture <历史 capture.jsonl> --report <stats.json>`（离线只读；不改 project/capture/游戏/存档；不启动游戏）。
- 三个真实 Godot 项目（来自历史 run-project 审计）：
  - Justan：`G:\AI\DeepSeek\gtbox-compat-20261221\new-godot-triage\data\justannpc\projects\8a534f8488b733aa674e56742ec73167.project.json` + r295 baseline capture；
  - Mobhent：`G:\...\new-godot-i18n-verify\data-mobhent\projects\7449be18caf38a476dc32d941cef4405.project.json` + r293 capture；
  - GoingFlat：`G:\...\new-godot-triage\data\goingflat\projects\2666dcdd787afe4d8daecfd4b8d80d93.project.json` + r294 capture。

## 2. 结果（三项目 `--map` 均 exit0）
| 项目 | segments | map_entries | eligible | skipped_reason_counts（节选） | skipped_samples |
|---|---:|---:|---:|---|---|
| Justan | 975 | 14 | 636 | from_too_long 11、normalization_not_wire_exact 188、to_edge_ascii_whitespace 36 | 3 类各 3 条；如 from_too_long 原始 `utf8_bytes` 128/203/185（如 `You've renamed some identifier(s)!...`）、normalization `83B` 多行文本、`25B` 多行文本 |
| Mobhent | 8849 | 1 | 6890 | excluded 156、from_too_long 476、normalization_not_wire_exact 180、to_edge_ascii_whitespace 543 | from_too_long 样例原始字节 636/145/197（含俄语长文本）；normalization 246/80/30；to_edge 94/108/92 |
| GoingFlat | 23451 | 7 | 20103 | excluded 1527、from_too_long 160、normalization_not_wire_exact 19、to_edge_ascii_whitespace 1522 | from_too_long 213/194/267；normalization 11/16/24（`Skipping…`、`Incoming call…`、`Waiting for a message…` 等省略号导致非wire-exact）；to_edge 84/59/46 |

- 所有样例每类 ≤3 条、预览≤80字符（`…` 截断）且 `utf8_bytes` 为原始字节数；`skipped_samples` 的 reason 均出现在 `skipped_reason_counts`。
- 说明：`to_edge_ascii_whitespace` 样例展示的是原始 key（非译文）；`excluded` 类未采样（设计仅计数）。map 输出/selected/omitted/capture 统计与1.89.8同（Justan14/Mobhent1/GoingFlat7；omitted0）。
- 意义：真实项目验证确认 `skipped_samples` 能暴露历史静态分析发现的透明缺口（超长>127B、规范化/省略号、多行等），为后续 T5-D 2.1 受控规范化/超长策略提供可直接定位的数据。

## 3. 数据保护/边界
- r417 保留 3 项目 map/stats/out、`summary.json`、manifest（10 文件）；原始 project/capture 与游戏只读未改；无残留；真实 APPDATA 最新写入仍 2026-12-30 17:55。
- 边界：仅离线 map 生成验证；未改 raw-exact 匹配/未实现受控规范化；样例有界非全量；未跑 CLI `--run-project` live 注入（历史路径已由 Round247/258等覆盖）；本轮无产品改动；未push（领先4，下一节点Round325）。
