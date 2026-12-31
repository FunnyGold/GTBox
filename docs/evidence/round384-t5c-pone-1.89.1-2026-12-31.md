# Round289 证据：H 1.89.1 T5-C 注入主线回归——pone 4.6.0 native 注入 applied 3/3（补全 H1.89.1 三桶矩阵）

日期：2026-12-31 10:3x；轮次：Round289；产品/H **1.89.1**（源码 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；**注入主线 T5-C 回归**（非作弊 UI 验收；无 UI 按钮点击/游戏状态修改验收）；审计 `r384-t5c-pone-1.89.1`。

## 1. 样本与条件
- 仅复制 `pone.exe` 104,437,248B（SHA-256 `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8`）+ `pone.pck` 26,738,624B（SHA-256 `ACF7B01E62AC6029FE2E263D85CDF2C83827711AE92A963619F1FC41E497B803`）到隔离 work；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向审计目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径，不嵌入/不下载）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`。
- map：`pone-regress.map` 43B（3 条合法 UTF-8 测试映射）：`Auto=>自动档`、`Back=>返回`、`Manual=>手动`。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\pone.exe --injector <G out injector> --dll <G out dll> --map-file pone-regress.map --state-dir work\state --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`。

## 2. 结果（`run-pone.out.txt`，stderr 0 字节）
- **exit0**；“已启动 injector pid=29996（godot_4_6_0_x64，suspended-inject）”；“state=running bucket=godot_4_6_0_x64 pid=20152 hooks_installed=True target_alive=True”；“injector 已退出 rc=0”。
- 卸载校验：`module_unloaded=True alive_after_unload=True unload_worker_clean=True`。
- `injection.json`：`target_pid=20152`、`module_base=0x7FFBA46B0000`、`ring_produced_captured=181`、`ring_consumed_captured=181`、**`ring_produced_applied=3`、`ring_consumed_applied=3`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_generation=0`、`translation_maps_configured` 3 条、`alive_after_observe=true`、三卸载字段 true。
- `capture.jsonl`：`text_captured=181`、`text_applied=3`（`自动档`、`返回`、`手动`，hook 均为 `Label::set_text`）、`Label::set_text` 184 次。
- 残留：pone/gtbox_inject64/gtbox-cli/GTBox 均 none；work/appdata/gtbox-data 已清理，保留 `state-artifacts/` 与 `manifest-sha256.txt`（12 文件）。

## 3. 结论与矩阵
- **T5-C H 1.89.1 三桶回归均通过**：GoingFlat 4.4.1（suspended，Round287，captured32/32、applied7/7）、Mobhent 4.7.2（suspended，Round288，captured81/81、applied1/1）、pone 4.6.0（suspended，本轮，captured181/181、applied3/3）；三桶均三卸载 true、无残留。
- Justan 4.7.0（early）四桶中唯一另一桶：H 1.89.0 已回归（Round281，captured100/100、applied14/14）；H 1.89.1 仅修改 RGSS 探针/Dispose，T5-C 相关代码未变，**Justan 未在 H1.89.1 复跑 native 注入**（如实记录）。
- 边界：pone 单桶一次 12s 观察；三桶均未测热更新/坏表/强杀/超时/长稳；测试 map 非正式译文；非作弊 UI 验收；实验二进制不嵌入/不下载；未 push（记录提交后本地领先5，下一节点 Round295）。
