# Round281 证据：H 1.89.0 T5-C 注入主线回归（四桶 check + Justan 4.7.0 native 注入 applied 14/14）

日期：2026-12-31 09:0x；轮次：Round281；产品/H **1.89.0**（产品源码 `c03f0199eaa58449cb28db57c9a04e1ca54af30d`；H `1.89.0+c03f0199…`）；**注入主线 T5-C 回归**（非作弊 UI 验收；本轮无 GTBox UI 按钮点击/无状态修改验收，仅原生桥注入+测试 map 回填）；审计 `r376-t5c-regress-1.89.0`。

## 1. H 1.89.0 四桶只读 check
- `H:\Game\Other\GTBox\gtbox-cli.exe godotnative --check --game <样本>`：
  - Justan `JustanNPC_0.2.exe`（4.7.0，early）exit0；
  - pone `pone.exe`（4.6.0，suspended 计划）exit0；
  - Mobhent `Mobhent.exe`（4.7.2，suspended 计划）exit0；
  - GoingFlat `GoingFlat.exe`（4.4.1，suspended 计划）exit0。
- 输出见 `check-1.txt`–`check-4.txt`；未注入/未启动/未修改样本。

## 2. H 1.89.0 godotnative --run（Justan 4.7.0 隔离副本）
- 样本：`JustanNPC_0.2.exe` 109,387,776B SHA `5AD34BCF…0D723` + `JustanNPC_0.2.pck` 89,233,092B SHA `37247EB0…9C1C3` 复制到 `work\game`；原样本哈希前后一致。
- 实验二进制（Round253 固定时间戳正式 out，G/E 哈希一致）：`gtbox_inject64.exe` 421,888B `E98D542AB82F511C9184C1A3366EE6DEBBB0D885B546211826A9CFD7C91F99AD`；`gtbox_godot_bridge.dll` 27,648B `8BBDF214460DB41CA335F8ACA00FD421BF46058179B1AD8D0FA45BB5B717954D`。**实验二进制不嵌入/不下载**，显式路径传入。
- map：`r327-t5c-validmap-regression\justan-valid.map` 1,441B（14 条 LF，复制为 `justan-valid.map`）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\JustanNPC_0.2.exe --injector <G experimental out injector> --dll <G experimental out dll> --map-file justan-valid.map --state-dir work\state --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-30000 --game-args "--windowed --resolution 1024x576"`（APPDATA/LOCALAPPDATA 重定向审计目录）。
- 输出/结果（`run-justan.out.txt`，stderr 0 字节）：
  - **exit0**；“已启动 injector pid=27248（godot_4_7_0_justan_x64，early-inject）”；“state=running bucket=godot_4_7_0_justan_x64 pid=22364 hooks_installed=True target_alive=True”；“injector 已退出 rc=0”；
  - 卸载校验：`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；
  - `injection.json`：`target_pid=22364`、`module_base=0x7FFBA46B0000`、`ring_produced_captured=100`、`ring_consumed_captured=100`、**`ring_produced_applied=14`、`ring_consumed_applied=14`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_generation=0`、`translation_maps_configured` 14 条、`alive_after_observe=true`、三卸载字段 true；
  - `capture.jsonl`：事件 `text_captured` 100、`text_applied` 14；hook 计数 `Label::set_text` 114；测试译文为 `【中】汉化测试文本：…` 前缀（非正式译文）；
  - 残留：`JustanNPC_0.2`/`gtbox_inject64`/`gtbox-cli`/`GTBox` 均 none；work/appdata/gtbox-data 已清理，保留 `state-artifacts/` 与 `manifest-sha256.txt`（16 文件）。
- 真数据：APPDATA/LOCALAPPDATA 重定向，真实 `%APPDATA%\Godot` 最新写入仍 2026/12/30 17:55，未触碰。

## 3. 结论与边界
- **1.89.0 的 G7 改动未回归 T5-C 注入主线**：H 1.89.0 四桶只读 check exit0；Justan 4.7.0 原生注入 early-inject 正常安装钩子、捕获 100/100、测试 map 回填 14/14、安全卸载三字段 true、无残留。
- 边界：仅 Justan 单桶一次短时 12s 观察；未重测 pone/Mobhent/GoingFlat 真机注入、热更新坏表/强杀/超时/长稳；非作弊 UI 验收（操作入口/按钮/状态读回不适用），未做 GTBox UI 点击或游戏状态修改；测试译文非正式；实验二进制不嵌入/不下载；未 push（记录提交后本地领先9，下一节点 Round285）。
