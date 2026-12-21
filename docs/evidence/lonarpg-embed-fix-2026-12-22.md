# LonaRPG 嵌入间歇停滞修复尝试（VX Ace 预嵌入 12s + rect/style 稳定 2s）：候选未通过、已回退（H 1.87.28，2026-12-22）

> 子任务 task-119（lonarpg-loading-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main 38cf2a3`（1.87.28 clean；H 已装 1.87.28+c290582）。**候选代码曾改 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 与 `src\GTBox.App\SelfTest.EmbedDisplay.cs`；因真机复测未通过，已于 05:28 按 lead 指示 `git checkout --` 回退到 HEAD，`git diff HEAD -- 两文件` 为空。未改版本/Release/签名/未 commit/push/未联网/未碰 H 真实数据或游戏原件。** 本任务保留物：调查/回归脚本 `tools\compat-lonarpg\*`、隔离构建与证据 `gtbox-compat-20261221\lonarpg\`、本报告。

## 1. 结论（先看这里）

| 项 | 结论 |
|---|---|
| 候选实现 | `NativeEmbedSession.StartAsync` 中 VX Ace 分支不再 `Task.Delay(6000)`，改为 `WaitVxAceWindowStableAsync`：从检测到主窗口起每 250ms 采样 `GetWindowRect + GWL_STYLE + GWL_EXSTYLE`；**窗口出现后至少 12s 且 rect/style 连续稳定 ≥2s** 才返回给宿主 `Embed`；期间任何 rect/style 变化重置稳定计时（新增 `VxAcePreEmbedMinWait=12s`、`VxAcePreEmbedStableFor=2s`、`IsVxAcePreEmbedReady` 纯函数 + `shortcut:` 注释）。`NativeHostWindow.xaml.cs` 无需改。 |
| 自测 | 在隔离 Debug 构建（38cf2a3 + 候选；`app\fix-debug`）追加 2 条 `SelfTest.EmbedDisplay.cs` 断言（12s/2s 常量；11.99s、稳定 1.99s、刚重置稳定 1.0s 均不就绪；12s+2s 与 13.5s+2s 就绪），两条在 selftest 日志中均 `[PASS]`。**实际结果：通过 1453 / 1453，全部通过，55.3s**（任务给基线 1452；本候选 Debug 实测总数 1453，未将差额冒充为 1452）。 |
| 真机 Lona（候选版 Debug，干净/等价副本，默认未设 `GTBOX_RGSS_INJECT`） | **未通过。完成 4 轮（fix-r1~r4）0 轮到标题；第 5 轮 fix-r5 部分至 t62 仍 LOADING，按 lead 05:27 停止测试指示中止，r6 未跑。** r1/r2/r4 为停滞：CPU 分别停在 **0.75 / 0.69 / 0.77s**、WS **35.5 / 35.1 / 39.1MB**，贯穿 t20~t90 不再推进；r3 为极慢爬行：CPU 0.84→4.64s、WS 43→94MB，t90 仍 LOADING（未到标题）；r5 部分：t62 LOADING、CPU 2.44s/WS约96MB。 |
| 历史对照 | 修复前 H1.87.27：default1 默认 **t+60.5 到标题并稳定到 t300**；default2（显式 `GTBOX_RGSS_INJECT=0`）停滞 CPU1.34s/WS40.6MB、t180 仍 LOADING（2 轮 1 成 1 停滞，见 `docs\evidence\lonarpg-loading-2026-12-22.md`）。**12s 候选 4 完成轮全失败（0/4），无改善、反而更差 → 候选不采纳，代码已回退。** |
| 本轮新裸启对照 | `bare-1`（04:03）：t+59.7 首次亮标题（luma61.67/colors287）。`bare-2`（05:20，同系统负载下）：**t+50.37 已到标题**（luma61.93/colors285），t66 OCR 完整标题菜单。**Bare 2/2 均成功到标题。** |
| 根因认识修正 | 本轮启动期高频监测发现 **LonaRPG 正常启动也存在 6~21s 的“早期静默期”**：`bare-2` 窗口 t0.02 出现(550×445)→t7.49 变 640×360，此后 CPU 从 0.64s 缓慢到 t17.21 仅 0.69s、WS≈35–36MB；**t21.31 游戏自行把顶层窗切成 1926×1100 无边框全屏（style 0x14000000）后 CPU/内存/IO 才快速拉升**，最终 t50.37 到标题。而候选的“rect/style 稳定 ≥2s”把这段完全正常的静默期误判为就绪（日志见 `预嵌入等待 12.x s（rect/style 已稳定 5.3~9.6s）: 637,345,646,389|14CA0000|100`），在 t12~13s 就 `SetParent/WS_CHILD/MoveWindow` 嵌入 → 游戏停在极早期（冻结或慢爬），无法进入后续加速/全屏切换。**原“固定 6s 撞 t6.5 全屏切换”假设只解释了部分；真正风险是嵌入落在早期静默期内，而静默期长度受系统负载/并发影响在 6~21s 间波动；因此固定 12s + 几何稳定条件不足且不可靠。** 为何嵌入静默期会导致冻结/慢爬（是 FullScreenPlus 依赖顶层窗/前台激活，还是其它）未取得线程栈，未钉死。 |

## 2. 候选代码改动（已回退，记录以便复核）
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（回退前 diff 约 +51/-7）：
  - `if (game.EngineId == "vxace")` 分支：`await Task.Delay(6000, ct);` → `await WaitVxAceWindowStableAsync(gameHwnd, proc, ct);`（其后原有 `proc.HasExited` / `IsWindow` 检查与异常文案不变）。
  - 新增 `internal static readonly TimeSpan VxAcePreEmbedMinWait = 12s`、`VxAcePreEmbedStableFor = 2s`、`private VxAcePreEmbedPoll = 250ms`、`internal static bool IsVxAcePreEmbedReady(TimeSpan elapsed, TimeSpan stableFor)`、`WaitVxAceWindowStableAsync`（每 250ms 取 `WindowSig=rect|style|exstyle`，变化则 `stableSince=now`，满足 `elapsed>=12s && elapsed-stableSince>=2s` 才返回并 `Log.Info("RGSS VX Ace 预嵌入等待 …")`）、`WindowSig(IntPtr)`；注释含 `// shortcut: 仅凭 rect/style 稳定判定就绪，若引擎在 12s 后仍延迟改窗，需换引擎侧就绪信号或按游戏放长等待。`
- `src\GTBox.App\SelfTest.EmbedDisplay.cs`（回退前 +15/-1）：`TestEmbedDisplay()` 末尾新增 2 条 `Check`（`内嵌尺寸：VX Ace 预嵌入等待 12s、rect/style 稳定 2s`、`内嵌尺寸：VX Ace 预嵌入不足 12s 或刚发生窗口变化（稳定<2s）不嵌入`）。
- **回退状态**：`git diff HEAD -- src/GTBox.Core/Runtime/NativeEmbedSession.cs src/GTBox.App/SelfTest.EmbedDisplay.cs` 为空（exit 0），两文件与 HEAD 38cf2a3 完全一致；工作树仅剩 `tools\compat-lonarpg\` 的脚本修改/新增与报告未跟踪，不触其它文件。候选改动未提交、不会进入 1.87.28。

## 3. 真机轮次证据（Debug 候选构建 `lonarpg\app\fix-debug\GTBox.exe`：1.87.28+38cf2a3，SHA256 多文件构建；ProductVersion `1.87.28+38cf2a3…` 实测见 `host-fix-r*\00-executable.json`）
每轮：`games\lona-fix` 从只读 `games\baseline` 用 `robocopy /MIR /IT /FFT` 还原（差异文件仅 2 个 UserData ini，<1s；该机制已核对与 baseline 哈希一致），独立 `data\host-fix-rN`、`home\host-fix-rN`、`evidence\host-fix-rN`；`run-host.ps1` 点击宿主「注入运行」；`monitor.ps1 -Interval 1.5` 从 app 启动早期记录游戏进程 CPU/WS。

| 轮次 | 实际嵌入时刻(click后) | 等待日志（GTBox log） | 游戏CPU/WS轨迹（monitor/各stage） | 宿主整窗与子窗证据 | 关闭/残留 |
|---|---|---|---|---|---|
| fix-r1 | t+13.26s | 等待 12.2s（rect/style 已稳定 5.3s）`637,345,646,389|14CA0000|100` | t20 cpu0.75/WS35.5MB→t40 0.75/35.6→t55 0.75/35.6→t90 0.77/35.5（**冻结**） | 宿主 OCR 全程 `LonaRPG … LOADING …`（t20/40/55/62/70/80/90），宿主 luma≈41.9；子窗 luma2.19/colors35 直至 t80；t90 子窗直采被并行桌面窗口（其它游戏文字）污染，忽略 | gameGone 407ms/host 409ms/mainFg 1032ms/残留0 |
| fix-r2 | t+13.04s | 等待 12.0s（已稳定 7.3s）`637,345,646,389|14CA0000|100` | t20 cpu0.69/WS35.1→t40 0.69/35.1→t55 0.69/35.1（**冻结**） | 宿主 OCR 全程 `LonaRPG … LOADING …`（t20/40/55…）；因 lead 05:27 前提前中止轮次编排，本机 r2 的 result.json 未写出，证据为该轮 `host-fix-r2.console.txt` 与 `data\host-fix-r2\logs\*.log` | 由中止后进程清查确认无本任务残留（r2 进程已被清理）；无正常关闭计时 |
| fix-r3 | t+12.83s | 等待 12.1s（已稳定 9.6s）`637,345,646,389|14CA0000|100` | 启动期 monitor：click+8.4s 时 cpu0.70/WS35.6；嵌入后 cpu0.81→0.84(t20)→1.27(t40)→2.41(t55)→2.69(t70)→3.25(t80)→3.92(t89.9) ; WS 43.2(t20)→82.7(t40)→89.8(t55)→98.7(t70)→93.9(t90)（**极慢爬行**，非冻结） | 宿主 OCR 全程 LOADING（t20/40/55/62/70/80/90：`SCRIPT LIST`→`CHS`→`EPC`）；t55 子窗直采污染为其它 GTBox UI，其余干净子窗 luma0.76~0.86/colors约54；控制台可见游戏 stdout 继续打印 `LoadUp F11 …`、`load_lona_effect_from_hash - name=…` 等脚本/数据加载日志 | gameGone 640ms/host 643ms/mainFg 643ms/残留0 |
| fix-r4 | t+13.00s | 等待 12.1s（已稳定 9.1s）`637,345,646,389|14CA0000|100` | 启动期 monitor：click+2.1s cpu0.33/WS19.5→+4.5s 0.56/35.4→+7s 0.67/36.4→+11.1s 0.70/38.4→t20 0.75/39.1→t40~90 **0.77/39.1MB 恒定（冻结）** | 宿主整窗 OCR t20/40/55/62/70/80/90 全 `LonaRPG … LOADING … SCRIPT LIST`，宿主 luma 40.77/colors约72；子窗直采 t20~t90 均 luma0.87/colors约54 + `LOADING…SCRIPT LIST` | gameGone 412ms/host 414ms/mainFg 414ms/残留0 |
| fix-r5（部分，未跑完） | t+13.42s（05:27:42） | 轮次进行中；05:27:19启动，按lead指令约05:28:35清除，未及生成 result/log 摘要 | 启动期 monitor 到 05:28:32：cpu 最早 1.16s/WS83MB(t20)→t约65s cpu2.44s/WS96.4MB（**慢爬行**） | t20/t40/t62 宿主 OCR 仍 `LonaRPG … LOADING`；控制台显示 `LoadUp`/`load_lona_effect_from_hash - name=BasicNormal/BasicHeavy/BasicControl` 持续打印至 05:28:33；未到标题 | 按 lead 停止指令由本任务进程清查结束并确认无残留 |

- 轮次编排/监视脚本：`tools\compat-lonarpg\run-lona-fix-rounds.ps1`（每轮还原副本、Start-Process 启 run-host + monitor，独立数据/证据）；r1/r2 用旧版直接调用 `& run-host.ps1 *> console`，r3~r5 用 Start-Process 重定向（r3~r5 中游戏 stdout 被写入 console 文件，不影响冻结判定；r1/r2/r4 为典型冻结，r3/r5 为慢爬，两种失败形态均未到标题）。
- 原始证据目录：`lonarpg\evidence\host-fix-r1…r5\`（r1/r3/r4 有 result.json；r3/r4/r5 有 monitor.csv；各轮有 `03-t*.png/.geometry.json`、data-logs；r5 被外部中止无 result.json）、`lonarpg\evidence\rounds-fix-r4-6.txt`、`host-fix-r*.console.txt`；v1 旧对照见上一份报告。

### 3.1 新的裸启动对照 `bare-2`（05:20，同负载，`evidence\bare-2\`）
- 05:20:13.930 启动 `games\lona-fix\Game.exe`（先已从 baseline 还原）。
- t0.02s WIN-FIRST `550×445 client544×416 style0x14CA0000`；t~3.1s 首截图（WinProbe.Capture 激活/置顶）已有画面 luma25.68；**t7.49s WIN-CHANGE→`646×389 client640×360 style0x14CA0000`，cpu0.64s WS36MB**；t10.82 cpu0.66/35.3MB；t14.09 cpu0.67/35.6；t17.21 cpu0.69/36.1 luma3.46（深色 LOADING）；**t21.31s WIN-CHANGE→`1926×1100 style0x14000000`，cpu1.92s WS90.4MB IO读6.8MB**；t24.2 cpu3.3/93.4；t27.07 4.59/100.9；t29.97 7.2/107.5 IO39.2MB；t32.87 luma0.78 OCR `LOADING LONA PORTRAIT`；t44.43 cpu9.31/131.6；t47.33 cpu12.0/307.3MB；**t50.37 FIRST bright luma61.93/colors285（首到标题画面）**；t57.34 cpu20.3/346.8MB；t66.01 luma63.5/colors257 OCR 标题菜单（`MODS B0.10.4.1…`）；t92.26 cpu39.03/347.1MB 仍标题响应；probe 95s 结束并清理裸进程（pid 53640 自然退出/已无残留）。
- `bare-1`（04:03）已如上：t59.7 首亮、t70 OCR 标题菜单。
- 解读：bare-2 的 t7.49~21.31 是**正常静默期**（约 14s），随后游戏自己变全屏并加速；候选版却在这一段（t12~13）嵌入，误把 640×360 已稳定 5~10s 当成就绪。故 **“必须等游戏离开静默期（CPU 活动度持续上升/窗口自切全屏/更明确就绪信号）后再嵌入，或整段加载保持外部窗”** 才是下一步方向；固定等待 12s 不行。

## 4. 回归与自测
- **selftest（候选 Debug 构建）**：`tools\compat-lonarpg\run-selftest.ps1` → `lonarpg\app\fix-debug\GTBox.exe --selftest`，独立 `GTBOX_DATA_DIR/APPDATA/TEMP` 在 `lonarpg\selftest-fix`，`tests` 只读 junction 仓库 `tests`。结果 **通过 1453 / 1453，全部通过，55.5s**（日志 `lonarpg\evidence\selftest-fix.out.txt`、`selftest-fix\data\logs\selftest-20261222-050607.log`）。两条新增断言均 PASS：`内嵌尺寸：VX Ace 预嵌入等待 12s、rect/style 稳定 2s — 12s / 2s`、`内嵌尺寸：VX Ace 预嵌入不足 12s 或刚发生窗口变化（稳定<2s）不嵌入 — 边界 12s+2s`。任务给基线 1452，实际本构建总数 1453（已如实记录，不凑数）。
- **rux / sayoko / HeNTeRia / Mogitate 回归**：**未执行**。原因：候选 Lona 4 个完成轮全部失败，lead 05:27 指示立即停止测试、回退并让出桌面给 library 并发验证；脚本 `tools\compat-lonarpg\run-fix-regressions.ps1` 已准备（目标 `vxace-black\games\{rux,sayoko,hent,mogitate}`，修正版 Debug 构建，参数 `-ExePath... -WaitSec 44 -SampleOffsets 18,27,36`），但未运行，故**不声称候选对其他引擎无影响**；由于两产品文件已完全回退到 HEAD 38cf2a3（即 lead 已交付验证的 1.87.28 基线），回退后无需也不宣称新的回归结论。后续若采用新方案必须重新跑这些回归。
- 候选 Debug 构建与证据在 `lonarpg\app\fix-debug`、`evidence\...`；回退后未重新构建/安装 H（未改 H 安装）。

## 5. 建议（未实现/未验证）
1. **不要上线“固定 12s + rect/style 稳定 2s”候选**（本报告结论：4/4 失败且劣于旧 6s 的 1/2，但两者都不可靠）。已在 H1.87.28 树回退，维持 lead 当前 1.87.28 HEAD。
2. 下一步若继续攻 P0：用 **CPU 活动度就绪**替代纯几何稳定——在 `WaitVxAceWindowStableAsync` 里读 `proc.TotalProcessorTime`，要求“最近 ~2s CPU 增量 ≥ 约 0.4~0.5s（≥20~25% 单核）且窗口/样式稳定”后再嵌入（bare-2 在 t21.3 后满足；default1 在早期快速启动时约 5~10s 即可满足）；需给慢机/长静默期上限并处理超时回退，且要做多轮 A/B（含 bare 对照、至少 6~8 轮）。或更保守：对 LonaRPG 这类大工程首启保持独立窗/不自动嵌入直到标题后再嵌入（需 UX 决策）。两者都未实现/未真机验证。
3. 增加宿主诊断日志（游戏 PID、嵌入时 game CPU 累计/WS、窗口 rect/style、是否曾处于静默）便于持续监测；对嵌入后长时间 LOADING 且 CPU 增量≈0 提供“独立窗口重试/Detach”兜底，不把它当已修复。
4. `run-host.ps1` 的候选验证注意：并行桌面其它 GTBox 窗口会污染子窗屏幕直采的 `gamePixels/gameOcr`（r1 t90、r3 t55 已见）；判定以宿主整窗 OCR/Lona 专属文本 + 游戏进程 CPU/WS 轨迹为准，或使用 `crop-host.ps1` 从宿主整窗截图裁切。

## 6. 未验 / 限制
- 候选 Lona 完成轮 **4 轮（r1~r4）**，第5轮部分（r5，按 lead 指令于 t62 左右中止），未达任务要求的 6~8 完整轮；追加轮次因外部停止测试指令未进行。r1/r2/r4 冻结、r3/r5 慢爬未到标题；r5/r2 无 result.json（外部中止/未写完），使用 console/log/monitor 证据。
- 启动期 monitor 在 r1/r2 未启用（r1/r2 为事后 console stage CPU 值 0.75/0.69 恒定）；r3/r4/r5 有 monitor.csv 证实静默/爬行轨迹；bare-2 显示同等静默期可正常到标题。
- 回归未执行（见 §4）；`GTBOX_RGSS_INJECT=1` 未测；未使用调试器抓取停滞线程栈，阻塞函数未钉死；r3/r5 控制台 stdout 暴露是否影响速度未单独隔离验证（r1/r2/r4 冻结与 stdout 无关）。
- 所有证据在本任务隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\`；H 真实数据/原件未写；清理复查 `lonarpg` 下无任何本任务 Game/GTBox/run-host/monitor 进程残留（05:30 复查 0；host 上其它 agent 的 GTBox 未触碰）。

## 7. Ponytail 回执
- 已先调用 `skill ponytail` 并遵循：读 `NativeEmbedSession.StartAsync` 调用方（仅 `NativeHostWindow`）、抽纯函数加 2 条最小 `Check`、无无关抽象、写 `shortcut:` 注释、回执见下。
- **回执**：候选实现约 51 行产品改动 + 2 条自测断言；真机 A/B 未通过（0/4 完成轮成功，历史 1/2），故按保守原则**不宣称修复、不保留候选代码**，已回退到 HEAD；未做回归（外部停止指令），若后续采用 §5 新方案需完整回归与多轮 A/B。风险：LonaRPG 间歇性启动失败/极慢仍存在于 H1.87.28（P0 未关闭），用户可能仍遇到 LOADING 长时间不进入标题。
