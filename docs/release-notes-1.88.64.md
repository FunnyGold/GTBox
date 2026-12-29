# GTBox 1.88.64 发布说明（Round97，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（G1 会话生命周期闭环：G1Session 编排 + inject-g1 CLI + 优雅退出/超时回滚）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. `GTBox.Core.Injection.G1Session` 会话编排
- 自动创建 `BridgeSessionToken`/`BridgeSessionGate`/`BridgePipeServer`，生成会话环境变量（`GTBOX_G1_PIPE`/`SESSION`/`KEY`/`STATUS`/`GRACEFUL`），按目标位数选择随包 `g1\{x64,x86}\gtbox_g1_bootstrap.dll`，调用 `EarlyInjector` 注入并等待握手状态文件。
- 失败/超时路径：捕获 `OwnedProcessIdentity`（PID+创建 FILETIME+镜像路径+会话）并在终止前校验；`TerminateOnFailure=true` 时 `Kill(entireProcessTree)` + 等待退出，返回 `RolledBack`/`RollbackDetail`；覆盖 `HandshakeTimeout`、`TargetExitedBeforeHandshake`、`HandshakeFailed`、`TargetExitTimeout`。
- 结果包含 `Handshake`、`Audit`、`ShutdownRequested`、`ProcessIdentity`、`TargetExited`/`TargetExitCode`、`RolledBack`、`ElapsedMs` 等；临时目录默认清理，key 副本清零；不支持的目标/缺失 bootstrap 快速失败且不启动进程。

### 2. 原生生命周期事件（`GTBOX_G1_GRACEFUL=1`）
- bootstrap 在握手前创建 `Local\GTBox.G1.Stop.<session>` 事件；`ping`/`capabilities`/`shutdown` 成功后**先原子写状态文件（`stopEventSignaled=true`），再 `SetEvent`**，保持句柄约 1.5s 后关闭。
- 自测目标 `gtbox_g1_target.exe` 等待该事件：置位后立即退出（`marker: stop=event`），否则按 `GTBOX_G1_TARGET_MS` 回退计时；`0` 视为未启用（兼容 Round96 旧路径）。
- **修复踩坑**：首版 `SetEvent` 早于状态写盘，目标抢占退出导致 worker 被连带杀死、状态丢失；调整顺序后 x64/x86 稳定。

### 3. CLI `inject-g1`（帮助 46→47）
```
gtbox-cli inject-g1 --exe <目标.exe> [--args <参数>] [--working-dir <目录>]
  [--bootstrap-dll <路径>] [--timeout 1..120] [--wait-exit] [--json]
```
- 文本/JSON 输出成功与失败字段；`--wait-exit` 等待目标退出（真实游戏通常不加）；退出码 0/1/2。
- Debug CLI 实测：x64 `--wait-exit` PID 28120/351ms；x86 PID 12580/352ms；`stopEventSignaled=true`、审计 3 ok、exit 0；超时回滚 PID 16892/2228ms、`rolledBack=true`、exit -1、exit code 1。

## 验证摘要（G1LifecycleProbe，真实注入）

| 场景 | PID | ModuleBase / 线程 | 结果 | 服务端审计 | 目标退出 |
|---|---|---|---|---|---|
| x64 优雅退出 | 29868 | 0x63300000 / 17704 | `success=true stage=ok`，总 289–309ms | ping/capabilities/shutdown 3 ok，`ShutdownRequested=true` | exit 0，marker `stop=event`（8000ms 计时未到） |
| x86 优雅退出（WOW64） | 34268 | 0x5A1B0000 / 22872 | `success=true stage=ok`，总 96–99ms | 3 ok，`ShutdownRequested=true` | exit 0，marker `stop=event` |
| x64 握手超时回滚 | 25352 | 0x5D500000 / 22828 | `stage=HandshakeTimeout`，`rolledBack=true` | 空 | 终止 exit -1，无残留；marker 无 end |

- x64/x86 优雅退出断言各 **27/27 PASS**；回滚场景 **15/15 PASS**；`ALL_SCENARIOS_PASS`。
- Round96 握手 harness 回归（新 bootstrap、未启用 graceful）：正确 key 3 ok / 错误 key unauthorized，x64/x86 四场景全过。
- Debug selftest：**1773 → 1776/1776 PASS**（新增 3 条 G1Session 断言）。
- H 安装 `1.88.64+9c068b4fecbfa89a46c4be6970421bbaff35ad74`（GTBox/CLI 一致）；H release selftest **1775/1775 PASS**（`r240-g1-session-lifecycle\h-selftest\logs\selftest-20261229-112417.log`）。
- 安装版 H CLI 实测：`inject-g1 --wait-exit` x64 PID 25432/296ms、x86 PID 11000/295ms（使用 H 随包 bootstrap，exit0）；超时回滚 PID 46100/2224ms（`rolledBack=true`、exit -1、exit code 1、无残留）。
- E 镜像 dist 保留 1.88.60–1.88.64 五版；G/E 已同步；未 push（Round97 非节点轮）。

## 边界

- 真实游戏不等待停止事件：注入真实目标后 `shutdown` 仅置位宿主 gate 并结束本次会话，不会终止/卸载目标内 bootstrap；无 detach/unload。
- 未接入真实 Hook/桥行为（`capture_text`/`apply_text`/`command` 仍未实际处理）；未验证真实非保护目标；失败回滚仅在自测目标（locale hook 假 payload 超时）验证。
- 未 Release、未签名、未推送（Round97 非节点轮；main 仍 `dd6ae963`）。
