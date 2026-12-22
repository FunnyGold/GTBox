# Chona / ChristaAndTonyo（Unity Mono）嵌入 Loading 停滞：方案A（先独立窗加载完成再嵌入）修复报告

日期：2026-12-22（Round18 第二轮，task-152）；基线 HEAD `9b7fe990`（1.87.33）；H 安装版 `1.87.33+123a1a9b`。
**结论：采纳并保留。** 仅对两个实测 NTRMAN / Unity 2021.3.33f1 Mono 样本（`Chona.exe`、`ChristaAndTonyo.exe`）启用“先作为独立顶层窗口加载完成，再交给现有 SetParent 嵌入”的窄门控；其它 Unity/其它引擎不延迟。隔离 Debug 真机：Chona 干净 **7/7** 通过（其中终版泛化构建 **5/5**：r2e/r2f/r2g/r2h/r2i；另有初版窄门控 r2a/r2d 2 轮），ChristaAndTonyo 终版 **3/3** 通过；回归 adelaideinn / ruralhome / adelaide / sakura 全过；selftest **1480/1480**。已加载 `ponytail`(full) 并遵循最小完整改动。

## 1. 根因与修复思路
- 既有证据（task-146 报告）：H 嵌入 Chona 后停在 Loading 暗屏（luma0.28/15 色），Chona CPU 1.33s、WS135.6MB 恒定；同副本裸启 18~20s 到标题（luma113/728 色）。停滞轮 `Player.log` 停在 `Setting up 8 worker threads for Enlighten.`（退出时直接 Memory Statistics），没有 `TITLE_CG created`；成功轮有。上一轮已证明事后 `SetForegroundWindow`/AttachThreadInput 救不回（子窗已 WS_CHILD、前台锁 + 加载已中断）。本轮对比：Chona 与 ChristaAndTonyo **同为 NTRMAN、Unity 2021.3.33f1 Mono**；Christa H1.87.33 嵌入 t10~85 luma0.19/7 色、CPU 3.84s/WS250.9MB 冻结，裸启 t14 英文主菜单 luma78.56/443 色 OCR `ChristaAndTonyo / Language: English / Start / Continue / Extra / Config / Credits / Exit / NTRMAN`；其裸启 Player.log 有 `Unloading 5 Unused Serialized files...` + `Unloading 63 unused Assets to reduce memory usage...`，停滞 H 日志无此标记。
- 修复（方案A）：在 `NativeEmbedSession.StartAsync` 找到主窗口后、`return new NativeEmbedSession` 前，**仅对白名单两样本**轮询其 Unity `Player.log`（KnownFolder LocalAppDataLow 下 `NTRMAN\<Product>\Player.log`，不受测试环境 USERPROFILE 覆盖影响）：Chona 等 `TITLE_CG created` + 600ms 收尾；ChristaAndTonyo 等 `unused Assets to reduce memory usage` + 1500ms 收尾；200ms 轮询、45s 保底（超时仅记告警并按原流程嵌入）。等待期间游戏是独立顶层窗口；仅当当前前台属于 GTBox 本进程且游戏未嵌入（顶层）时把前台还给游戏（合法、温和）；用户切到其它应用不抢。之后 `NativeHostWindow.TryEmbedAsync()` 按原逻辑 SetParent/去边框/等比摆放，未改 `NativeHostWindow.xaml.cs` 与 `ConstructivistHostOverlayWindow*.cs`。
- 机制解释：两游戏在 SetParent/失活后会停止推进（冻结在 Loading 或标题淡入中途；r2b/r2c 污染轮复现了“标题/菜单渐显未完即被外部抢焦点 → 字不全、OCR 空”）。先让其以顶层窗口把标题/主菜单完整加载并渲染出来，再嵌入；此后即使前台被 GTBox 自己拿回（r2e~r2i、c2a~c2c t24 起 `fgStage=GTBox#<本机 pid>`），已完整渲染的静态标题/菜单保持稳定、OCR 正常。

## 2. 产品改动（仅 2 文件）
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+125 行）：
  - `IsUnityStartupGateApp(engineId, exeName, company, product)`：仅 `unity` + `NTRMAN` + (`Chona.exe`/`Chona` 或 `ChristaAndTonyo.exe`/`ChristaAndTonyo`)；`shortcut:` 注释说明只覆盖这两个实测样本，后续同类再泛化。
  - `TryGetUnityStartupGate`：读 `<exe目录>\<ExeBase>_Data\app.info` 两行公司/产品，校验白名单；`SHGetKnownFolderPath(FOLDERID_LocalAppDataLow)` 解析日志路径；按产品给标记与 settle。
  - `WaitUnityStartupGateAsync`：200ms 轮询；标记命中需 `Player.log` mtime ≥ 进程启动时间（防止旧日志误命中）；只在 `GetForegroundWindow` 属于本进程且 `GetParent(gameHwnd)==0` 时 `SetForegroundWindow(gameHwnd)`；首次最多 3 条归还日志；超时保底。
  - 调用点：vxace 6s 分支之后、返回 session 之前；`NativeHostWindow` 的宿主/嵌入/比例代码未改。
- `src\GTBox.App\SelfTest.EmbedDisplay.cs`（+11/-1）：新增 2 条断言——两白名单正例通过；其它 Unity（Adelaide Inn 等）、错product、Godot、null 不命中。selftest 总数 1478 → 1480。

## 3. 隔离 Debug 真机验收（`tools\compat-chona\build-debug\GTBox.exe`；独立 data/home/evidence；H 安装版未动）
runner：`tools\compat-chona\run-host-chona.ps1`（本轮启动前等所有 `GTBox.exe` 归零 240s；`-ActionsFile` 等沿用；`run-rounds.ps1`/`run-regress.ps1` 自动判读）。日志全部归档在 `tools\compat-chona\evidence\`。

### 3.1 Chona（目标 t≤35s 标题 luma>80 / colors>500 / OCR；关闭回主窗残留 0）
| Tag | 构建 | 门控：标记/等待/归还前台 | 嵌入时刻 | 子窗 t24~t44 luma / colors | 子窗 OCR（每时点稳定） | t24 Chona CPU / WS / fg | 关闭 gameGone/hostGone/mainFg |
|---|---|---|---|---|---|---|---|
| r2a | 初版窄门控 | `TITLE_CG created` 14.7s / 归还1次(0.0s) | t+16.92s | 118.91 / 754（t24~44 恒定） | `…C/ick Anywhere Start vl .Ob…`（en 另含 `Chona … Click Anywhere to Start`） | 3.81s / 232.5MB / Chona | 1055/1055/1055ms |
| r2d | 初版窄门控 | `TITLE_CG created` 14.7s / 归还0 | t+16.96s | 118.75 / 739 | `PSST- C/ick Anywhere 陋 Start vl .Ob` | 3.91s / 231.0MB / Chona | 1081/1081/1081ms |
| **r2e** | **终版泛化** | `TITLE_CG created` 14.5s / 0 | t+16.83s | 118.88 / 762 | 同上（宿主 OCR `Chona •Language— Click Anywhere to Start`） | 3.75s / 232.4MB / Chona | 975/975/975ms |
| **r2f** | **终版泛化** | 14.5s / 0 | t+16.85s | 118.88 / 759 | 同上（宿主 OCR `Chona Click Anywhere to Start`） | 3.53s / 234.9MB / Chona | 1085/1085/1085ms |
| **r2g** | **终版泛化** | 14.5s / 0 | t+16.57s | 118.85 / 743 | `PSST- C/ick Anywhere•to Start vl .Ob` | 3.78s / 231.4MB / Chona | 974/974/974ms |
| **r2h** | **终版泛化** | 14.5s / 0 | t+16.57s | 118.78 / 749 | `PSST- C/ick Anywhere 陋 Start` | 3.92s / 235.0MB / Chona | 977/977/977ms |
| **r2i** | **终版泛化** | 14.5s / 0 | t+16.47s | 118.86 / 744 | `PSST- C/ick Anywhere 陋 Start vl .Ob` | 3.81s / 231.4MB / Chona | 968/968/968ms |

所有 7 轮：t24/t28/t32/t38/t44 子窗统计与 OCR 恒定（标题静止、无冻结）；每轮 `foreignGtbox=0`、关闭 `residualGamePids=[]`、`mainFg=True`、回主窗 `GTBox — 游戏翻译工作台`；`player-r2*.log` 均含 `Custom variable empty…`、`TITLE_CG found/created`。对照停滞基线：CPU 1.33s/WS135.6→3.53~3.92s/231~235MB，luma0.28/15 色→118.78~118.91/739~762 色。首时点 t24 ≤35s 达标；嵌入 t+16.47~16.96s。

### 3.2 ChristaAndTonyo（终版泛化，3 轮；验收对齐裸启菜单：luma≈78.56/443 色、OCR Start/Continue/Extra/Config/Exit）
| Tag | 门控：标记/等待/归还 | 嵌入时刻 | 子窗 t16~t36 luma / colors | 子窗 OCR（t16 起稳定） | t24 CPU / WS / fg | 关闭 ms |
|---|---|---|---|---|---|---|
| c2a | `unused Assets to reduce memory usage` 11.3s / 0 | t+13.46s | 81.37 / 464 | `Language … Start vl .0 Continue Extra Con$ig dits Exit … NTRMAN`（宿主 OCR：`ChristaAndTonyo Language: English CLICK ME FOR MORE PROJECTS LIKE THIS! Start Continue Extra Config … Exit … NTRMAN`） | 4.05s / 260.2MB / GTBox#本机 | 974/974/974 |
| c2b | 11.6s / 0 | t+13.29s | 81.40 / 464 | 同上 | 3.89s / 259.7MB / GTBox#本机 | 933/933/933 |
| c2c | 11.5s / 0 | t+14.04s | 81.36 / 463 | `Language … Start vl .0 Continue Extra Con$ig dits Exit … NTRMAN` | 4.23s / 258.2MB / GTBox#本机 | 1047/1047/1047 |

3/3 通过：`foreignGtbox=0`、`residualGamePids=[]`、回主窗；`player-c2*.log` 均含 `Unused Serialized files` + `unused Assets to reduce memory usage. Loaded Objects now: 8309.`。嵌入前原 H1.87.33 停滞为 luma0.19/7 色、CPU3.84s/WS250.9MB 冻结；修复后 81.36~81.40/463~464 色且稳定到 t36。说明门控的两类完成标记均有效（Chona 标题场景日志；Christa 无场景名日志时用 Unity 初始场景卸载资源标记 + 1500ms 渲染余量）。

### 3.3 并发污染作废轮（不计通过也不判产品失败，如实留证）
- r2b（旧构建）：期间另一 agent 的 H1.87.33 `pid12836` 运行，`foreignGtbox=1`、前台多次为其窗口。Chona 被抢焦点后加载变慢：门控归还前台 1 次@23.4s → TITLE_CG created@26.6s → 嵌入 t+28.80s；子窗 luma116.52/733 色稳定，但 `子窗OCR(len=0)`（标题淡入未完成即被外部 H 抢回前台）；宿主 OCR 仅 `Chona … 父窗口 0x3A0C34)`；关闭 678/679/679ms、残留 0。作废。
- r2c（旧构建）：另一 agent 的 Electron `Sunmeadow Ranch#22184` 抢前台/遮挡。门控 TITLE_CG created@14.7s（归还 0 次）→ 嵌入 t+16.65s；子窗 t24 luma116.64/751 色，但 `子窗OCR(len=0)`，t28 子窗截图甚至抓到前景遮挡窗口文字“0 〖 测 试 〗 阳 光 牧 场 正 在 唤 醒 村 民”，t32~44 116.64/751 色 OCR 空；`fgStage=Sunmeadow Ranch`。作废。
- 18:48 lead 协调暂停其它 GUI 测试后，r2e/r2f/r2g/r2h/r2i 与 c2a/c2b/c2c 均 `foreignGtbox=0` 且无外部应用遮挡，为有效干净轮。

### 3.4 回归（终版构建；均未出现 `Unity 启动门控` 日志，仅原 `嵌入宽高比`，证明其它引擎/Unity 不受延迟影响）
| 样本 | 引擎 | 嵌入时刻 | 子窗采样 luma / colors | OCR（英文） | 关闭 ms | 结果 |
|---|---|---|---|---|---|---|
| adelaideinn | Unity 2019.1 | t+3.66s | t12 26.74/161 → t20 76.73/486 → t28 77.1/495 | `THE INN NEW GAME CONTINUE CG GALLERY SETTINGS CREDITS EXIT…` | 1603/1603/1603 | 菜单正常、残留0、回主窗 |
| ruralhome | Unity 2019.1 | t+2.12s | t12 38.93/427 → t20 39.01/434 → t28 39.02/432 | `The_Rural_Homecoming_v1.0 … Start Continue Scenarios Config Credits Quit` | 1577/1577/1577 | 同上 |
| adelaide | Unity 2019.4 | t+4.11s | t12 0.19/7 → t20 31.98/11 → t28 115.78/1571 | t28 标题/菜单 OCR（`Adelaide_Remake_v1.01 …`） | 1021/1021/1021 | 慢加载后正常、残留0、回主窗 |
| sakura | MZ（非 Unity） | -（无门控） | t12 108.05/1890 → t20 108.03/1940 → t28 108.14/1907 | 标题（`ven.o`，与原基线一致） | 415/416/416 | 正常、残留0、回主窗 |

`GoingFlat` / `pone`：`library5\games` 下无这两个样本（该库仅 adelaide/adelaideinn/ruralhome 等），本 runner 无法直接回归；其它目录的旧 harness 副本未动，非 Unity 回归改用 sakura(MZ)。此项未做，如实记录。

### 3.5 selftest
- 首跑（自建隔离 `tools\compat-chona\selftest-data`）：异常退出，`System.IO.IOException: The process cannot access the file '...\selftest-data\glossary.json' because it is being used by another process.` at `SelfTest.TestGlossaryTools`，通过 398/399；随后确认无残留 GTBox 进程。
- 立即用全新隔离目录 `selftest-data2` / `selftest-home2` 重跑：`exit=0`，**全部通过 1480/1480**；日志 `selftest-data2\logs\selftest-20261222-190448.log` 含新增两条 PASS：
  - `[PASS] 内嵌尺寸：Unity 启动门控只匹配 NTRMAN 的 Chona / ChristaAndTonyo — ok`
  - `[PASS] 内嵌尺寸：Unity 启动门控不匹配其它 Unity/其它引擎 — ok`
  （首跑 IO 异常与本次门控代码无关，属隔离测试目录文件占用，按实际记录；重跑全绿。）

## 4. 风险、限制与回滚
- 窄白名单只覆盖 `Chona.exe` 与 `ChristaAndTonyo.exe`（均 NTRMAN / app.info 同名校验）；其它 Unity 游戏一律直接嵌入，无额外延迟。新增同类样本需加入白名单或另行泛化。
- 依赖 Unity 默认 Player.log 位置与格式（KnownFolder LocalAppDataLow + `NTRMAN\<Product>`）；拿不到 app.info/日志路径或标记超时（45s）时只告警并退回原流程（可能仍停在 Loading，但不会比旧版更坏）。`-logFile` 自定义日志路径未处理。
- 加载期间游戏先作为 GTBox 宿主窗外的独立顶层窗口出现约 11~15s，随后按原 `SetParent` 嵌回宿主面板；几何/比例/样式沿用原逻辑（各轮 runner 检测嵌入后 client 1264×711、aspect1.7778、style0x56000000）。
- 本补丁未改变 Chona/Christa 失活暂停本身：若加载期间用户/其它应用抢走顶层游戏前台且长时间不还（GTBox 自身抢走会在轮询中归还），加载会变慢或触及 45s 保底（r2b 已见）；嵌入后若用户在标题渐显的 0.6~1.5s settle 内急抢焦点仍可能冻结在过渡帧，正常单用户场景未复现。
- 回滚：只需 `git checkout -- src/GTBox.Core/Runtime/NativeEmbedSession.cs src/GTBox.App/SelfTest.EmbedDisplay.cs`。未 commit/push/Release/签名；未改其它引擎/版本、H 原件/真实数据、未联网。`NativeHostWindow.xaml.cs`、`ConstructivistHostOverlayWindow.xaml.cs` 本轮未改。

## 5. 证据索引
- 源码 diff：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`。
- 运行日志：`tools\compat-chona\evidence\out-r2a/r2d/r2e/r2f/r2g/r2h/r2i.log`（干净 Chona）、`out-r2b/r2c.log`（污染作废）、`out-c2a/b/c.log`（Christa）、`out-reg-*.log`（回归）、`player-r2*.log`、`player-c2*.log`（各轮 Player.log 产物）。
- 外部 H runner 证据目录：`library5\evidence\chona-h18732-{r2a,r2d,r2e,r2f,r2g,r2h,r2i}`、`christa-h18732-{c2a,c2b,c2c}`、`{adelaideinn,ruralhome,adelaide,sakura}-h18732-reg-*`（由 runner 生成；含各时点子窗图/OCR/geometry/result.json）。
- 工具：`tools\compat-chona\run-host-chona.ps1`（本轮等待所有 GTBox 归零；新增 christa 样本）、`run-rounds.ps1`、`run-regress.ps1`、`analyze_shots.py`、`upscale_r2b.py`（r2b 诊断）；上一轮脚本与证据仍在。
- 临时 `tools\compat-chona\build-debug` 已删除；selftest 隔离数据/日志与证据保留。
