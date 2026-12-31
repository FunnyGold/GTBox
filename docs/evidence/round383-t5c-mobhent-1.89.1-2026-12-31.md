# Round288 证据：H 1.89.1 T5-C 注入主线回归——Mobhent 4.7.2 native 注入 applied 1/1（含缺 map fail-closed）

日期：2026-12-31 10:3x；轮次：Round288；产品/H **1.89.1**（源码 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；**注入主线 T5-C 回归**（非作弊 UI 验收；无 UI 按钮点击/游戏状态修改验收）；审计 `r383-t5c-mobhent-1.89.1`。

## 1. 样本与条件
- 仅复制 `Mobhent.exe`（477,538,104B，SHA-256 `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5`）到隔离 work；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本/EXE 未改。
- 实验二进制（Round253 固定时间戳正式 out，显式路径，不嵌入/不下载）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`。
- map：`mobhent-valid.map` 45B，内容 `SYSTEM=>【中】汉化测试文本：SYSTEM`（历史测试 map，非正式译文）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\Mobhent.exe --injector <G out injector> --dll <G out dll> --map-file mobhent-valid.map --state-dir work\state --observe-ms 18000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`。

## 2. 结果
### 2.1 缺 map fail-closed（首次误未复制 map）
- 输出（`run-mobhent-missingmap.out.txt`）：**exit2**；“映射文件不可用：map file not found：…\mobhent-valid.map；state_dir=；结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）”；无 state 目录/无 injector/无目标启动；stderr 0 字节。符合启动前校验 fail-closed。

### 2.2 正常注入（复制 map 后重跑，`run-mobhent.out.txt`）
- **exit0**（stderr 0 字节）；“已启动 injector pid=28888（godot_4_7_2_mobhent_x64，suspended-inject）”；“state=running bucket=godot_4_7_2_mobhent_x64 pid=31384 hooks_installed=True target_alive=True”；“injector 已退出 rc=0”。
- 卸载校验：`module_unloaded=True alive_after_unload=True unload_worker_clean=True`。
- `injection.json`：`target_pid=31384`、`module_base=0x7FFBA46B0000`、`ring_produced_captured=81`、`ring_consumed_captured=81`、**`ring_produced_applied=1`、`ring_consumed_applied=1`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_generation=0`、`translation_maps_configured` 1 条、`alive_after_observe=true`、三卸载字段 true。
- `capture.jsonl`：`text_captured=81`、`text_applied=1`（`【中】汉化测试文本：SYSTEM`）、`Label::set_text` 82 次。
- 残留：Mobhent/injector/gtbox-cli/GTBox 均 none；work/appdata/gtbox-data 已清理，保留 `state-artifacts/` 与 `manifest-sha256.txt`（14 文件）；原 exe SHA 未变。

## 3. 结论与边界
- **1.89.1 未回归 T5-C 4.7.2 suspended 桶**：Mobhent 4.7.2 正常安装钩子、captured 81/81、applied 1/1、安全卸载三字段 true、无残留；同时确认缺 map 启动前 fail-closed exit2（不建 state/不启动）。
- 边界：Mobhent 单桶一次 18s 观察；pone 4.6.0 未在 1.89.1 复跑；未测热更新/坏表/强杀/超时/长稳；非作弊 UI 验收；测试译文非正式；实验二进制不嵌入/不下载；未 push（记录提交后本地领先4，下一节点 Round295）。
