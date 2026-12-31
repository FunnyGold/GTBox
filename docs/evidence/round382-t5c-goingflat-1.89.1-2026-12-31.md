# Round287 证据：H 1.89.1 T5-C 注入主线回归——GoingFlat 4.4.1 native 注入 applied 7/7

日期：2026-12-31 10:2x；轮次：Round287；产品/H **1.89.1**（源码 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；**注入主线 T5-C 回归**（非作弊 UI 验收；无 UI 按钮点击/游戏状态修改验收，仅原生桥注入+测试 map 回填）；审计 `r382-t5c-goingflat-1.89.1`。

## 1. 样本与条件
- 仅复制 `GoingFlat.exe`（682,295,936B，SHA-256 `6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A`）到隔离 work；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向审计目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）。未改 PCK/EXE/原样本。
- map：`r347-t5c-goingflat-newinjector\goingflat-valid.map`（510B，7 条）复制为 `goingflat-valid.map`。
- 实验二进制（Round253 固定时间戳正式 out，显式路径，不嵌入/不下载）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\GoingFlat.exe --injector <G out injector> --dll <G out dll> --map-file goingflat-valid.map --state-dir work\state --observe-ms 22000 --ready-timeout-ms 45000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1280x720"`。

## 2. 结果（`run-goingflat.out.txt`，stderr 0 字节）
- **exit0**；“已启动 injector pid=14124（godot_4_4_1_goingflat_x64，suspended-inject）”；“state=running bucket=godot_4_4_1_goingflat_x64 pid=28420 hooks_installed=True target_alive=True”；“injector 已退出 rc=0”。
- 卸载校验：`module_unloaded=True alive_after_unload=True unload_worker_clean=True`。
- `injection.json`：`target_pid=28420`、`module_base=0x7FFBA45F0000`、`ring_produced_captured=32`、`ring_consumed_captured=32`、**`ring_produced_applied=7`、`ring_consumed_applied=7`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_generation=0`、`translation_maps_configured` 7 条、`alive_after_observe=true`、三卸载字段 true。
- `capture.jsonl`：`text_captured=32`、`text_applied=7`、`Label::set_text` 39 次；测试 map 译文（历史测试文本，非正式译文）。
- 残留：GoingFlat/injector/gtbox-cli/GTBox 均 none；work/appdata/gtbox-data 已清理，保留 `state-artifacts/` 与 `manifest-sha256.txt`（12 文件）；原 exe SHA 未变。
- 真实 APPDATA 未触碰（重定向）。

## 3. 结论与边界
- **1.89.1 的 RGSS 探针/Dispose 改动未回归 T5-C 另一桶**：GoingFlat 4.4.1（suspended-inject）在 H 1.89.1 下正常安装钩子、captured 32/32、测试 map applied 7/7、安全卸载三字段 true、无残留。
- 边界：GoinFlat 单桶一次 22s 观察；pone 4.6.0 / Mobhent 4.7.2 未在 1.89.1 复跑真机注入；未测热更新/坏表/强杀/超时/长稳；非作弊 UI 验收；测试译文非正式；实验二进制不嵌入/不下载；未 push（记录提交后本地领先3，下一节点 Round295）。
