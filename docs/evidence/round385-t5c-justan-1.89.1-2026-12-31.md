# Round290 证据：H 1.89.1 T5-C 注入主线回归——Justan 4.7.0 native 注入 applied 14/14（H1.89.1 四桶矩阵齐）

日期：2026-12-31 10:4x；轮次：Round290；产品/H **1.89.1**（源码 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；**注入主线 T5-C 回归**（非作弊 UI 验收；无 UI 按钮点击/游戏状态修改验收）；审计 `r385-t5c-justan-1.89.1`。

## 1. 样本与条件
- 仅复制 `JustanNPC_0.2.exe` 109,387,776B（SHA-256 `5AD34BCFC729B27FCC24302E759C040C1823D347925D154379B0C63E8670D723`）+ `JustanNPC_0.2.pck` 89,233,092B（SHA-256 `37247EB02573651176BA46B0299BA3B2FB7B657E1E9D626072B11E3D3499C1C3`）到隔离 work；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向审计目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径，不嵌入/不下载）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`。
- map：`justan-valid.map` 1,441B / 14 条（复制自 r327 历史合法 map）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\JustanNPC_0.2.exe --injector <G out injector> --dll <G out dll> --map-file justan-valid.map --state-dir work\state --observe-ms 12000 --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`。

## 2. 结果（`run-justan.out.txt`，stderr 0 字节）
- **exit0**；“已启动 injector pid=30884（godot_4_7_0_justan_x64，early-inject）”；“state=running bucket=godot_4_7_0_justan_x64 pid=25708 hooks_installed=True target_alive=True”；“injector 已退出 rc=0”。
- 卸载校验：`module_unloaded=True alive_after_unload=True unload_worker_clean=True`。
- `injection.json`：`target_pid=25708`、`module_base=0x7FFBA46B0000`、`ring_produced_captured=100`、`ring_consumed_captured=100`、**`ring_produced_applied=14`、`ring_consumed_applied=14`**、`ring_dropped_full=0`、`map_reload_attempts=0`、`map_generation=0`、`translation_maps_configured` 14 条、`alive_after_observe=true`、三卸载字段 true。
- `capture.jsonl`：`text_captured=100`、`text_applied=14`、`Label::set_text` 114 次；测试译文 `【中】汉化测试文本：…` 非正式。
- 残留：Justan/gtbox_inject64/gtbox-cli/GTBox 均 none；work/appdata/gtbox-data 已清理，保留 `state-artifacts/` 与 `manifest-sha256.txt`（12 文件）。

## 3. H1.89.1 四桶矩阵（已齐）
| 桶 | H 版本 | 模式 | captured | applied | 卸载/残留 |
|---|---|---|---:|---:|---|
| Justan 4.7.0 | H 1.89.1（本轮 r385） | early-inject | 100/100 | 14/14 | 三卸载 true / none |
| GoingFlat 4.4.1 | H 1.89.1（Round287 r382） | suspended-inject | 32/32 | 7/7 | 三卸载 true / none |
| Mobhent 4.7.2 | H 1.89.1（Round288 r383） | suspended-inject | 81/81 | 1/1 | 三卸载 true / none |
| pone 4.6.0 | H 1.89.1（Round289 r384） | suspended-inject | 181/181 | 3/3 | 三卸载 true / none |

- 四桶均 exit0、dropped 0、maps=configured、无残留；Round281 的 H1.89.0 Justan 结果由本轮 H1.89.1 复跑替代。
- 边界：四桶均单次 12–22s 观察；未测热更新/坏表/强杀/超时/长稳；测试 map 非正式译文；非作弊 UI 验收；实验二进制不嵌入/不下载；未 push（记录提交后本地领先6，下一节点 Round295）。
