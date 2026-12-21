# LonaRPG 嵌入间歇停滞 P0 再试（Round7）：动态窗口/CPU 就绪判据 + 预嵌入前台激活——未达可靠成功、已回退（H 1.87.29，2026-12-22）

> 子任务 task-129（lonarpg-loading-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main 577b114`（1.87.29 clean；H 已装 1.87.29+fc08fd9）。**候选曾改 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+前台激活）与 `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+3 条断言）；因真机可靠性不足（未达 ≥5/5 或 6/6 到标题），已于 07:03 停止测试并 `git checkout --` 回退两产品文件到 HEAD，`git diff HEAD -- 两文件` 为空。** 未改版本/Release/签名/未 commit/push/联网，未碰 H 真实数据/原件；每轮结束确认本任务无 Game/GTBox 残留。仅保留 `tools\compat-lonarpg\*` 脚本、隔离构建/证据 `gtbox-compat-20261221\lonarpg\` 与本报告。

## 1. 结论（先看这里）

| 项 | 结果 |
|---|---|
| 最终裁定 | **不采纳、已回退**。动态就绪判据 + 预嵌入前台激活在真机上有成功案例（fix2b-r1/r2、fix2c-r1 到标题，nudge 诊断 r4 到标题），但**复现不稳定**：整体 fix2 三变体完成轮统计 **3/8 到标题**（无激活 0/3；首次激活 2/3；每 tick 激活 1/2），未达 lead 要求 ≥5/5 或 6/6；且存在慢爬/超时路径仍 LOADING。按约定不宣称修好、不留候选代码。 |
| 判据实现（已回退） | `NativeEmbedSession.cs`：VX Ace 不再固定 6s/12s：`VxAceBaseWait=6s` 基线之后继续等，满足任一条件才嵌入：**①窗口宽 ≥1000（自切大窗）且 rect/style 连续稳定 ≥2s；②游戏进程 `TotalProcessorTime` 连续 ≥2s ≥20% 单核（1s 滑窗，每 250ms 采样/5 样本队列）；③VxAceMaxWait=32s 超时保底**。期间每 250ms `BringGameToFront(hwnd)`（`AttachThreadInput+SetForegroundWindow+BringWindowToTop`，必要时 `ShowWindow(SW_RESTORE)`）把游戏顶层窗置前——这是本轮定位出的关键额外条件。`NativeHostWindow.xaml.cs` 未改。 |
| 自测 | 候选隔离 Debug 构建（`app\fix2-debug`，1.87.29+577b114）：新增 3 条 `SelfTest.EmbedDisplay.cs` 断言覆盖常量、6s/12s 小窗静默不嵌、大窗未稳 2s 不嵌、CPU 活跃/大窗稳定/32s 保底。**实际通过 1470 / 1470（全部通过，49.9s）**，3 条新断言均 `[PASS]`（任务称当前约 1468；实际总数 1470，已如实记录）。回退后未重跑 selftest（HEAD 未改）。 |
| 关键根因新发现 | **H 启动游戏后若把游戏窗口一直压在后台（宿主窗口在前台），LonaRPG 会停在早期 646×389/640×360 小窗静默期**：不自行切 1926×1100、不持续高 CPU；32s 后即便超时嵌入也多冻结/慢爬。**若在预嵌入等待期间持续把游戏顶层窗带到前台（每 ~0.25–0.5s 激活）**，游戏会在 t≈19–21s 自行切为全屏大窗（style 变化 0x14CA0000→0x14000000，rect≈-3,-15,1926,1100），随后加载可见加速。仅激活一次（或仅在前台不等于 hwnd 时激活）不够稳定：fix2b（首次置前）2/3 成功、fix2c（每 tick 无条件置前）1/2 成功；**在判据触发时 `cpu活跃=True` 的两轮（fix2b-r2、fix2c-r1）均快速到标题（t92–98）**；`cpu活跃=False` 时不稳定（nudge r4 最终到标题但慢至 t105；fix2c-r2 至 t112 仍 LOADING 慢爬；fix2b-r3 超时路径失败）。 |
| 裸启对照 | `bare-1`（04:03）t+59.7 首亮 luma61.67/colors287；`bare-2`（05:20）t+50.37 luma61.93/colors285（早静默期 t7.5~21.3 后自切大窗）；`bare-3`（06:39，当前负载下）**t+31.41 首亮 luma62.35/colors283**。裸启 3/3 到标题，说明环境本身能正常启动。 |
| 回归 | rux/sayoko/HeNTeRia/Mogitate **未执行**：候选未通过 Lona 可靠性门槛并已回退，按 lead 尽早结论指示不再占用桌面做回归。`tools\compat-lonarpg\run-fix-regressions.ps1` 已备未跑；回退后产品代码等同 lead 已验证的 1.87.29 HEAD。 |

## 2. 真机轮次明细（隔离 Debug 构建；独立 data/home/evidence；`lona-fix` 每轮从 `games\baseline` robocopy /MIR /IT /FFT 还原；默认未设 `GTBOX_RGSS_INJECT`）

> 说明：标题判定以宿主/子窗 OCR 出现 LonaRPG 专属菜单与版本文本为准（如 `新的冒险 继续冒险 系统设定 成就列表 功德名簿 赞助我 MODS 离开 … B.0.10.4.1…`）及宿主 luma 由 ~41 加载暗态升到 ~88–92、WS≈340MB；`titleHit` 不能只看缩写 OCR。所有轮次关闭后本任务 Game/GTBox 残留=0。

### 2.1 纯动态判据（无前台激活）`fix2-r1~r3`（构建 `app\fix2-debug`）
| 轮 | 等待日志/触发原因（GTBox log） | 嵌入 t(click后) | 游戏 CPU/WS | OCR/画面 | 判定 |
|---|---|---|---|---|---|
| fix2-r1 | 等待 32.1s（**超时保底**）rect宽=646 稳定29.6s cpu活跃=False | 32.93s | CPU 1.75s / WS86MB（嵌入后冻结；monitor 1.67→1.75） | 宿主 OCR 全程 `LonaRPG … LOADING … SCRIPT LIST`，宿主 luma≈41.9；t105 仍 LOADING | **未到标题（冻结）**；关闭353/355/355ms 残留0 |
| fix2-r2 | 等待 32.1s（**超时保底**）rect宽=646 稳定29.3s cpu活跃=False（另加外部一次性/重复 nudge 诊断：06:33:42激活一次后仍无自切） | 32.81s | CPU 0.69→0.77s / WS44MB 恒定（冻结） | 宿主 OCR 全程 LOADING；t105 仍 `LOADING SCRIPT LIST` | **未到标题**；关闭350/351/352ms 残留0 |
| fix2-r3 | 等待 32.1s（**超时保底**）rect宽=646 稳定30.1s cpu活跃=False；本轮**首张宿主截图推迟至点击后 t38**，仍静默 | 33.59s | CPU 2.31(t38)→2.41→2.69→4.17→4.55→8.67(t105) / WS93→108MB（慢爬） | 宿主 OCR t38~t78 `LOADING SCRIPT LIST/CHS/EPC/ARP6 SKILLS`，t105 `INIT LONA PORTRAIT`；标准输出持续打印 `load_lona_effect_from_hash` | **未到标题（慢爬，t105 仍 LOADING）**；关闭407/408/408ms 残留0 |

> 结论：仅靠窗口/CPU 判据、不让游戏在前台运行，LonaRPG 被 H 启动后一直停在早期静默（窗口宽 646，CPU 长期仅 0.7~1.7s），判据不会命中，32s 超时嵌入也失败。

### 2.2 诊断：外部持续激活（nudge）`fix2-r4`（验证前台激活假设，非产品代码）
- 首张宿主截图推迟至 t38；独立 `nudge-game.ps1` 在游戏窗出现后 3.5s 起每 0.5s 调 `ActivateWindow`（AttachThreadInput+SetForegroundWindow+BringWindowToTop），共 52 次/30.4s。
- 结果：**t+21.28 游戏窗口自行变化为 style 0x14000000、rect -3,-15,1926×1100**；候选日志 `RGSS VX Ace 预嵌入等待 22.5s（大窗稳定≥2s）：rect宽=1926 稳定=2.0s cpu活跃=False`；**t+23.32 嵌入**。
- 加载：t38 CPU3.14/WS91.9 `LOADING CHS` →t48 5.12 `EPC` →t58 6.36 `ARP6 SKILLS` →t68 10.28 `LONA PORTRAIT` →t90 11.3 深色过渡 →**t105 hostLuma88.04/colors317，OCR 完整标题菜单（新的冒险…MODS…离开…B.0.10.4.1）**；CPU22.81s/WS333MB。关闭 361/947/363ms、残留0。→ 证明持续置前可让游戏自切全屏，动态判据可命中并到标题。

### 2.3 候选变体 B：等待循环仅当 `GetForegroundWindow()!=hwnd` 时置前（`fix2b-r1~r3`，构建 `app\fix2b-debug`）
| 轮 | 等待日志/触发原因 | 嵌入 t | 结果/证据 | 关闭/残留 |
|---|---|---|---|---|
| fix2b-r1 | 等待 32.2s（**超时保底**）rect宽=646 稳定29.4s cpu活跃=False（大窗未出现） | 33.40s | **到标题**：t82 CPU9.5 `LONA PORTRAIT`→**t98 hostLuma91.1/colors302 OCR完整标题菜单**，t112 luma91.59/colors260 CPU31.23s/WS339.6MB 保持 | 338/924/340ms 残留0 |
| fix2b-r2 | 等待 18.1s（**大窗稳定≥2s**）rect宽=1926 稳定2.0s **cpu活跃=True** | 19.68s | **到标题**：t66 CPU8.62 WS112.5 `portrait`→**t98 hostLuma89.44/colors333 OCR完整标题菜单**，t112 luma87.91/colors301 CPU34.11s/WS341.3MB 保持 | 342/943/344ms 残留0 |
| fix2b-r3 | 等待 32.1s（**超时保底**）rect宽=646 稳定29.3s cpu活跃=False | 32.82s | **未到标题**：t38~t112 宿主 OCR 始终 LOADING（t66 `...IEIT`、t82 `...IEIT`、t98 `...IEIT`、t112 `ARP6 SKILLS`），t112 hostLuma41.99/colors52 CPU4.89s/WS102.2MB 慢爬 | 330/922/333ms 残留0 |

> 本变体 r4/r5 在 r3 失败后主动停止（改用变体 C），未完成。

### 2.4 候选变体 C：等待循环每 250ms 无条件置前（`fix2c-r1~r2`，构建 `app\fix2c-debug`）
| 轮 | 等待日志/触发原因 | 嵌入 t | 结果/证据 | 关闭/残留 |
|---|---|---|---|---|
| fix2c-r1 | 等待 20.8s（**大窗稳定≥2s**）rect宽=1926 稳定2.1s **cpu活跃=True** | 21.59s | **到标题**：t38 CPU3.89 `LOADING`→t56 8.3 `LONA PORTRAIT`→t74 11.92 WS236.5→**t92 hostLuma88.07/colors271 OCR完整标题菜单**，t112 luma87.67/colors260 CPU43.55s/WS345.7MB 保持 | 952/952/952ms 残留0 |
| fix2c-r2 | 等待 23.9s（**大窗稳定≥2s**）rect宽=1926 稳定2.3s **cpu活跃=False** | 25.44s | **未到标题**：t38 CPU1.98 WS89.9→t56 2.12→t74 3.81→t92 4.19→**t112 CPU5.06s/WS101.2MB，宿主 OCR 始终 `LOADING … ARP6 SKILLS`（luma37.36/colors51）慢爬** | 361/363/363ms 残留0 |

> 本变体 r3 起主动停止，未完成 5 轮。

### 2.5 轮次统计（动态判据候选，产品路径）
- 无前台激活：0/3 到标题（fix2-r1/r2 冻结，r3 慢爬）。
- 变体 B/C（含前台激活）：成功 **3 轮**（fix2b-r1、fix2b-r2、fix2c-r1），失败 **2 轮**（fix2b-r3、fix2c-r2）→ **3/5**；其中 `cpu活跃=True` 的两轮均成功且 t92–98 到标题；超时/慢爬路径失败两轮 t112 仍 LOADING。
- 未达 ≥5/5 或 ≥6/6 目标；**候选不采纳、产品文件回退 HEAD 577b114**。诊断 nudge r4 成功（1/1）仅作根因证据，不计产品成功率。

## 3. 代码改动（已回退）与自测
- 回退前 `NativeEmbedSession.cs` 改动：VX Ace 分支调用 `WaitVxAceEmbedReadyAsync`；新增常量 `VxAceBaseWait=6s/VxAceReadyStableFor=2s/VxAceCpuActiveFor=2s/VxAceMaxWait=32s/VxAceCpuActiveShare=0.20/VxAceLargeWindowWidth=1000`、`IsVxAceEmbedReady(elapsed, stableFor, windowLarge, cpuActiveReady)`、等待循环（250ms 轮询 rect/style+宽度、5 样本 1s 滑窗 CPU 占比、稳定计时、`BringGameToFront`：AttachThreadInput+SetForegroundWindow+BringWindowToTop）、`WindowSig`、相关 DllImport；注释含 `shortcut:`（仅 rect/style+CPU 就绪信号，静默 >32s 超时回退）。
- `SelfTest.EmbedDisplay.cs` 新增 3 条 `Check`：常量（6s/2s/2s/32s/0.20/1000）；小窗静默 6s、12s 不嵌/大窗未稳 1.99s 不嵌/5.99s 未到基线不嵌；大窗稳定≥2s、CPU 活跃、32s 保底就绪边界。
- 候选 Debug 构建：`lonarpg\app\fix2-debug`、`fix2b-debug`、`fix2c-debug`（同一 ProductVersion `1.87.29+577b11427d835b51da8c12f8286719c4259c6a93`；fix2b=首次置前版，fix2c=每 tick 置前版）。selftest：`run-selftest.ps1 -OutName selftest-fix2 -AppLeaf fix2-debug` → **1470 / 1470，全部通过，49.9s**；3 条新断言见 `selftest-20261222-062858.log` 均 PASS。回退后两产品文件 `git diff HEAD` 为空；未重装 H。

## 4. 结论与建议（供 1.87.30 / 后续）
1. **不要合入本轮动态判据+置前候选**（可靠性 3/5，失败仍 LOADING 慢爬）；H1.87.29/1.87.30 保持 HEAD 原路径，LonaRPG P0 仍未关闭，需如实告知用户/记录。
2. 根因方向已更明确：**H 把游戏压在后台上台时 LonaRPG 早期不自行完成自切全屏/初始化；持续前台激活可驱动它自切 1926×1100，但仅靠几何稳定/偶发 32s 保底不能保证进入快速加载**。下次可试：**只在 `cpu活跃=True`（CPU 持续 ≥20–25% 单核 ≥2s）之后才嵌入**，大窗稳定但 CPU 未活跃时继续等/置前（不要仅大窗稳定 2s 就嵌）；并把超时策略改为“超时仍无 CPU 活跃则继续外部等待/提示”，需多轮验证。或更保守：LonaRPG 这类大工程首启完全不自动嵌入，保留独立窗口到标题后再嵌入。
3. 增加诊断字段（游戏 PID、嵌入前/后 CPU 累计与占比、窗口 rect/style、触发 reason、前台状态）便于线上复现；宿主 H 应在嵌入前给游戏明确前台激活窗口，并在嵌入后把焦点交还宿主（本轮观察到宿主窗口后台化/关闭计时 mainGone 924–952ms 略增，未深究）。
4. 后续若采用新方案必须重跑 rux/sayoko/HeNTeRia/Mogitate 回归 + selftest 当前实际数 + ≥5–6 轮 Lona；本轮回归脚本 `tools\compat-lonarpg\run-fix-regressions.ps1`（默认 `-ExePath fix2b/c-debug`，`-WaitSec 44 -SampleOffsets 18,27,36`）已准备但按 lead 尽早收尾指示未执行。

## 5. 未验 / 限制
- 动态候选 Lona 实际完成 8 轮（无激活 3 + 首次置前 3 + 每 tick 置前 2），其中 3 轮成功到标题、5 轮未到标题；未完成计划 5 轮变体 C（r3 起主动停止），因 lead 需尽快结论集成 1.87.30，避免继续占用桌面/拖时。
- 失败轮 `fix2c-r2`在 t112 仍 `ARP6 SKILLS`（CPU5.06s/WS101MB），若延长观察时间可能最终到标题（如同 fix2-r4 到 t105、fix2c-r1 到 t92），但已远超正常 ~30–60s 裸启/默认成功耗时，视为慢爬失败；未等更久。
- `fix2-r2`/`fix2b-r1`等的触发日志完整；`nudge` 为诊断脚本非产品路径；未挂调试器抓线程栈，前台激活影响引擎哪一具体调用（FullScreenPlus/激活消息/窗口消息）未钉死。
- rux/sayoko/HeNTeRia/Mogitate 回归与回退后 selftest 未重跑；`GTBOX_RGSS_INJECT=1` 未测；`run-host.ps1` 脏截图干扰仍存在（判定已以宿主整窗 OCR/luma 与 CPU/WS 为准）。
- 清理：07:03 清理后 `lonarpg` 下本任务 Game/GTBox/脚本进程=0；`git diff HEAD -- NativeEmbedSession.cs SelfTest.EmbedDisplay.cs` 为空。H 真实数据/原件未写；未 commit/push/Release/签名。

## 6. 证据索引
- 隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\`：`evidence\host-fix2-r1…r4\`（r4 为 nudge 诊断；r1~r4 各有 result.json/monitor.csv/console/logs）、`evidence\host-fix2b-r1…r3\`、`evidence\host-fix2c-r1…r2\`、`evidence\bare-1/2/3\`、`evidence\nudge.log`/`nudge-r4.log`、`evidence\rounds-fix2*.txt`、`evidence\selftest-fix2.*`；构建 `app\fix2-debug`/`fix2b-debug`/`fix2c-debug`。
- 工具 `tools\compat-lonarpg\`：`probe-bare.ps1`、`run-host.ps1`、`monitor.ps1`、`run-lona-fix-rounds.ps1`、`run-selftest.ps1`、`nudge-game.ps1`（诊断激活实验）、`run-fix-regressions.ps1`（未执行）。
- 历史：`docs\evidence\lonarpg-loading-2026-12-22.md`（task115）、`docs\evidence\lonarpg-embed-fix-2026-12-22.md`（task119）。

## 7. Ponytail 回执
- 已先调用 `skill ponytail` 并遵循：读 `NativeEmbedSession.StartAsync` 现有 VX Ace 等待/窗口/Process/CPU句柄与调用方，未改无关引擎/文件/选项；最小单函数状态机+常量+3条断言+`shortcut:` 注释；回执见下。
- **回执**：候选实现（动态判据+预嵌入置前）在 `cpu活跃=True` 的成功轮可到标题，但整体可靠性 3/5，未达门槛；**不保留候选代码，已回退 HEAD**；回归未执行（按要求尽早收尾/失败回退）；风险与未关 P0：H1.87.29 下 LonaRPG 仍可能长时间停在 LOADING，用户可用裸启动/独立窗口跳过，后续应沿“仅 CPU 持续活跃后才嵌或保持外部窗到标题”方向继续。
