# Round297 证据：H 1.89.3 T5-C 多轮热更新——GoingFlat 4.4.1（suspended-inject）合法/坏 map 交替

日期：2026-12-31 12:1x；轮次：Round297；产品/H **1.89.3**（源码 `c520d11feae61e69244e9f3d3d53247dd2e43d12`）；**注入主线 T5-C 回归**（非作弊 UI 验收）；审计 `r392-t5c-goingflat-hotreload-1.89.3`。

## 1. 条件
- GoingFlat 隔离副本 `GoingFlat.exe` 682,295,936B（SHA-256 `6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A`）；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径）：injector `E98D542A…99AD`；DLL `8BBDF214…954D`。
- map 变体：initial 7 条（510B）；valid8（531B，追加 `GTBoxHotA=>测试甲`）；bad_dup（`A=>1\nA=>2\n` 10B）；bad_empty（0B）；valid9（552B，追加 `GTBoxHotA=>测试甲`、`GTBoxHotB=>测试乙`）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\GoingFlat.exe --injector <G out injector> --dll <G out dll> --map-file live.map --state-dir work\state --observe-ms 24000 --ready-timeout-ms 45000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1280x720"`；Python 原子替换 `live.map`。

## 2. 过程踩坑 / 首次失败（保留 `run0-mapvalidation.out.txt`）
- 首次按绝对时间 5/9/13/17s 替换：CLI 启动前需对 682MB GoingFlat.exe 做 SHA-256 校验（>9s），在 CLI 读取 map 文件前 `live.map` 已被替换为 `bad_dup` → C# 启动前校验 **exit2**：`映射文件不可用：duplicate map key：…\live.map`；未建 state、未启动 injector/目标（fail-closed 正常，非热更新路径）。
- 修正测试：等待 `work\state` 目录出现（10.7s，说明 CLI 校验完成并启动 injector）后再按 4/8/12/16s 相对调度替换。

## 3. 正常热更新结果（`run-hotreload.out.txt`，stderr 0 字节）
- `state_dir_ready_at=10.7s`；替换：14.7s valid8、18.7s bad_dup、22.7s bad_empty、26.7s valid9；exit0、elapsed 40.0s。
- injector（`godot_4_4_1_goingflat_x64`，suspended-inject）；target PID **30860**、`module_base=0x7FFBB3270000`、`hooks_installed=True`；injector rc=0，`module_unloaded/alive_after_unload/unload_worker_clean` 均 true；无残留。
- `injection.json`：**`map_reload_attempts=4`、`map_reload_success=2`、`map_reload_errors=2`、`map_generation=4`**；`translation_maps_configured=9`（最终 valid9）；`ring_produced_captured=32/32`、`ring_produced_applied=7/7`、`ring_dropped_full=0`、`alive_after_observe=true`。
- `capture.jsonl`：`text_captured=32`、`text_applied=7`。
- 结论：GoingFlat 4.4.1 桶热更新通过——valid8 生效、坏重复 key 与空表被拒并保留旧表、valid9 最终生效；目标存活、无环溢出、安全卸载。
- 数据：work/appdata/gtbox-data 已清理；保留 `state-artifacts/`、run0/最终输出、变体 map 与 `manifest-sha256.txt`（17 文件）。

## 4. 边界
- 仅 GoingFlat 4.4.1 一次 40s 热更新；未测 Mobhent 4.7.2 / pone 4.6.0 热更新、分钟级长稳、强杀/超时；坏表仅重复 key/空表；测试 map 非正式译文；非作弊 UI 验收；未 push（记录提交后本地领先3，下一节点 Round305）。
