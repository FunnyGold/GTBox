# Round97 证据（注入主线）：G1Session 会话生命周期闭环 + inject-g1 CLI + 优雅退出/超时回滚（x64/x86）

日期：2026-12-29（Asia/Shanghai）
轮次：Round 97（T1 G1 自研 DLL 注入器 v1）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r240-g1-session-lifecycle`
版本：1.88.64（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（真实进程注入 + 原生 DLL + 认证 IPC 握手 + 会话生命周期/失败回滚/优雅退出），非脚本安装/非字体分支。

## 1. 目的与完成范围

Round96 已证明“注入 + HMAC 握手”，但会话编排仍在审计 harness 里手工拼装，且自测目标只能按固定计时退出。Round97 把 G1 从“手工握手”推进到**可复用的会话生命周期闭环**：

1. 新增 `GTBox.Core.Injection.G1Session`：自动建立 `BridgeSessionToken`/`BridgeSessionGate`/`BridgePipeServer`，按目标位数选择随包 bootstrap，注入并等待握手状态文件；失败/超时按 `OwnedProcessIdentity` 校验后安全终止目标并返回回滚事实；可选等待目标退出。
2. 原生 bootstrap 增加生命周期停止事件（`GTBOX_G1_GRACEFUL=1`）：**先原子写状态文件、再置位停止事件**；自测目标等待事件，`shutdown` 后立即优雅退出（不再是固定计时退出）。
3. 新增 `gtbox-cli inject-g1`（帮助 46→47）：`--exe` / `--args` / `--working-dir` / `--bootstrap-dll` / `--timeout 1..120` / `--wait-exit` / `--json`。
4. 新增 3 条 `G1Session` 快速自测（Debug 1773→**1776/1776**）。
5. 审计 `G1LifecycleProbe`：x64/x86 优雅退出 + x64 握手超时回滚；并回归 Round96 握手 harness（正确/错误 key 四场景仍全过）。

## 2. G1Session 会话编排（`src/GTBox.Core/Injection/G1Session.cs`）

流程：校验目标与位数 → 选择 `g1\{x64,x86}\gtbox_g1_bootstrap.dll` → 创建 token/管道/审计 → 生成会话环境变量 → `EarlyInjector.Launch`（挂起→入口闸门→远程 LoadLibraryW→放行）→ 等待 `GTBOX_G1_STATUS` → 解析握手阶段/能力 → 可选等待目标退出 → 清理临时状态目录与 server/key 副本。

- 会话环境变量（调用方 `EnvironmentOverrides` 先写入，必要变量后写入不可覆盖）：
  - `GTBOX_G1_PIPE` = 随机管道名；`GTBOX_G1_SESSION` = 16B 会话 ID；`GTBOX_G1_KEY` = 32B key hex（不落盘/不写日志）；`GTBOX_G1_STATUS` = 临时状态文件；`GTBOX_G1_GRACEFUL` = `1/0`。
- 结果 `G1SessionResult` 包含：`Success/Stage/Error`、`ProcessId`、`TargetArch`、`SessionId`、`BootstrapDllPath`、`ModuleBase`、`InjectionThreadId`、`EntryGateUsed`、`InjectionElapsedMs`、`Handshake`（stage/ping/capabilities/shutdown/capabilities bytes/payload/stopEventSignaled/nativeElapsedMs/error/failedOperation）、`Audit`、`ShutdownRequested`、`ProcessIdentity`（`OwnedProcessIdentity`：PID+创建 FILETIME+镜像路径+会话）、`TargetExited`、`TargetExitCode`、`RolledBack/RollbackDetail`、`StatusJson`、`ElapsedMs`。
- 失败路径：
  - 校验失败快速返回：`InvalidTarget` / `TargetNotFound` / `UnsupportedArchitecture` / `InvalidBootstrap` / `MissingBootstrap`（不启动进程）。
  - 注入失败：返回 `EarlyInjector` 阶段（如 `MissingHookDll`/`CreateProcessFailed`/`InjectFailed`），沿用 `TerminateOnFailure`。
  - 握手超时/目标先退出：若无状态文件且目标仍在运行，按 `OwnedProcessIdentity` 校验（`Matches`）后 `Kill(entireProcessTree:true)` + 等待退出；回滚成功记 `RolledBack=true/RollbackDetail=terminated`；目标自行提前退出记 `TargetExitedBeforeHandshake`。
  - 握手状态 `stage != ok`：终止目标并记 `HandshakeFailed`（附原生 stage/error/failedOperation）。
  - 握手成功但 `WaitForTargetExit=true` 且未在 `ExitTimeout` 内退出：终止目标并记 `TargetExitTimeout`（`RolledBack=true`）。
- 退出码/身份：`GetExitCodeProcess`（PROCESS_QUERY_LIMITED_INFORMATION）+ `OwnedProcessIdentity`；不凭 PID 盲目终止已复用的进程。
- 清理：临时目录默认删除（`KeepTempFiles=false`）；`server.DisposeAsync()`；`CryptographicOperations.ZeroMemory(key)`。

## 3. 原生生命周期事件与竞态修复

- bootstrap worker：`GTBOX_G1_GRACEFUL=1` 时先 `CreateEventW("Local\GTBox.G1.Stop.<session>", manualReset=1, initialState=0)`（在连接管道前创建，避免目标主线程仍被入口闸门挂起时的创建竞态）。握手全部成功后：**先原子写状态文件**（`stopEventSignaled=true`），**再 `SetEvent`**，保持事件句柄 1500ms 后关闭。
- 自测目标：`GTBOX_G1_GRACEFUL=1` 时 `OpenEventW` 重试（最多 100×10ms）→ `WaitForSingleObject(event, GTBOX_G1_TARGET_MS)`；事件置位立即退出（marker `stop=event`），超时则 `stop=timeout`，事件打开失败则回退计时（`stop=fallback`）。
- **实测发现并修复的竞态（踩坑）**：首版在 `SetEvent` 后才写状态文件，目标被立即唤醒退出，进程终止连带杀死 bootstrap worker，导致状态文件未落盘；宿主看到审计 3 条 ok、目标 exit 0，却报 `TargetExitedBeforeHandshake`。改为“状态文件先落盘→再置位事件”后 x64/x86 均稳定通过。
- 兼容：未设置 `GTBOX_G1_GRACEFUL`（Round96 审计/旧调用方）时不创建事件、目标按计时退出；Round96 握手 harness 回归全过。

## 4. CLI `inject-g1`（`src/GTBox.Core/CommandLine/InjectG1Command.cs`、`Cli.cs`）

```
gtbox-cli inject-g1 --exe <目标.exe> [--args <参数>] [--working-dir <目录>]
  [--bootstrap-dll <路径>] [--timeout 1..120] [--wait-exit] [--json]
```
- `--timeout` 同时设注入超时与握手超时（默认 10s）；`--wait-exit` 等待目标退出；`--bootstrap-dll` 省略时用随包 `g1\{x64,x86}\gtbox_g1_bootstrap.dll`。
- JSON 输出 success/stage/error/PID/arch/session/bootstrap/moduleBase(+hex)/tid/entryGateUsed/injectionElapsedMs/handshake/audit/shutdownRequested/processIdentity/targetExited/targetExitCode/rolledBack/rollbackDetail/elapsedMs；文本输出摘要+审计/身份行。
- 退出码：0 成功；1 失败；2 用法错误。帮助 46→47。

## 5. 构建产物（最终提交二进制）

构建命令：`powershell -NoProfile -ExecutionPolicy Bypass -File native\g1\build.ps1 -ToolchainDir G:\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin`；exit0，两架构 `no libunwind.dll import`（`g1-build.log`）。LLD 重链哈希非确定，以下为最终提交件：

| 产物 | 大小 | SHA-256 |
|---|---|---|
| `native/g1/bin/x64/gtbox_g1_bootstrap.dll` | 4,470,784 B | `d35e80b4f349204768c59e4f1c034214e861fb18638fa197dc00671d3b5bca10` |
| `native/g1/bin/x86/gtbox_g1_bootstrap.dll` | 4,211,200 B | `3df65eb33076a96a4c5b804a9cb07a1f9721ea7387134a1be12abdd8f3d3faa2` |
| `native/g1/bin/x64/gtbox_g1_target.exe`（自测，不入库/不发布） | 4,468,736 B | `662e46a2b846dbebe02f44ad152de06de5b8a5afc7194f6067b1e66eda18d46c` |
| `native/g1/bin/x86/gtbox_g1_target.exe`（自测，不入库/不发布） | 4,213,248 B | `8b6bcbd585eb942f01fc2311d5ce839da8d02da17ac76b5747ff8e799f7dee79` |

## 6. 真实审计结果（`G1LifecycleProbe`，`lifecycle-run1.out.txt`）

harness 通过 `G1Session.Launch`（不再手工拼装会话）执行；自测目标回退计时设为 8000ms，以证明退出由 IPC `shutdown` 事件触发而非计时。

### 6.1 x64 优雅退出（`run\x64-graceful-result.json`）
- `success=True stage=ok`；PID **29868**；moduleBase **0x63300000**；injectionThreadId **17704**；`entryGateUsed=true`；注入 123ms；G1Session 总耗时 **289–309ms**（进程内 `elapsedMs=309`；结果 JSON `ElapsedMs=289`）。
- 握手：`stage=ok`、ping/capabilities/shutdown 均 true、`stopEventSignaled=true`、nativeElapsedMs=129、capabilitiesBytes=184。
- 审计：seq1 ping ok；seq2 capabilities ok；seq3 shutdown ok；`ShutdownRequested=true`。
- 归属：PID 29868、CreationFileTimeUtc=134429872279760178、ImagePath=`native\g1\bin\x64\gtbox_g1_target.exe`、SessionId=1。
- 目标：exit **0**；marker `start pid=29868 arch=x64 sleepMs=8000 graceful=true` / `end pid=29868 arch=x64 stop=event elapsedMs=130`。
- 断言 **27/27 PASS**。

### 6.2 x86 优雅退出（`run\x86-graceful-result.json`，WOW64）
- `success=True stage=ok`；PID **34268**；moduleBase **0x5A1B0000**；injectionThreadId **22872**；注入 68ms；G1Session 总耗时 **96–99ms**。
- 握手：stage=ok、三项 true、`stopEventSignaled=true`、nativeElapsedMs=2、capabilitiesBytes=184。
- 审计：三条 ok（seq 1/2/3）；`ShutdownRequested=true`。
- 归属：CreationFileTimeUtc=134429872282869613、ImagePath=`native\g1\bin\x86\gtbox_g1_target.exe`、SessionId=1。
- 目标：exit **0**；marker `end ... stop=event elapsedMs=0`（目标打开事件时已置位）。
- 断言 **27/27 PASS**。

### 6.3 x64 握手超时回滚（`run\x64-rollback-result.json`）
- 以不握手的 `native\locale\bin\x64\gtbox_locale_hook.dll` 作为 payload（仍被真实注入，moduleBase=0x5D500000），HandshakeTimeout=1500ms。
- 结果：`success=False stage=HandshakeTimeout`（“在 1500 ms 内未收到原生 bootstrap 的握手状态文件”）；PID **25352**；moduleBase **0x5D500000**；injectionThreadId **22828**；注入 68ms；总耗时 **1630–1631ms**。
- 回滚：`RolledBack=true`、`RollbackDetail=terminated`、`TargetExited=true`、`TargetExitCode=-1`、`stillRunning=false`；marker 只有 `start pid=25352 arch=x64 sleepMs=8000 graceful=true |`（无 end，未到 8s 回退即被终止）。
- 审计为空、handshake=null；身份捕获：CreationFileTimeUtc=134429872283909214、ImagePath 同上、SessionId=1。
- 断言 **15/15 PASS**。

总结果：`ALL_SCENARIOS_PASS`，probe_exit=0。

## 7. CLI 实测与回归

### 7.1 Debug CLI `inject-g1 --wait-exit --json`
- x64（`cli-debug-x64.out.txt`）：`success=true stage=ok`，PID **28120**，moduleBase 0x63300000，tid 14868，注入 173ms，nativeElapsedMs=128，`stopEventSignaled=true`，审计 3 ok，`shutdownRequested=true`，identity 捕获，`targetExited=true targetExitCode=0`，`elapsedMs=351`，exit0。
- x86（`cli-debug-x86.out.txt`）：`success=true stage=ok`，PID **12580**，moduleBase 0x5A1B0000，tid 18808，注入 171ms，nativeElapsedMs=124，`stopEventSignaled=true`，审计 3 ok，exit0，`elapsedMs=352`。
- 超时回滚（`cli-debug-rollback-x64.out.txt`）：`success=false stage=HandshakeTimeout`，PID **16892**，moduleBase 0x5D500000，tid 12812，注入 129ms，`rolledBack=true rollbackDetail=terminated`，`targetExited=true targetExitCode=-1`，`elapsedMs=2228`，exit1；无残留 `gtbox_g1_target` 进程。
- 缺失目标/缺失 bootstrap：exit1、ProcessId=0、无回滚、无残留。

### 7.2 Round96 握手 harness 回归（新 bootstrap，未启用 graceful；`round96-regression.out.txt`）
- x64 正确 key：PID 39932/moduleBase 0x63300000/tid 22324/123ms，审计 3 ok，`ShutdownRequested=true`，exit0。
- x64 错误 key：PID 31192，审计 ping unauthorized，exit0。
- x86 正确 key：PID 46232/moduleBase 0x5A1B0000/tid 24756/71ms，审计 3 ok，exit0。
- x86 错误 key：PID 24056，审计 ping unauthorized，exit0。
- 结果 `ALL_SCENARIOS_PASS`，exit0（`GTBOX_G1_GRACEFUL` 默认未设时生命周期事件不影响旧路径）。

### 7.3 门禁
- Debug CLI/App 构建 exit0；Debug selftest **1776/1776 PASS**（`r240-g1-session-lifecycle\selftest-debug-final\logs\selftest-20261229-111702.log`；新增 3 条 G1Session 断言：目标缺失 TargetNotFound/未启动回滚、bootstrap 缺失 MissingBootstrap/未启动、随包 `g1\{x64,x86}` 存在）。
- 版本 **1.88.64**（六文件 bump；`publish.ps1` BOM 保持）；H 门禁/镜像见 §8 收尾。

## 8. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `9c068b4f`（1.88.64，最终 bootstrap x64 `d35e80b4…`/x86 `3df65eb3…`）重建 publish+setup 成功（`publish.log`/`setup.log`）；发布包 `dist\GTBox-1.88.64-win-x64\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 与测试二进制一致。
- H 静默安装成功：`1.88.64+9c068b4fecbfa89a46c4be6970421bbaff35ad74`（GTBox/CLI 一致）；`H:\Game\Other\GTBox\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 哈希一致。
- H release selftest：**1775/1775 PASS**（`r240-g1-session-lifecycle\h-selftest\logs\selftest-20261229-112417.log`；3 条 G1Session 断言全过）。
- 安装版 H CLI + H 随包 bootstrap 实测 `inject-g1 --wait-exit --json`：
  - x64：PID **25432**，bootstrap=`H:\Game\Other\GTBox\g1\x64\gtbox_g1_bootstrap.dll`，moduleBase 0x63300000，tid 36244，注入 120ms，nativeMs 127，`stopEventSignaled=true`，审计 3 ok，`shutdownRequested=true`，exit 0，`elapsedMs=296`，exit code 0（`h-cli-inject-g1-x64.out.txt`）。
  - x86：PID **11000**，bootstrap=`H:\...\g1\x86\...`，moduleBase 0x5A1B0000，tid 20768，注入 120ms，nativeMs 125，`stopEventSignaled=true`，审计 3 ok，exit 0，`elapsedMs=295`，exit code 0（`h-cli-inject-g1-x86.out.txt`）。
  - 超时回滚：以 H 的 locale hook 为不握手 payload，`--timeout 2` → `stage=HandshakeTimeout`，PID **46100**，moduleBase 0x5D500000，tid 17852，`rolledBack=true rollbackDetail=terminated`，`targetExited=true targetExitCode=-1`，`elapsedMs=2224`，exit code 1，无残留（`h-cli-inject-g1-rollback.out.txt`）。
- E 镜像 dist 保留 **1.88.60 / 61 / 62 / 63 / 64 五版**（Setup/zip/win-x64，5 版滚动保留满额）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名。

## 9. 边界与下一步

- 本轮完成的是**会话编排/回滚/自测目标优雅退出**；仍有明确边界：
  - 真实游戏不会等待 `Local\GTBox.G1.Stop.<session>` 事件；向真实目标注入后 `shutdown` 只置位宿主 `BridgeSessionGate.ShutdownRequested` 并关闭本次会话，**不会终止/卸载**目标内 bootstrap（DLL 常驻、无 detach/unload）；目标继续运行。
  - 尚未接入真实 Hook/桥行为（`capture_text`/`apply_text`/`command` 仅白名单/能力声明）；`shutdown` 仍是一次性会话结束，不是长生命周期双向桥。
  - 未验证真实非保护目标；未做 x64/x86 多轮冷/暖循环压力；连接方 PID 内核级证明仍缺（当前为管道随机名 + HMAC token + 宿主侧 OwnedProcessIdentity 归属）。
  - 失败回滚仅在自测目标上验证（locale hook 假 payload 超时）；真实目标失败回滚需在 T1 后续用非保护目标补证。
- Round98（继续 T1）：把 G1Session 用于至少 1 个真实非保护目标（仅启动+注入+握手，不写其文件；先做只读/无残留校验），并接入至少一个真实 Hook/桥行为（例如用 bootstrap 承载一个受控的文本/命令处理器或与 Win32/RGSS 探针联动）；补真实目标失败回滚与多轮冷/暖证据；再评估 T1 完成判据并进入 T2 RGSS 注入稳定化。

## 10. 证据文件清单

- 构建：`r240-g1-session-lifecycle\g1-build.log`、`cli-build.log`、`app-build.log`、`harness-build.log`
- 生命周期：`r240-g1-session-lifecycle\lifecycle-run1.out.txt`；`run\x64-graceful-*`、`x86-graceful-*`、`x64-rollback-*`（result.json/marker.txt）
- CLI：`cli-debug-x64.out.txt`、`cli-debug-x86.out.txt`、`cli-debug-rollback-x64.out.txt`
- 回归：`round96-regression.out.txt`
- 自测：`selftest-debug-final\logs\selftest-20261229-111702.log`
- 文档：`docs/release-notes-1.88.64.md`、`native/g1/README.md`
