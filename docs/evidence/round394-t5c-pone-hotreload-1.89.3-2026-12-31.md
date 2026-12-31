# Round299 证据：H 1.89.3 T5-C 多轮热更新——pone 4.6.0（suspended-inject，四桶热更新矩阵齐）

日期：2026-12-31 12:2x；轮次：Round299；产品/H **1.89.3**（源码 `c520d11feae61e69244e9f3d3d53247dd2e43d12`）；**注入主线 T5-C 回归**（非作弊 UI 验收）；审计 `r394-t5c-pone-hotreload-1.89.3`。

## 1. 条件
- pone 隔离副本 `pone.exe` 104,437,248B（SHA-256 `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8`）+ `pone.pck` 26,738,624B（SHA-256 `ACF7B01E62AC6029FE2E263D85CDF2C83827711AE92A963619F1FC41E497B803`）；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径）：injector `E98D542A…99AD`；DLL `8BBDF214…954D`。
- map 变体：initial 3 条（43B，Auto/Back/Manual）；valid4（65B，+`GTBoxHotA=>测试甲`）；bad_dup（10B）；bad_empty（0B）；valid5（86B，+HotA/HotB）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\pone.exe --injector <G out injector> --dll <G out dll> --map-file live.map --state-dir work\state --observe-ms 22000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`；Python 等待 `work\state` 出现后按相对 4/8/12/16s 替换 `live.map`。

## 2. 结果（`run-hotreload.out.txt`，stderr 0 字节）
- `state_dir_ready_at=2.1s`；替换：6.1s valid4、10.1s bad_dup、14.1s bad_empty、18.1s valid5；exit0、elapsed 28.0s。
- injector `godot_4_6_0_x64`（suspended-inject）；target PID **25836**、`module_base=0x7FFBAC220000`、`hooks_installed=True`；injector rc=0，三卸载字段 true；无残留。
- `injection.json`：**`map_reload_attempts=4`、`map_reload_success=2`、`map_reload_errors=2`、`map_generation=4`**；`translation_maps_configured=5`（最终 valid5）；`ring_produced_captured=181/181`、`ring_produced_applied=3/3`、`ring_dropped_full=0`、`alive_after_observe=true`。
- `capture.jsonl`：`text_captured=181`、`text_applied=3`。
- 结论：pone 4.6.0 桶热更新通过——valid4 生效、坏重复 key/空表被拒保留旧表、valid5 最终生效；目标存活、无环溢出、安全卸载。
- 数据：work/appdata/gtbox-data 已清理；保留 `state-artifacts/`、输出、变体 map 与 `manifest-sha256.txt`（16 文件）。

## 3. 四桶 H1.89.3 热更新矩阵（齐）
| 桶 | 模式 | 替换调度 | attempts/success/errors | generation | 最终 maps | captured/applied | 卸载/残留 |
|---|---|---|---:|---:|---:|---:|---|
| Justan 4.7.0（Round296） | early-inject | state 就绪后（run2 8/13/18/23/28s） | 5/3/2 | 6 | 17 | 100/100，14/14 | 三卸载 true / none |
| GoingFlat 4.4.1（Round297） | suspended-inject | 14.7/18.7/22.7/26.7s | 4/2/2 | 4 | 9 | 32/32，7/7 | 三卸载 true / none |
| Mobhent 4.7.2（Round298） | suspended-inject | 11.5/15.5/19.5/23.5s | 4/2/2 | 4 | 3 | 93/93，1/1 | 三卸载 true / none |
| pone 4.6.0（本轮） | suspended-inject | 6.1/10.1/14.1/18.1s | 4/2/2 | 4 | 5 | 181/181，3/3 | 三卸载 true / none |
- 四桶均 exit0、stderr 0、dropped 0、无残留；坏重复 key/空表均被拒绝并保留旧表、最终合法表生效。

## 4. 边界
- 四桶均单次 22–36s 观察；未测分钟/小时级长稳、内存/FPS 曲线、强杀/超时；坏表仅重复 key/空表；测试 map 非正式译文；非作弊 UI 验收；未 push（记录提交后本地领先5，下一节点 Round305）。
