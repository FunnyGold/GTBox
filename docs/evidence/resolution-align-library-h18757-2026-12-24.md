# Round41 悬浮栏「对齐游戏分辨率」真实安装版重复验证（H1.87.57，WOLF2.23）

## 0. 结论（按 lead 调整后的最终范围：WOLF 独立跑满3轮；UTW交chona独立验证，本报告不含UTW数据）

- **WOLF RPG Editor 2.23「変態兎頭巾」H1.87.57 暖启动 ×3轮全部实际完成（completed）**：每轮真实UIA点击悬浮栏 `对齐游戏分辨率`，**全部5个再对齐检查阶段（首次对齐、第二次幂等、强制重排后再对齐、脱离窗口→重新嵌入后再对齐、移动宿主后再对齐）几何25/25项全部通过**，每轮25/26（唯一失败项 `align-log-emitted`：实现只写宿主UI Log/Toast、不写主gtbox-*.log；**非功能/几何bug，为日志证据缺口**）；三轮合计 **75/78 checks PASS，78-75=3项全部是同一个 host-log 缺口**，**几何/功能判据75/75 PASS**。
- **每轮实测**：初始嵌入宿主 `host=[320,110,1280,860]` DIP、HostArea/Static `[328,140,1264,822]`、游戏子窗 `GetWindowRect=[480,281,960,540]` client `960×540`、nativeRef（嵌入前真实第一顶层）`rect=[464,219,976,579]` client `960×540` aspect1.7778 DPI96；**对齐后每轮每阶段均 host=[472,251,976,578] 物理=DIP976×578、HostArea=[480,281,960,540] 物理=DIP960×540、游戏 GetWindowRect=[480,281,960,540] client=960×540、inside=True/centered=True/samePixelsAsHostArea=True**；Host总窗DIP−HostAreaDIP=16×38 DIP（侧栏收起、边框/客户区关系符合预期），全部在workarea内。**游戏实际客户区像素=嵌入前nativeRef=HostArea物理，三者一致，1:1不拉伸（几何证据）**。
- **幂等/切换后稳定**：第二次点击对齐完全一致；`强制重排`后仍 `host472,251/area480,281/game960×540` 再对齐一致；`脱离窗口`时游戏不再是宿主内嵌子窗（game null）→ `重新嵌入`后 `[480,281,960,540]` →再对齐一致；用Win32 `SetWindowPos`将宿主移动+80,+50到 `[552,301,976,578]`（area `[560,331,960,540]`）→再点对齐后**精确回到 `[472,251,976,578]`/area `[480,281,960,540]`**，无越对越小/漂移。
- **关闭回归**：每轮均对宿主窗口真实 `WM_CLOSE`；三轮 `gameGoneMs/hostGoneMs/mainForegroundMs` = **576/921/761、654/875/758、578/873/764 ms**；同一H PID存活、主窗回前且前台ownPid、旧宿主窗口无、`residualGamePids=[]`、`returnedToMain=True`；自有H/游戏最终0；无产品P0/P1。
- **未实现/未验如实**：本轮仅“一键对齐”动作；**没有「恢复跟随宿主/取消对齐」按钮；未实现持久化跟随模式/按游戏记忆**（lead/chona确认）；本报告不声称验证这些。**本代理未跑UTW/UE/其它引擎/RGSS**（lead通知UTW由chona独立跑）；未测冷启动、DPI>100%、多显示器、>工作区等比clamp（WOLF固定960×540在100% DPI环境不需要clamp）、动态改分辨率重建、真实鼠标拖拽标题栏（用SetWindowPos移动宿主模拟偏移）、回主窗后再次注入/多次会话。像素统计只作辅助非拉伸判据（见§4）。

## 1. 被测版本与测试环境

| 项 | 实际值 |
|---|---|
| 工作根/HEAD | `H:\File\DeepSeek\GTBox`（lead执行提交，外测期间未改产品） |
| H安装版 | `H:\Game\Other\GTBox\GTBox.exe`：FileVersion **1.87.57.0**，ProductVersion **1.87.57+487246bb20968892170db5a5bccccdf30f904c7e**，mtime 2026-12-24 01:03:36，SHA256 `A2002F70E9FA38FCFAC044C81B4C03DCD25D1137A33B423A683FFC97F762B7C1`（脚本运行时实算并记录在events/result） |
| 真实游戏 | `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（WOLF RPG Editor ver2.23，6,365,184B）**直接运行真实exe，无副本/无额外备份/未编辑存档/未触碰游戏文件**；Windows真实文件缓存暖启动 |
| 隔离data/home | 每轮 fresh `...\r41-resolution-align\work\WOLF-r<n>\data` + 独立 `home`（GTBOX_DATA_DIR、APPDATA、LOCALAPPDATA、TEMP、TMP、USERPROFILE均指该轮隔离目录）；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false/Overlay skip guide；library单条`[{Id,...ExePath...EngineId:'generic'}]`；不写模板/真实`H:\Game\Other\GTBox\data`/真实库。轮末清work、自有H/Game进程（最终系统GTBox=0/Game=0） |
| 脚本/证据 | 外部audit `H:\File\DeepSeek\gtbox-audit-20261224\r41-resolution-align\`：`run-resolution-align-r41.ps1`（最终修复版；同仓库副本 `tools\compat-resolution-align\run-resolution-align-r41.ps1`）、`ROUND41-PLAN.md`、`run-wolf-console.txt`、`wolf-extracted-summary.txt`、`matrix-summary.json/txt`、完整`evidence\WOLF-r1..r3\`（含PNG截图、UIA host/overlay JSON、日志、summary）；**轻量证据**仓库 `tools\compat-resolution-align\evidence\library-h18757\`（33文件/360,552B：每轮summary/events/host-final日志/UIA关键快照、清理版matrix-summary、脚本/方案；无大PNG/work） |
| 真实动作方式 | 真实UIA点击主窗`注入运行`；查找H自有顶层`GTBox 覆盖层`（title）→`WinProbe.RealClick`中心展开→UIA读到可见文本（每轮open快照均包含 `对齐游戏分辨率` rect如1170,360 96×22；及`强制重排`/`重新嵌入`/`脱离窗口`）→对目标文本中心 `RealClick`（Border+TextBlock无AutomationId）；每轮`events.log`记录`clicked=True actual='对齐游戏分辨率'`。展开后脚本轮询等待UIA稳定最多4.8s（修复本代理脚本早期打开后立即二读的竞态；对产品仅真实点一次）。 |

## 2. 三轮有效运行（均 01:29:15–01:31:57，H1.87.57；三轮全部 completed）

| 轮次 | H PID/主窗 | 游戏PID / nativeRef | 嵌入耗时 | 实际动作（每轮均True） |
|---|---|---|---|---|
| WOLF-r1 | 20608 / `0x1240300` | 31968；nativeRef `0x11B0EE6` rect464,219,976×579 client960×540 DPI96 | 5.45s（t+1.51s nativeRef） | 01:29:32 align-1；01:29:36 align-2；01:29:40 强制重排；01:29:45 align-after-relayout；01:29:49 脱离窗口；01:29:53 重新嵌入；01:29:59 align-after-reembed；01:30:02 move-host before472,251→after552,301；01:30:05 align-after-move；01:30:08 关闭宿主 |
| WOLF-r2 | 37220 / `0x21B085C` | 30568；nativeRef `0x2440C7A` rect464,219,976×579 client960×540 DPI96 | 1.35s（t+1.05s nativeRef） | 01:30:24 align-1；01:30:28 align-2；01:30:34 强制重排；01:30:39 align-after-relayout；01:30:43 脱离窗口；01:30:47 重新嵌入；01:30:52 align-after-reembed；01:30:55 move-host before472,251→after552,301；01:30:58 align-after-move；01:31:01 关闭宿主 |
| WOLF-r3 | 39452 / `0xE017E` | 38576；nativeRef `0x190708` rect464,219,976×579 client960×540 DPI96 | 4.45s（t+1.05s nativeRef） | 01:31:19 align-1；01:31:23 align-2；01:31:27 强制重排；01:31:31 align-after-relayout；01:31:35 脱离窗口；01:31:39 重新嵌入；01:31:46 align-after-reembed；01:31:49 move-host before472,251→after552,301；01:31:52 align-after-move；01:31:55 关闭宿主 |

- 每轮嵌入时宿主内游戏子窗口为同一真实PID：r1 `0x11B0EE6`、r2 `0x2440C7A`、r3 `0x190708`（不同轮独立新H/新Game进程，无跨轮残留）；嵌入完成时游戏窗 `rect=[480,281,960,540]` 居中于旧Static `[328,140,1264,822]`（相对L/T/R/B=152/141/152/141）。
- 三轮嵌入耗时1.35–5.45s；WOLF warm，无冷启动。

## 3. 每轮/每阶段实测表（全部像素/物理坐标；DPI均96→物理=DIP）

**初始 pre-align（三轮完全一致）**：
`host=[320,110,1280,860]` DIP1280×860；`HostArea(Win32 Static)=[328,140,1264,822]` DIP1264×822；`game GetWindowRect=[480,281,960,540]` client960×540；游戏在旧面板内居中（相对Static 152/141/152/141），`inside=True, centered=True, samePixelsAsHostArea=False`（游戏960×540≠面板1264×822，符合旧“跟随宿主面板”默认）。nativeRef rect464,219,976×579 client960×540（游戏窗口边框16×39，客户区960×540）。

**对齐及所有后续阶段（三轮全部一致）**：

| 阶段 | host总窗物理L,T,W,H | host总窗DIP | DPI | HostArea(Win32 Static)物理 | HostArea DIP | 游戏GetWindowRect | 游戏client | inside/centered/samePx | 检查 |
|---|---|---|---|---|---|---|---|---|---|
| post-align-1（首次点击） | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | 5/5几何PASS |
| post-align-2（第二次幂等） | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | 5/5 PASS |
| after-force-relayout（强制重排后） | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | —（观测） |
| post-relayout-align | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | 5/5 PASS |
| detached（脱离窗口后） | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 宿主子孙无游戏子窗（未嵌入，预期） | — | — | —（观测） |
| reembedded（重新嵌入后） | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | —（观测） |
| post-reembed-align | 472,251,976,578 | 976×578 | 96 | 480,281,960,540 | 960×540 | 480,281,960,540 | 960×540 | True/True/True | 5/5 PASS |
| moved（Win32移动宿主+80,+50后） | 552,301,976,578 | 976×578 | 96 | 560,331,960,540 | 960×540 | 560,331,960,540 | 960×540 | True/True/True | —（观测） |
| post-move-align（再对齐） | **472,251,976,578** | **976×578** | 96 | **480,281,960,540** | **960×540** | **480,281,960,540** | **960×540** | True/True/True | 5/5 PASS |

说明：表中每一行在WOLF-r1、r2、r3三轮均相同（逐轮summary.json原始值一致）；`moved`阶段证明宿主位置被改变（host左/上472,251→552,301；Static同步→560,331），再对齐精确回472,251/480,281；没有累积缩小或偏移。**每轮5个检查阶段各5项**：`host-total-border-plus-area-DIP`（Host总窗DIP−HostAreaDIP=16×38DIP容差2.5，各阶段976−960=16、578−540=38）、`hostArea-equals-gameClient-1to1`（960×540==960×540）、`gameClient-equals-nativeRef`（960×540==nativeRef960×540）、`game-inside-centered-hostArea`（inside/centered/samePx true）、`host-within-workarea`（均True）→每轮25/25几何通过。

## 4. 1:1不拉伸判定、像素辅助与日志

- **几何1:1**：嵌入前nativeRef真实第一顶层客户区960×540；对齐后HostArea物理960×540、游戏嵌入子窗GetWindowRect960×540、游戏client960×540；三者相等且同矩形（480,281起），游戏窗边框宽高16×39与nativeRef一致；无缩放/裁切/拉伸宿主侧调整。`HostArea`以Win32 Static（旧宿主HwndHost区域）物理rect为主；新实现未暴露UIA HostArea aid/name（脚本尝试后为空），故以Static+游戏窗rect对照。Host总窗=HostArea+边框16×38 DIP，侧栏收起符合lead规格；各阶段宿主总窗均完全在workarea内。
- **像素辅助（非判据）**：外部PNG `S-<stage>-game.png` 记录游戏区域；WinProbe.Stats三轮：pre-align luma约50.56–56.09/std等 colors877–970；post-align-1 luma约97.84–102.15 colors489–568；游戏画面在启动后继续进入下一画面/亮度变化，故像素均值不同不能用来证明或否定拉伸；真正的1:1证据是上述client/rect/DPI/同矩形几何一致。未人工目视逐帧、未做内部render分辨率解码。
- **主日志缺口（唯一未通过check）**：隔离`data\logs\gtbox-20261224.log`每轮只有5行（`[接管检查]`、`[启动器追踪]`、2行`嵌入宽高比`/`嵌入尺寸回退`、重嵌后`嵌入宽高比`），**没有**lead预期的“已对齐游戏分辨率…1:1”或“受工作区限制…”日志；无ERROR/WARN/失败行。`alignmentLogLines=[]`，`align-log-emitted=False`三轮均如此。lead确认实现只在宿主UI Log/Toast显示，未写主gtbox日志→**非产品功能/几何bug，记录为日志可观测性缺口**；若要持久审计/自动验收对齐需将UI日志同时写主日志（建议非本轮阻断）。
- **未实现**：无「恢复跟随宿主/取消对齐」按钮；未实现持久化/自动跟随模式及按游戏记忆；未做恢复默认模式测试（无入口）；单次点击即对齐，第二次点击仅脚本幂等复测。

## 5. 关闭宿主回归（每轮真实WM_CLOSE宿主窗口，不杀进程）

| 轮次 | action / sent | gameGoneMs | hostGoneMs | mainForegroundMs | returnedToMain | foregroundAfter（ownPid） | after.appAlive / appPid | residualGamePids / oldHostWindowsAlive |
|---|---|---:|---:|---:|---|---|---|---|
| WOLF-r1 | host-WM_CLOSE 0xE0FEC sent=True | **576** | **921** | **761** | True | `0x1240300` pid20608 `GTBox — 游戏翻译工作台` | True / 20608 | [] / [] |
| WOLF-r2 | host-WM_CLOSE 0xF0FEC sent=True | **654** | **875** | **758** | True | `0x21B085C` pid37220 `GTBox — 游戏翻译工作台` | True / 37220 | [] / [] |
| WOLF-r3 | host-WM_CLOSE 0x160FD6 sent=True | **578** | **873** | **764** | True | `0xE017E` pid39452 `GTBox — 游戏翻译工作台` | True / 39452 | [] / [] |

- 三轮 `observeMs` 分别994/943/878ms（脚本在观察循环内首次达到所有条件后即记录）；观察后自有H仍在主窗存活，随后脚本finally只清理本次自有H PID（记录了cleanup，不影响上述观察值），Game已全部自然退出无残留；当前系统GTBox=0/Game=0。
- 每轮关闭前游戏PID分别为31968/30568/38576，关闭后residualGamePids均[]；未关/未误杀其它进程。

## 6. 准备/失败尝试（测试环境/自动化问题，非产品bug，不计入有效结果）

1. **library.json 序列化**：初次运行脚本用`$entry | ConvertTo-Json`（单元素数组被展开成对象`{}`）导致H日志`读取游戏库发现 JSON 损坏`、无主窗；改为`ConvertTo-Json -InputObject @($entry)`（首字符`[`）后H正常启动/嵌入。属本代理脚本环境准备错误，**非H对齐功能bug**；失败尝试未计入最终矩阵。
2. Abs bool参数/`actions`固定数组`.Add`：脚本自身类型错误，均在外部脚本修复。
3. 悬浮栏UIA二读竞态：脚本展开后立即再次读取UIA偶尔只拿到折叠态`GT`；改为轮询等待UIA稳定最多4.8s，仍只真实点击一次；修后r1/r2/r3连续成功。
4. 收尾序列化：曾因finally序列化整份重rec卡住（不含产品/未改H），改为**先保存轻量summary/events再停自有H/拷贝日志**；最终三轮summary/events/host日志齐全。早期一次r3所有动作也点击成功、数据在console/host日志/UIA中有，但未计最终有效三轮；最终报告只采用01:29–01:31连续completed且落盘summary的WOLF-r1/2/3。
5. 以上失败均外部audit记录/最终脚本已修复；未改产品/版本/真实库/存档。

## 7. 限制/未验（如实）

- **范围**：按lead通知最终只完成WOLF×3暖启动；**UTW库洛由chona用其验证runner独立跑，本代理未启动/未重复UTW/UE**；本报告不包含UTW数字、不对UTW clamp/其它引擎作结论；WOLF固定960×540在当前100% DPI工作区无需clamp，**“native>工作区时等比缩放并提示”未由本代理真机验证**；脚本已准备clamp逻辑（见外部/仓库脚本）但本轮未触发。
- **环境**：仅单显示器（宿主对齐后位置472,251,976×578，Static480,281,960×540；中心(960,540)与旧默认窗口中心一致）、DPI96/100%，未测125/150%、多显示器、暗色/最大化；未测冷启动（三轮均warm，嵌入1.35–5.45s）；未实际用鼠标拖拽标题栏（以Win32 SetWindowPos(+80,+50)移动宿主测试“移动后再对齐”，静态坐标/再对齐数据真实）；未测游戏内部改分辨率/重建窗口（WOLF固定尺寸）；未点游戏正文/未进交互/未编辑存档。
- **未实现/未验**：持久化跟随模式/按游戏记忆/恢复跟随或取消对齐按钮全部未实现（lead确认，报告不声称验证）；未测回主窗后同一会话再次注入/多次会话；未测失败/工作区clamp提示/Toast本身；未对像素做人工目视/逐像素差异证明“画面不糊”（几何1:1、同rect、同client、nativeRef不变已证；像素统计辅助见§4）。
- **日志**：主gtbox日志无对齐行（UI/Toast未落盘）是唯一check失败/证据缺口；lead已知，非产品阻断bug，建议后续补持久日志便于审计。

## 8. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-library-h18757-2026-12-24.md`；外部副本 `...\r41-resolution-align\resolution-align-library-h18757-2026-12-24.md` |
| 轻量证据（repo，33文件/360,552B） | `tools\compat-resolution-align\evidence\library-h18757\`：`matrix-summary.json`、`matrix-summary.txt`、`wolf-extracted-summary.txt`；`WOLF-r1/2/3\{summary.json, events.log, host-final-gtbox-20261224.log, uia-overlay-open-align-1.json, uia-overlay-before-align-1/2.json, uia-host-pre-align.json, uia-host-post-align-1/2.json, uia-host-post-move-align.json}`（每轮summary原始45KB，全部数值/UIA/日志原文；不含PNG/work） |
| 脚本（repo同外部最终版） | `tools\compat-resolution-align\run-resolution-align-r41.ps1`（47,243B；PS解析0错）、`tools\compat-resolution-align\ROUND41-PLAN.md`；注意repo已有其它代理`run-align.ps1`，非本代理所有/未改 |
| 外部审计根（大截图/运行控制台/完整UIA/log） | `H:\File\DeepSeek\gtbox-audit-20261224\r41-resolution-align\{run-wolf-console.txt, evidence\WOLF-r1..r3\S-*.png, run-resolution-align-r41.ps1, ROUND41-PLAN.md, wolf-extracted-summary.txt, matrix-summary.json/txt}`；隔离work各轮已清，仅留外部evidence |
| 版本核验 | H FileVersion1.87.57.0；ProductVersion1.87.57+487246bb20968892170db5a5bccccdf30f904c7e；SHA256 A2002F70E9FA38FCFAC044C81B4C03DCD25D1137A33B423A683FFC97F762B7C1 |
