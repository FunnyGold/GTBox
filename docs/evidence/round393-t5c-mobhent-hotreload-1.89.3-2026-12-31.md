# Round298 证据：H 1.89.3 T5-C 多轮热更新——Mobhent 4.7.2（suspended-inject）

日期：2026-12-31 12:1x；轮次：Round298；产品/H **1.89.3**（源码 `c520d11feae61e69244e9f3d3d53247dd2e43d12`）；**注入主线 T5-C 回归**（非作弊 UI 验收）；审计 `r393-t5c-mobhent-hotreload-1.89.3`。

## 1. 条件
- Mobhent 隔离副本 `Mobhent.exe` 477,538,104B（SHA-256 `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5`）；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径）：injector `E98D542A…99AD`；DLL `8BBDF214…954D`。
- map 变体：initial 1 条（45B，`SYSTEM=>【中】汉化测试文本：SYSTEM`）；valid2（66B，+`GTBoxHotA=>测试甲`）；bad_dup（`A=>1\nA=>2\n` 10B）；bad_empty（0B）；valid3（87B，+HotA/HotB）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\Mobhent.exe --injector <G out injector> --dll <G out dll> --map-file live.map --state-dir work\state --observe-ms 22000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`；Python 等待 `work\state` 出现后按相对 4/8/12/16s 替换 `live.map`。

## 2. 结果（`run-hotreload.out.txt`，stderr 0 字节）
- `state_dir_ready_at=7.5s`；替换：11.5s valid2、15.5s bad_dup、19.5s bad_empty、23.5s valid3；exit0、elapsed 34.2s。
- injector `godot_4_7_2_mobhent_x64`（suspended-inject）；target PID **31868**、`module_base=0x7FFBAC220000`、`hooks_installed=True`；injector rc=0，三卸载字段 true；无残留。
- `injection.json`：**`map_reload_attempts=4`、`map_reload_success=2`、`map_reload_errors=2`、`map_generation=4`**；`translation_maps_configured=3`（最终 valid3）；`ring_produced_captured=93/93`、`ring_produced_applied=1/1`、`ring_dropped_full=0`、`alive_after_observe=true`。
- `capture.jsonl`：`text_captured=93`、`text_applied=1`。
- 结论：Mobhent 4.7.2 桶热更新通过——valid2 生效、坏重复 key 与空表被拒并保留旧表、valid3 最终生效；目标存活、无环溢出、安全卸载。
- 数据：work/appdata/gtbox-data 已清理；保留 `state-artifacts/`、最终输出、变体 map 与 `manifest-sha256.txt`（17 文件）。

## 3. 边界
- 仅 Mobhent 4.7.2 一次 34s 热更新；pone 4.6.0 热更新未测；未测分钟级长稳、强杀/超时；坏表仅重复 key/空表；测试 map 非正式译文；非作弊 UI 验收；未 push（记录提交后本地领先4，下一节点 Round305）。
