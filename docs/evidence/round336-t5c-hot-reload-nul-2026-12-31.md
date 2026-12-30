# Round241 证据：H 1.88.99 热更新 NUL 变体——被接受并截断为 `A=>C`（启动前预检无法覆盖运行中热更新）

日期：2026-12-31 05:2x–05:3x；轮次：Round241；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r336-t5c-hot-reload-nul`。

## 1. 测试设置
- 样本：Justan `JustanNPC_0.2.exe`+`.pck` 隔离副本（`work/game`，原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；合法 14 条初始 map（`initial.map`）；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B）。
- 命令：`gtbox-cli.exe godotnative --run --game <work副本exe> --injector <G 实验gtbox_inject64.exe> --dll <G 实验gtbox_godot_bridge.dll> --map-file <work/live.map> --state-dir <work/state> --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000`。
- 观察窗口第 6 秒把 `live.map` 原子替换为 `variant-nul.map`：原始字节 `A\x00B=>C\n`。

## 2. 实测结果（`run-nul.out.txt`、`state-artifacts/injection.json`）
- **CLI exit0**；injector PID **14148**、目标 PID **22544**、`module_base=0x7FFBAD310000`、`hooks_installed=True`、`state=running`。
- `injector 已退出 rc=0`；`module_unloaded=True alive_after_unload=True unload_worker_clean=True`；`procs=none`。
- `injection.json`：
  - `translation_maps_configured=[{"from":"A","to":"C"}]`（NUL 后内容被截断丢弃）
  - `translation_maps_enabled=true`
  - `map_reload_attempts=1`、**`map_reload_success=1`**、`map_reload_errors=0`、`map_generation=2`
  - `ring_produced_captured=100`、`ring_consumed_captured=100`、`applied=0`
- **结论（缺陷）**：运行中热更新把 `A\x00B=>C` 错误接受并截断为 `A=>C`，reload success=1；不符合 T5-C 计划“NUL 拒绝；不截断错位”。Round232 的 C# 启动前校验只保护 `--run` 启动入口，无法拦截运行中由 native injector 直接读取的 map 热更新。

## 3. 根因（静态）
- native `maybe_reload_maps` 调 `load_map_file(p, rebuilt)`（读入含内嵌 NUL 的 `std::wstring`）→ `encode_maps_utf8(rebuilt, utf8)`。
- `encode_maps_utf8` 用 `narrow_utf8(kv.first.c_str())` / `kv.second.c_str()` 在 NUL 处截断，之后才对截断后的字节检查控制字符/`=>`/重复 key；NUL 被截掉后 `A`/`C` 通过全部检查，热更新写入新表并 `reload_success++`。
- 修复方向：native `load_map_file`/`encode_maps_utf8` 对原始字节/显式长度校验，在任何 `c_str()` 转换前拒绝 NUL 与控制字符（或热更新路径复用 C# 同等校验/禁用 NUL）；需重编实验 injector（并重新声明实验二进制哈希/许可），补充 NUL/TAB/CR 热更新回归。仅改 C# 启动预检不能修复本路径。

## 4. 数据保护
- 运行后 APPDATA 新增 **10** 个文件（无修改/删除；`appdata-after-run.json`）。
- 整体从快照还原后逐文件 size+SHA-256 比对 **121 文件 `userRestoredSame=true`**（`appdata-restored.json`）；原样本哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）。
- 审计保留 `initial.map`、`variant-nul.map`、`run-nul.out.txt`、`state-artifacts/`、`appdata-before/after-run/restored.json`。

## 5. 边界
- 本轮仅实测热更新 NUL 变体（发现缺口）；TAB/孤立 CR/嵌套`=>`等其他坏表作为热更新输入、`hooks_skipped` 仍未测；强杀 A/B/C 已测（r333–r335）。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round245，记录提交领先7）。
