# GTBox 1.88.95 发布说明（Round147，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T5-C）**：Godot 原生桥 **C# `project→map`** 进入产品 CLI——新增 `godotnative --map --project <TranslationProject JSON> --out <file.map> [--capture <capture.jsonl>] [--report <stats.json>]`，离线只读，语义对齐 `experimental/godot_bridge/project_to_map.py`：Excluded/Failed 在任何分组前剔除（残留旧译文不入 map、不制造冲突）；NFKC+空白折叠+trim 规范化，只输出与规范化键**逐字节相同**的 raw 原文；同键多译文冲突整体剔除；桥线缆限制 64 条、from ≤127 UTF-8 字节、to ≤255 UTF-8 字节、禁止控制符/换行/`=>`/`#` 开头/译文首尾空格或 Tab；可选 `--capture` 只统计 `event=="text_captured"` 的非空 raw 文本，按频次降序+项目顺序 tie-break 只选观察到的键（≤64）；输出 map 严格 UTF-8 无 BOM/LF、`from=>to` 每行一条，报告 JSON 与 Python 版同 schema（`tool` 字段标明 C# 实现）；原子写入（`.tmp`→替换）。
产品提交：`8d25de03a0b5327f618ab537506038d88f44e9c7`（1.88.95）；H 安装 `1.88.95+8d25de03a0b5327f618ab537506038d88f44e9c7`。
上次 GitHub 推送：Round145（`ac791ef5`）；下次推送节点：Round155。

## 变更（1.88.95）
- 新增 `src/GTBox.Core/Engines/GodotNativeMap.cs`：
  - `GodotNativeMapResult`（MapText/StatsJson/MapEntries/EligibleUniqueKeys/OmittedDueToBridgeCap/SelectionMode）。
  - 常量 `MaxEntries=64`、`MaxFromBytes=127`、`MaxToBytes=255`（对应 `shm_ring.h` 的 `GTBOX_MAP_MAX`/`FROM_MAX-1`/`TO_MAX-1`）。
  - `NormalizeKey`：NFKC + 折叠空白 + trim（空白判定对齐 Python `str.isspace`，含 U+001C–U+001F 额外处理）。
  - `WireProblem`：与 Python 相同顺序的线缆拒绝原因（from_too_long/to_too_long/control_char_or_newline/contains_arrow_delimiter/from_starts_with_hash/to_edge_ascii_whitespace）。
  - `Generate(projectPath, capturePath?)`：严格 UTF-8（非法字节 fail-closed，自动剥 BOM）；要求根对象 + `Segments` 数组；逐段筛选/计数（`project_segments/excluded_segments/failed_segments/semantic_valid_segments/normalization_changed_originals/original_with_square_brackets/duplicate_*/conflicting_*/eligible_unique_keys/map_entries/omitted_due_to_bridge_cap/skipped_reason_counts/capture/selected/wire_limits`）；`Excluded`/`Failed` 仅 JSON true 生效，优先于空白/等值/规范化检查；capture 坏行忽略、非对象行忽略、空文本不计；项目顺序或 observed 频次排序截断 64。
  - `Write(projectPath, outPath, capturePath?, reportPath?)`：创建父目录、`.tmp` 后替换写 map 与 stats（UTF-8 no BOM、LF）；失败抛出由 CLI 转 exit2。
- `GodotNativeCommand.cs`：解析 `--map` 分支与用法（缺 `--project/--out` 返回 1；成功后打印 `OK map_entries=… eligible_unique_keys=… omitted_due_to_bridge_cap=… selection_mode=…`、`map=… report=…`；读取/JSON/schema/UTF-8 错误返回 2；无注入/不启动游戏）。
- 版本六文件 1.88.95；Debug **1797/1797**、H **1796/1796**（新增 5 条 `project→map` 自测断言）。

## 验证摘要（详见 `docs/evidence/round291-t5c-godotnative-map-2026-12-30.md`）
- 自测：过滤/冲突/规范化/线缆限制夹具与 Python 一致；64 槽 + 127B/255B 边界 + 溢出截断；capture 频次排序/坏行容忍；Excluded/Failed 优先排除；无效 schema/缺失文件 fail-closed/UTF-8 no BOM/LF/规范化断言。
- 差分：Debug CLI 12 组、H 1.88.95 CLI 8 组真实/合成项目（Mobhent、Justan、Going Flat、pone 的 capture 与无 capture，M13 满 64 槽合成）——**map 字节全等、stats（除 `tool`）逐字段相等**；Mobhent M10 baseline map 45B SHA `1a864879…`、Justan M9 baseline 1,441B `781b1e88…`、Going Flat M7 510B `94b0cbcf…`、pone M9 0 条（真实观察无项目匹配）、无 capture 各 64 条（Mobhent 7,912B / Justan 6,783B / Going Flat 5,349B / pone 8,008B）。
- fail-closed：无参 exit1；缺项目文件 exit2；`{"Segments":3}` exit2；非法 UTF-8 项目 exit2 `project is not valid UTF-8`。
- 门禁：Debug **1797/1797**、H **1796/1796**；CLI bridge PID 9136 `echo:h-r147` exit0 328ms；三游戏清单 same。

## 边界
- `--map` 只读离线生成，不启动游戏/不注入/不改 exe/pck/存档；不替换默认 `godotscript`。
- 尚未把 map 生成自动接入 `godotnative --run`（仍由调用方显式 `--map-file`）；无 C# 两阶段编排（baseline observe→生成 map→再起游戏应用，对应实验 `run_project.py`）；未在 C# 控制面逐个真机 Mobhent/GoingFlat/Justan（early）；未验证 `--map-file` 实机 applied>0 与热更新；实验二进制仍不嵌入/不自动下载；T5-B 六项产品化门槛仍适用。
