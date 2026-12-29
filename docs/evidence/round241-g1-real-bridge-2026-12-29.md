# Round98 证据（注入主线）：真实桥命令 g1.echo + 真实非保护目标 sayoko 注入/握手/只读校验/干净退出

日期：2026-12-29（Asia/Shanghai）
轮次：Round 98（T1 G1 自研 DLL 注入器 v1；goal round 99 承接）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r241-g1-real-bridge`
版本：1.88.65（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（真实进程注入 + 认证 IPC + 真实桥命令 + 真实非保护游戏目标 + 干净退出），非脚本安装/非字体分支。

## 1. 目的与完成范围

Round97 已具备 G1Session 生命周期，但缺少 T1 完成判据中的两块：**真实桥行为**与**真实非保护目标**。Round98 完成：

1. 原生 bootstrap 增加可选真实桥操作 `command(g1.echo)`：`ping(1) → capabilities(2) → command(3) → shutdown(4)`；宿主 `BridgeSessionGate` 以 allowlist `g1.echo`/`g1.host_info` + `commandHandler` 处理，`g1.echo` 返回 `echo:<args>`；`G1SessionOptions.EnableBridgeCommand/BridgeCommandArgs` 与 `gtbox-cli inject-g1 --bridge [--bridge-args]` 接入。默认关闭保持 Round96/97 旧 3 步与 3 条审计兼容。
2. 真实非保护目标 `sayoko`（VX Ace x86，`E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`）实测：注入 bootstrap + 认证握手 + 真实桥命令 + 进程模块可见 + 窗口标题正常 + `WM_CLOSE` 干净退出 + 运行前后完整目录清单哈希不变 + 隔离 APPDATA 0 文件 + 无残留。
3. 自测目标 `--bridge --wait-exit` x64/x86 冷/暖重复；Round96/97 harness 回归全过。

## 2. 真实桥命令（Round98 产品改动）

- 原生（`native/g1/bootstrap/src/lib.rs`）：
  - 环境变量 `GTBOX_G1_BRIDGE_CMD=1` 启用；`GTBOX_G1_BRIDGE_ARGS`（默认 `gtbox-g1`，上限 256 字符）。
  - `handshake` 在 capabilities 后发 `command`（seq 3），payload：`{"name":"g1.echo","args":"<args>"}`；要求响应 `ok=true code=ok payload=="echo:<args>"`；随后 `shutdown`（seq 4）。未启用时仍为 ping(1)/capabilities(2)/shutdown(3)。
  - 状态新增 `"command":"ok|failed|skipped"`、`"commandPayload":"echo:<args>"`；失败操作回填 ping/capabilities/command/shutdown 状态。
  - `stopEventSignaled` 保持：仅 graceful 时置位。
- 宿主 `G1Session`：
  - `G1SessionOptions.EnableBridgeCommand`（默认 false）、`BridgeCommandArgs`（默认 `gtbox-g1`）。
  - `BridgeSessionGate` 构造命令处理器：`g1.echo`→`echo:<args>`；`g1.host_info`→`{"host_pid":...,"host_arch":"...","session_id":"..."}`；allowlist 仅这两项；未知命令 forbidden。
  - 握手成功判据：`stage=ok` + ping/capabilities/shutdown 均 ok +（启用桥时）command ok。
  - `G1HandshakeInfo` 增加 `CommandOk/CommandSkipped/CommandPayload`。
- CLI `inject-g1`：新增 `--bridge`、`--bridge-args <参数>`；JSON handshake 增加 command/commandSkipped/commandPayload；文本行增加 command；帮助/用法已更新（子命令数仍 47）。
- 安全性：命令仅白名单 `g1.echo`/`g1.host_info`，无任意 eval/内存读写；响应仍由会话 HMAC 保护；状态文件不含密钥。

## 3. 自测目标 bridge 冷/暖结果（`gtbox-cli inject-g1 --bridge --bridge-args ... --wait-exit --json`）

| 轮次 | 架构 | PID | ModuleBase | 握手 | commandPayload | 审计 | 目标退出 | 用时 |
|---|---|---|---|---|---|---|---|---|
| 冷 | x64 | 48252 | 0x63300000 | ping/capabilities/command/shutdown 全 true | `echo:round98-echo` | ping1/cap2/command3/shutdown4 全 ok | 0 | 384ms |
| 冷 | x86 | 25628 | 0x5A1B0000 | 全 true | `echo:round98-echo` | 4 条全 ok | 0 | 363ms |
| 暖 | x64 | 41916 | 0x5C2B0000 | 全 true | `echo:round98-warm` | command seq3 ok | 0 | 335ms |
| 暖 | x86 | 35604 | 0x5A1B0000 | 全 true | `echo:round98-warm` | command seq3 ok | 0 | 298ms |

证据：`cli-bridge-x64.out.txt`、`cli-bridge-x86.out.txt`、`cli-bridge-warm-x64.out.txt`、`cli-bridge-warm-x86.out.txt`。

## 4. 真实非保护目标 sayoko 验证

目标：`E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`（RGSS3 Player 3.0.0.1，VX Ace，x86/WOW64；本地单机、无保护/无联机/非「魔女」）。
基线（运行前完整 SHA-256 清单 `sayoko-manifest-before.json`）：**4086 文件 / 450,027,368 字节**；`Game.ini` `952eaadb…fa3c`、`Data\Scripts.rvdata2` `4dd08cc0…741c`、`Game.exe` `e5435c0e…8724`（与历史一致）；未改任何游戏文件/脚本，未安装字体/作弊脚本。

审计 harness `r241-g1-real-bridge\G1RealTargetProbe`：`G1Session.Launch`（`BootstrapDllPath=native\g1\bin\x86\gtbox_g1_bootstrap.dll`，`WaitForTargetExit=false`，`EnableBridgeCommand=true`，`BridgeCommandArgs=sayoko-round98`，`GracefulShutdownEvent=false`，`APPDATA`/`LOCALAPPDATA` 指向审计隔离目录）→ 等待真实主窗口 → 枚举进程模块 → `PostMessage(WM_CLOSE)` → 等待退出。

### 4.1 最终运行（`real-sayoko-run3.out.txt`、`real-run\real-sayoko-result.json`）
- 会话：`success=True stage=ok`；PID **31020**；moduleBase **0x5A1B0000**；injectionThreadId **19280**；`entryGateUsed=true`；注入 95ms；G1Session 总耗时 307ms（结果 ElapsedMs=287）。
- 握手：`stage=ok`、ping/capabilities/command/shutdown 均 true、`commandPayload=echo:sayoko-round98`、nativeElapsedMs=155、`stopEventSignaled=false`（真实目标不等待事件）。
- 审计：seq1 ping ok；seq2 capabilities ok；seq3 command ok；seq4 shutdown ok；`ShutdownRequested=true`；`RolledBack=false`。
- 归属：PID 31020、CreationFileTimeUtc=134429891462025047、ImagePath=`E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`、SessionId=1。
- 进程模块：`moduleFound=true`，真实进程模块列表含 `gtbox_g1_bootstrap.dll`（以及 `Game.exe`、`RGSS`/系统模块、WOW64 模块）。
- 窗口：`found=true`，hwnd=0x39F0B94，title=`Sayoko ~ The Summer we Wished Upon the Stars ~`，`responding=True`。
- 关闭：`WM_CLOSE` 后 `closedGracefully=true`、`exitCode=0`；`target.noResidual=true`。
- 断言：**27/27 PASS**，probe exit0。

### 4.2 目录与隔离数据校验
- 运行后 `sayoko-manifest-after.json` 与 before 逐文件比较（`sayoko-manifest-compare.json`）：**4086 → 4086 文件、450,027,368 → 450,027,368 字节，added=[] removed=[] changed=[]，same=true**；`Game.ini`/`Scripts.rvdata2`/`Game.exe` 哈希与基线一致。
- 隔离 `real-run\isolated-appdata`、`isolated-localappdata`：**0 文件**（真实 H/APPDATA 未被触碰）。
- 进程：`Game`/`GTBox`/`gtbox-cli`/`gtbox_g1_target` 均无残留。

### 4.3 踩坑记录
- run1：harness 误把仓库当产品布局（`BootstrapBaseDirectory=repo` → 解析 `G:\DeepSeek\GTBox\g1\x86\...` 不存在），`G1Session` 按设计快速失败 `MissingBootstrap`，**未启动进程**；改为显式 `native\g1\bin\x86\gtbox_g1_bootstrap.dll`。
- run2：真实注入/握手/桥/模块/窗口/关闭全部成功（PID 40424），仅 harness 在进程退出后再 `OpenProcess` 读退出码失败（`exitCode=-`）；改为 `WM_CLOSE` 前缓存句柄 + `GetExitCodeProcess` 后 run3 通过（exitCode=0）。
- 回归发现：以 locale hook 作为“不握手 payload”做 Round97 回滚回归时，locale hook 在目标工作目录（`native\g1\bin\x64`）生成了 `日本語_受領.txt` 测试回执文件；已清理，仓库无残留。后续回滚测试应给 `WorkingDirectory` 指定隔离目录或使用无副作用假 payload。

## 5. 回归结果

- **Round96 握手 harness**（`regression-round96.out.txt`）：默认未启用 bridge；x64 正确 PID 47304（3 条 ok）、x64 错误 PID 36104（ping unauthorized）、x86 正确 PID 47040（3 条 ok）、x86 错误 PID 1228（ping unauthorized），均 `ALL_SCENARIOS_PASS`，exit0。
- **Round97 生命周期 harness**（`regression-round97.out.txt`，G1Session 默认 bridge=false）：x64 优雅退出 PID 39688/308ms（stop=event/exit0）、x86 PID 20104/97ms（stop=event/exit0）、x64 超时回滚 PID 12024/1628ms（rolledBack）；`ALL_SCENARIOS_PASS`，exit0。
- 证明新增 command 桥为 opt-in，不破坏既有 3 步握手/3 条审计与 Round97 生命周期契约。

## 6. 构建产物（最终提交二进制）

构建命令同前；exit0，两架构无 `libunwind.dll` 导入（`g1-build.log`）。LLD 重链哈希非确定，以下为最终提交件：

| 产物 | 大小 | SHA-256 |
|---|---|---|
| `native/g1/bin/x64/gtbox_g1_bootstrap.dll` | 4,473,344 B | `b196d8b486a52046bf7c010846b1dea55b2540365e4e62544e4e9ac1caea09cb` |
| `native/g1/bin/x86/gtbox_g1_bootstrap.dll` | 4,214,272 B | `224f37f800de353e9ae70a2746256786f7fc142ff87540e4cef1ed1e8fd31fd6` |
| `native/g1/bin/x64/gtbox_g1_target.exe`（自测，不入库/不发布） | 4,468,736 B | `d6bdcb35cbf55ea71732dc6464a345a68dd240a7beb03e5494b9f08969490b46` |
| `native/g1/bin/x86/gtbox_g1_target.exe`（自测，不入库/不发布） | 4,213,248 B | `54ee78cd3d1577b8a3df4974f86de6beda0e00bff82a8834b4c7a4da14c410b0` |

## 7. 门禁与状态
- Debug selftest **1776/1776 PASS**（`selftest-debug-final\logs\selftest-20261229-114640.log`；本轮无新增 selftest；Round97 的 3 条 G1Session 断言仍通过）。
- 版本 **1.88.65**（六文件 bump；`publish.ps1` BOM 保持）；H 门禁/镜像见 §8。

## 8. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `43350a89`（1.88.65，最终 bootstrap x64 `b196d8b4…`/x86 `224f37f8…`）重建 publish+setup 成功（`publish.log`/`setup.log`）；发布包 `dist\GTBox-1.88.65-win-x64\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 与测试二进制一致。
- H 静默安装成功：`1.88.65+43350a8901fd14a8aac6be616955b3368a46616d`（GTBox/CLI 一致）；`H:\Game\Other\GTBox\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 哈希一致。
- H release selftest：**1775/1775 PASS**（`r241-g1-real-bridge\h-selftest\logs\selftest-20261229-115432.log`）。
- 安装版 H CLI + H 随包 bootstrap 自测 `inject-g1 --bridge --wait-exit --json`：
  - x64：PID **40780**，bootstrap=`H:\Game\Other\GTBox\g1\x64\gtbox_g1_bootstrap.dll`，moduleBase 0x63300000，tid 44060，注入 2953ms，`commandPayload=echo:h-round98`，审计 4 ok（seq1–4），`stopEventSignaled=true`，exit 0，`elapsedMs=3156`，exit code 0（`h-cli-bridge-x64.out.txt`）。
  - x86：PID **5652**，bootstrap=`H:\...\g1\x86\...`，moduleBase 0x5A1B0000，tid 27640，注入 2885ms，`commandPayload=echo:h-round98`，审计 4 ok，exit 0，`elapsedMs=3063`，exit code 0（`h-cli-bridge-x86.out.txt`）。
- 安装版 H CLI 对**真实 sayoko** 再验（`h-cli-real-sayoko.out.txt`、`h-real-run\h-real-sayoko-result.json`）：`inject-g1 --bridge --bridge-args h-sayoko-round98 --json`，使用 H 随包 x86 bootstrap、隔离 APPDATA/LOCALAPPDATA：PID **26480**，moduleBase **0x5A1B0000**，tid **39736**，注入 414ms/会话 623ms；握手 ping/capabilities/command(`echo:h-sayoko-round98`)/shutdown 全 true；审计 4 ok；真实窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`；`WM_CLOSE` 后 exit **0**、总 1.61s、无残留；运行后完整清单 `sayoko-manifest-after-h.json` 再次与基线逐文件一致（4086 文件/450,027,368 字节，`same=true`，`sayoko-manifest-compare-after-h.json`）；隔离 APPDATA/LOCALAPPDATA 0 文件。
- E 镜像 dist 保留 **1.88.61 / 62 / 63 / 64 / 65 五版**（按最近 5 版策略移除 `1.88.60` 的 Setup/zip/win-x64）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名。

## 9. 边界与下一步

- 真实目标验证为 **x86 VX Ace sayoko** 单轮；x64 真实目标未测（x64 仅有自测目标）；真实目标失败回滚未在真实游戏上验证（失败回滚仍在自测目标）。`g1.echo` 是受控桥命令往返（宿主 handler），**不是**引擎文本/Font Hook 或游戏作弊；未写游戏脚本/未改游戏文件。
- 真实目标中 `shutdown` 仅置位宿主 gate 并结束本次会话；bootstrap 常驻目标（无 detach/unload），真实游戏继续运行并由 `WM_CLOSE` 正常关闭。
- 下一步 Round99（T1 收尾）：补真实目标 x86 warm/重复轮与（如安全）真实目标超时回滚；评估 T1 完成判据（自有 DLL 注入可观测、认证 IPC、真实桥行为、失败回滚、干净退出、x64/x86 自测、真实非保护目标、未写脚本）并决定是否进入 T2 RGSS 注入稳定化；Round105 前准备第 3 次 GitHub 推送（G/E clean/ff/ls-remote）。
- 约束保持：仅单机离线自有游戏；未测「魔女」；未联机/反作弊/DRM；未复制闭源/GPL；未改真实 H/APPDATA；未 Release/签名/推送。

## 10. 证据文件清单

- 构建：`r241-g1-real-bridge\g1-build.log`、`cli-build.log`、`real-harness-build.log`
- 真实目标：`real-run\real-sayoko-result.json`、`real-sayoko-run1/2/3.out.txt`、`sayoko-manifest-before.json`、`sayoko-manifest-after.json`、`sayoko-manifest-compare.json`
- 自测 bridge：`cli-bridge-x64.out.txt`、`cli-bridge-x86.out.txt`、`cli-bridge-warm-x64.out.txt`、`cli-bridge-warm-x86.out.txt`
- 回归：`regression-round96.out.txt`、`regression-round97.out.txt`
