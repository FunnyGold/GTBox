# 真实慢启动 UTW 取消清理压力观测（#19 极冷/无进程期关闭）报告

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`（HEAD `f84434d5`，未改产品）；H 安装版 `H:\Game\Other\GTBox\GTBox.exe` = **1.87.45+588ddd58ab22559f26fb389a14abd800b3ebcb84**（SHA256 `47188540…`，只读）；任务 task-191。
**结论：不判 P0/P1 最终残留——两轮均无最终 UTW/GTBox 残留、主窗回前、游戏目录未被 GTBox 改；但确认 P1 风险：极冷取消后“幽灵”UTW 子进程可在宿主关闭后滞留约 20~51s（PID11752、27564），.NET Kill(true) 3s 超时、Win32 TerminateProcess fallback 在该创建卡住态返回 win32=5（Access Denied），延迟重扫的“已退出”与实际 CIM 存活矛盾，最终靠迟到 startTask 返回时清掉 PID27564（close+50.9s）。未改产品，仅新增 `tools\compat-utw-coldclose\` 与报告。**

## 1. 目标与脚本（真实游戏直接测试，不复制/不额外备份）
- 目标未试真实 UTW：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`（136,587,776B；同级 `UTW_Gothic.exe` 包装器未用；目录含 `Engine`、`UTW_Gothic\{Binaries,Content,Plugins,.sentry-native}`、`UTW_Gothic.pak/.ucas/.utoc` 等；`更新日志.txt` 为 0.5.0→0.5.2 修复说明）。`泽恩的房间`备用未用（其实际路径为 `…\泽恩的房间\UTW_Gothic\Binaries\Win64\…`，与任务里多一层 `PC\…` 不同，已核对）。
- 新 runner `tools\compat-utw-coldclose\run-utw-coldclose.ps1`（基于 `compat-corrupting-close\run-close-test.ps1` 改造，独立数据/证据在 `H:\File\DeepSeek\gtbox-audit-20261223\{data,home,evidence}\utw_kuro-h18745-r30a|r30b`；样本 engine=`generic`，未改 H 真实库数据）。
  - 用真实 H 安装版启动并 `UIA` 点击「注入运行」；到达 `-CloseAtSec` 后经真实 UIA「关闭」宿主按钮关闭；`-KeepObserving -ObserveAfterCloseSec 135` 使关闭后持续观测 ≥135s（不因早期满足条件提前退出）：反复 `Get-CimInstance Win32_Process` 取全部进程，再单独记录 `UTW_Gothic*`（Name 匹配）进程的 PID/PPID/名称/路径/命令行/Responding/线程/CPU/WS 与 H 主进程存活、主窗是否前台；after 快照在 finally 前记录；finally 只清本轮新出现的 `UTW_Gothic*` 与本轮 H，不碰其它进程。
  - `-DirAuditRoot` 对真实游戏目录做启动前/观测后文件清单（路径/大小/LastWriteTimeUtc）对比，记录 UTW 自写变化；不写游戏文件。
  - 仅观测/测试，未改产品源码（`git status` 仅新增 tools 目录与本报告）。
- 说明（r30a 过滤器瑕疵）：r30a 原始 samples 的 `utwProcs` 把命令行含 “UTW_Gothic” 字样的自身 DSH/PowerShell 父工具进程也算入（脚本初版匹配 Name/ExecutablePath/CommandLine）；已修正为只按 `Name ^UTW_Gothic` 或 `ExecutablePath` 匹配并用于 r30b。r30a 的 H 日志、关闭字段、after/finally、目录审计不受影响；UTW-only 记录由 `summarize.py` 对原始 `result.json.close.samples` 按 Name 重算并写入 `evidence\r30a-summary.json`（r30b 为修正后的干净 samples）。

## 2. Round r30a（真实极冷/无进程期关闭）——核心观测
### 2.1 时序（H 进程 PID 21800）
- 13:40:50.348 启动 H；13:40:55.951 UIA「注入运行」；宿主窗口 t+0.69s 出现（`GTBox · UTW Kuros Room 0.5.2 (Unreal Shipp…`）；H 数据日志 `[13:40:56] [接管检查] … 未命中 UTW_Gothic-Win64-Shipping.exe`、`启动前快照…根目录 0 个`。
- **关闭前快照（t≈10.08）：`04-before-close.processes.json` 只有 `GTBox.exe#21800`，没有任何 UTW 进程**；`关闭计划：到达 t+10.08s`（13:41:06.636）；**真实 UIA「关闭」动作 13:41:07.859（host-UIA-关闭 0x170DA4 sent=True）**。
- 关闭后 H 主进程 PID21800 保持存活（主窗 `GTBox — 游戏翻译工作台`），135.764s 观测结束仍 `appAlive=True`；finally 仅结束本轮 H（`killedGamePids=[]`、`killedAppPid=21800`）。

### 2.2 关闭后 UTW-only 进程时间线（源自 r30a 原始 samples 按 Name 重算；`r30a-summary.json`）
| close 后毫秒 | UTW-only 子进程 | 属性 |
|---|---|---|
| **625 ms ~ 19,650 ms**（18 个非空样本） | **PID 11752** | PPID=21800（本轮 H）；Name=`UTW_Gothic-Win64-Shipping.exe`；**ExecutablePath=null**；1 线程 / CPU=0s / WS=2.1MB / Responding=True；CommandLine=`"…\Win64\UTW_Gothic-Win64-Shipping.exe"` |
| **20,791 ms ~ 49,903 ms**（28 个非空样本） | **PID 27564** | PPID=21800（本轮 H）；同 exe；**ExecutablePath=null**；1 线程 / CPU=0s / WS=2.1MB / Responding=True；CommandLine 为 exe 路径（尾随空格） |
| **50,908 ms 起 ~ 135,764 ms 结束** | 无 | 所有 120 个 sample 的 `nonMainFgSamples=0`、`hostDeadSamples=0`（主窗全程前台，H 存活）；after（13:43:24，关闭 +136.2s）无 UTW 进程、`residualGameProcesses=[]`、`namedGameProcesses=[]`、`oldHostWindowsAlive=[]`；finally 未杀任何游戏进程。 |
- 关闭指标：`hostGoneMs=625`、`mainForegroundMs=625`、`returnedToMain=True`；`gameGoneMs=623` 是 Get-OurGameProcesses（按可读 ExecutablePath）在路径为空时漏检造成的假早值，**`actualGameGoneMs=50,893`** 才是按 exe 名/路径核对的实际最后存活时刻；两者均记录在 result.json。
- 游戏目录审计：before 44 个文件、after 44 个，`changedCount=0 removedCount=0`（这轮取消发生在 UTW 自写缓存前，无新改文件）。

### 2.3 H 数据日志原文（`evidence\gtbox-r30a-final.log`）
```
[13:40:56] INFO  [接管检查] … 未命中 UTW_Gothic-Win64-Shipping.exe
[13:40:56] INFO  [启动器追踪] 启动前快照…位于游戏根目录 0 个…
[13:41:08] WARN  启动中取消/超时：结束本次仍在创建的进程 PID=11752
[13:41:11] WARN  PID=11752 Process.Kill(true) 后 WaitForExit(3000) 超时未退出，尝试 Win32 TerminateProcess fallback（需核验创建时间）
[13:41:11] WARN  立即/超时清理：PID=11752 终止失败或超时（Process.Kill(true) 后 WaitForExit(3000) 超时未退出；TerminateProcess 失败（win32=5））
[13:41:12] WARN  启动中取消/超时（延迟重扫）：结束仍归属本次启动的子进程 PID=11752（父 PID=21800）
[13:41:12] WARN  延迟重扫：PID=11752 已结束（已退出）
[13:41:57] WARN  启动被取消后启动任务迟到返回：已结束该迟到进程（PID=-1）
```
- **解读与矛盾点**：
  1. 取消后立即清理确实命中 PID11752；`Process.Kill(true)` 后 `WaitForExit(3000)` 超时（约 13:41:08→13:41:11 阻塞 3s），Win32 fallback `TerminateProcess` 返回 **win32=5（Access Denied）** → 立即清理记失败（与 Round25 合成挂起进程成功不同，真实“卡创建”UTW 进程不允许终止）。
  2. 延迟 800ms 重扫日志称 PID11752“已结束（已退出）”（`KillOwnedProcessNow` 入口 `p.HasExited` 为真），但 CIM 采样显示 PID11752 仍存在到 close+19.65s（约 13:41:27.5）→ **HasExited/日志“已退出”与系统进程表存活矛盾**（可能是终止挂起/进程表回收延迟或 .NET HasExited 状态误判）；不能把该日志当作实际已清理。
  3. 约 close+20.8s 又出现第二个迟到 UTW 子进程 PID27564（同为 PPID=21800 H、path=null、1 线程/CPU0/WS2.1MB），存活到 close+49.9s；H `[13:41:57]` 迟到 startTask 返回时被 continuation 杀掉。**`PID=-1` 是 continuation 先 `late.Dispose()` 再 `SafePid(late)` 的日志瑕疵**（不是没杀到 PID 或杀错；PID27564 在日志后样本消失）。
  4. 最终在 close+50.9s 后无 UTW 进程，135s 观测结束 residual 0；主窗 625ms 即回前且全程保持前台（120/120 sample）。

## 3. Round r30b（第二轮：UTW 已有缓存，进程快速出现/嵌入中关闭）
- r30a 的极冷创建尝试使 UTW 部分初始化；r30b 使用修正过滤器的 runner、同样 `-CloseAtSec 8` 真实 H1.87.45（H PID22412）：
  - 游戏进程 **PID12832**（真实路径，PPID=22412）于 **t+0.74s** 出现；`UnrealWindow` 全屏窗 t+5.65s 出现（1920×1080）；H 降级为窗口 1536×864@(192,108) 并于 **t+9.72s** 检测到嵌入（`embedded.atSec=9.72`，子窗 rect 520,248,1536,864 / client 1536×864 aspect=1.7778）。故到 t≈9.72s 时已不是“无进程占位期”，本轮关闭发生在已检测嵌入/加载中。
  - 真实 UIA 关闭 13:46:09.567；H 数据日志 `[13:46:15] INFO 会话进程未响应关闭请求，强制结束进程树 PID=12832`（EndLaunchedProcess 礼貌宽限 2.5s 后强制 Kill(true) 成功，无 fallback 行）。
  - UTW-only 样本（修正后的干净 samples，`r30b-summary.json`）：PID12832 在 close+928ms（线程73/CPU84.47s/WS2472.7MB/Responding=True）→ +2454ms（CPU101.8s/WS2896.4MB）→ +4532ms（CPU127.34s/WS2983.7MB）→ +5739ms（CPU137.77s/WS2897.3MB）→ +6767ms（线程1/CPU140.25s/WS1341MB）仍存活；+8519ms 起 `[]` 无 UTW。共 5 个非空样本 / 81 样本。
  - 关闭指标：**gameGoneMs=7756、actualGameGoneMs=7740、hostGoneMs=7756、mainForegroundMs=7756、returnedToMain=True**；观测 135.762s；`nonMainFgSamples=5`（close+928~6767ms 游戏退出过程中主窗未置前，+7756ms 起恢复并在其余样本保持前台）；`hostDeadSamples=0`；after 无 UTW/无 residual；finally `killedGamePids=[]`、`killedAppPid=22412`。
  - 游戏目录审计：before 44 / after 44，**changedCount=4、removedCount=3**，均为 UTW 自己的 `.sentry-native` 遥测目录轮换：修改 `UTW_Gothic\.sentry-native\settings.dat`（40B）；新增 `…\8b98d5d3-99f5-497a-2130-bff05d4b1d1f.run\{__sentry-breadcrumb1,__sentry-breadcrumb2(0B),__sentry-event(306B)}`；移除了旧 `…\89a30d9d-7dac-4da6-9e1e-6c22eb55de79.run\` 三个同名文件（清单完整在 `r30b-summary.json.dirAudit`）。非 GTBox 编辑游戏；未修改/删除游戏 exe/pak。

## 4. 结论、级别与建议（未改产品）
- **r30a 最终无残留**：close+50.9s 后至 135.8s 观测结束、after、finally 均无 UTW 进程；H PID21800 保持存活；主窗 625ms 回前且 120/120 样本前台；目录未改。**不判 P0**。
- **P1 风险（如实记录，已即时消息 lead）**：
  1. 极冷取消后“幽灵”UTW 子进程可滞后 20~50s 存在（PID11752 约 20s、PID27564 约 29s；最后清除在 close+50.9s）。期间它们是 H 的子进程（PPID=H），H 主窗正常；若用户此时查看任务管理器或再次启动同 exe，会有额外 UTW 进程/初始化竞争风险。
  2. 对“卡在创建早期”的进程：`Process.Kill(true)` + `WaitForExit(3000)` 超时，Win32 fallback `OpenProcess/TerminateProcess` 返回 **win32=5（Access Denied）**；Round25 的 fallback 仅对已创建可打开进程（含挂起态）有效，不保证此态可杀。异常/超时已按产品日志明确记录（不再吞）。
  3. 延迟重扫日志“已退出（已退出）”与 CIM 实际存活到 +19.65s 矛盾，清理判定不应仅依赖 `Process.HasExited`；且迟到任务日志 `PID=-1` 源于 Dispose 后读取 PID（日志瑕疵，建议先取 PID 再 Dispose）。
- **建议（未验证、需先报 lead/另行任务）**：
  - 取消后不要只有“立即 + 800ms”两次重扫：在 `startTask` 未完成期间定期重扫（如每 2s）直至 startTask 完成/取消任务结束；仍只用快照外+Name/PPID（或路径）归属，避免误杀 explorer 重启。
  - 迟到 continuation 杀死后用实测 CIM/进程存在性确认并记录实际 PID（在 Dispose 前取 PID）。
  - 可研究 Job Object（CreateJobObject/AssignProcessToJobObject/KILL_ON_JOB_CLOSE）或对 TerminateProcess 失败重试，但 win32=5 是创建卡住态内核访问拒绝，需另行验证，不能靠盲目重试或按名批量杀。
- 未验/限制：两轮均真实 H1.87.45，未改产品、未 commit/push/Release/签名、未联网、未动 H 真实库数据；r30b 因 r30a 已部分初始化而热启，不再是无进程取消；本轮没有测试启动中已出现但未嵌入关闭的单独轮次（r30b 已检测嵌入，属嵌入后/加载中关闭）；`rtl` 未测试备份/其它引擎无关。最终收尾核对无 GTBox/UTW 残留进程。

## 5. 证据索引（小文本在仓库 `tools\compat-utw-coldclose\evidence\`）
- runner：`tools\compat-utw-coldclose\run-utw-coldclose.ps1`；摘要生成 `summarize.py`。
- `out-r30a.log`、`out-r30b.log`（真实 H 启动/UIA注入/关闭/观测/最终结果完整日志）；`gtbox-r30a-final.log`、`gtbox-r30b-final.log`（H 数据日志）；`timeline-r30a.txt`、`timeline-r30b.txt`；`r30a-summary.json`（按 Name 重算的 UTW-only 时间线/关闭/after/finally/目录审计）、`r30b-summary.json`。
- 外部完整 audit 证据：`H:\File\DeepSeek\gtbox-audit-20261223\evidence\utw_kuro-h18745-r30a\result.json`（raw samples 含自身工具进程噪声，按 Name 筛 UTW 见 r30a-summary）、`…\utw_kuro-h18745-r30b\result.json`；对应 `data/utw_kuro-h18745-r30a|r30b`、`home/…`。
- 未修改 `tools\compat-corrupting-close` 等已提交工具；仅新增 `tools\compat-utw-coldclose` 与本报告。
