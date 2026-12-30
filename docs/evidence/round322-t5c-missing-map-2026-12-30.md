# Round227 证据：T5-C 负向——`--run` 缺失 `--map-file` fail-closed（H 1.88.97，Justan 隔离副本）

日期：2026-12-30 23:5x；轮次：Round227；产品/H：**1.88.97**（`0aca8882…`，无代码改动）；非作弊 UI 验收。审计目录 `r322-t5c-negativemap-missing`。

## 1. 用例与结果
- 样本：Justan `JustanNPC_0.2.exe` 隔离副本（work 内；原样本只读）；副本与原 SHA-256 均 `5ad34bcfc729b27fcc24302e759c040c1823d347925d154379b0c63e8670d723`。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game <work副本> --injector <实验gtbox_inject64.exe> --dll <实验gtbox_godot_bridge.dll> --map-file <work\absent.map> --state-dir <work\state-missing-map> --observe-ms 1000 --ready-timeout-ms 5000 --stop-timeout-ms 5000`。
- 实测：**exit 2**；输出 `找不到映射文件：…\absent.map`、`state_dir=`、`结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`（`run-missing-map.out.txt`）；`state-missing-map` 目录未创建、`absent.map` 不存在；无 injector/目标进程启动（`procs=none`）。
- 结论：缺失 map 在 `GodotNativeSession.Run` 的桶校验/显式 injector+DLL 检查之后、state 目录创建与 injector 启动之前被拒绝（正常参数校验路径），符合 fail-closed；不触发注入、不启动游戏、不伪造 clean。

## 2. 数据保护核对
- 运行前/后 `%APPDATA%\Godot` 整树只读哈希表：121 文件 / 11,631,859B，逐文件 size+SHA-256 完全一致 **userDataSame=true**（`appdata-before.json`/`appdata-after.json`）。
- 原样本 SHA-256 前后未变（`original_unchanged=true`）；无残留进程；work 隔离副本与 state 目录均未生成，按 §1 规则确认 `userDataSame=true` 且 procs=none 后已清理 work；审计目录保留 `preflight.txt`、`run-missing-map.out.txt`、`appdata-before.json`、`appdata-after.json`、`result.json`。

## 3. 边界与后续
- 本轮仅覆盖计划 §2 中“不存在/缺失 map”启动前路径；**空 map 文件、坏 map 其余类别、运行中热更新、强杀 A/B/C、极小 `--ready-timeout-ms`/`--stop-timeout-ms` 与 `hooks_skipped` 仍未执行**；不得视为 T5-C 负向全矩阵完成。
- 下一轮可优先做“空 map 文件”同样启动前用例（预计在 injector 启动前或 map 解析处拒绝，需实测记录是否启动），再评估隔离副本+APPDATA 快照的完整真机矩阵。
