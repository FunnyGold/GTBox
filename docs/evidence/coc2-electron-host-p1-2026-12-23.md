# 真实 COC2 Electron P1 调查：H1.87.40/1.87.41 宿主窗/嵌入/关闭残留（task-182 / Round25，2026-12-23）

**结论（根因）：Round17 对 COC2 的 `hostWindowsSeen=[] / embedded=null / status=not-observed / 关闭 sent=False / 残 4 进程` 主要是测试模型与 Electron 架构不匹配，而不是 H 没启动/没创建覆盖层。GTBox 对 Electron 引擎的设计是 `CdPAttach`：游戏为独立 Electron 窗口（不嵌入 WPF 宿主），H 只创建并显示一个 topmost 的 `GTBox 覆盖层`（64×44 浮动按钮，点开 430×560 面板，含状态/日志/结束游戏/关闭工具栏）。Round17 runner 只把标题 `GTBox · *` 的窗口当“宿主”，明确把 `GTBox 覆盖层` 记入 `hiddenTopWindows` 并忽略它，且只在该宿主存在时采样/关闭；因此 Electron 永远找不到宿主、从不采样游戏、从不向游戏/overlay 发关闭，残留是 runner 未发送任何关闭动作。**

本轮在 lead 允许「GUI可测」后用 **H1.87.41 最终安装版**（SHA256 `839AE64686AB26DF890FE1A9174F84CB72A4E636636FDF643DEA4D6719CD87B3`，build-info sourceCommit `45fb4a2c…`）对真实 `E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe` 做了 **2 轮只读实测**（未复制游戏/未备份/未改 COC2/未改产品、版本、未 commit/push/未联网；独立 data/home；结束后无 GTBox/CoC II 残留）。**本轮不改产品，只提交根因/最小修复建议/回归方案。**

## 1. 真实实测（H1.87.41 安装版 + 真实 COC2，2 轮）

证据（外部审计目录，纯文本/截图）：
- 第 1 轮（功能/可访问性）：`H:\File\DeepSeek\gtbox-audit-20261223\evidence\r25-coc2\probe.out.txt`、`overlay-panel.png`
- 第 2 轮（关闭路径）：`...\evidence\r25-coc2-close\close_probe.out.txt`
- 数据隔离：`...\data\r25-coc2`、`...\home\r25-coc2`（均在审计目录，未触 H 真实数据）；测试脚本 `...\r25-coc2\probe.ps1` / `close_probe.ps1`（仅供审计，不在产品仓库）。

### 1.1 第 1 轮（08:28:52–08:29:09，H1.87.41 sha `839AE64686AB`）
- 直接安装版启动 H：主窗 hwnd `0xC0024A`，title `GTBox — 游戏翻译工作台`，rect `320,110,1280×860`；UIA 点击「注入运行」=True。
- **t+0.74s `GTBox 覆盖层` 已出现且 visible**：hwnd `0x150DF2`，rect `1842,54,64×44`，class `HwndWrapper[GTBox;;…]`，title `GTBox 覆盖层` —— **在 CoC2 主窗出现前约 60s 就存在**（warm 这轮几乎同时出现；冷启 r1 07:46:05.744 也是如此）。
- **t+0.74s CoC2 主进程/游戏窗口出现**：主 PID `22216`，cmd `"E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe" --remote-debugging-port=50889`，parent=H 进程 26344；此时 3 个 CoC II 进程（随后 4 个：主+GPU+utility+renderer）；Stderr `DevTools listening on ws://127.0.0.1:50889/...`（Electron 正常输出）。
- **游戏窗口**：`Chrome_WidgetWin_1`，title `coc2electron`（随后变 `CoC2`），rect `0,0,1920×1080`，client `1904×1041`，style `0x16CF0000`，exStyle `0x00000100` — 带标题栏/边框的 framed 窗口，不是 H 的嵌入子窗，也不是真正 exclusive fullscreen。
- **overlay 真在游戏之上（关键）**：在 overlay 中心 `(1866,107)` 调 `WindowFromPoint`→`GetAncestor(GA_ROOT)`，命中 root=hwnd `0x150DF2`、pid `26344`(GTBox)、title `GTBox 覆盖层`、cls `HwndWrapper[GTBox;;…]` → `overlayOnTop=True`（CoC2 主窗 hwnd在此外为 `0xF085C`）。**不是“游戏全屏把 GTBox 全挡住”；topmost 浮动按钮位于 CoC2 上方。**
- **真实鼠标点击 overlay 中心**后：overlay rect 变为 `1468,85,430×560`（面板打开），UIA 读到：`GTBOX · 运行覆盖层`、`COC2 Package / CoC II`、`Electron 独立窗口 · CDP 附加（不改游戏文件）`、`运行/状态/修改/日志`页签、`运行时翻译：无可用译文`、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`、`关闭 ×` 等；面板截图已存 `overlay-panel.png`（OCR 仅识别到标题/引擎行，中文按钮由 UIA 完整读出）。这证明 **Electron 覆盖层/面板真实可用、H 已创建其 Electron 宿主 UI**。
- 本轮后续在独立诊断脚本 `Info(...).Line()` 处报错（测试脚本 bug，非 H/游戏错误）；未继续做关闭；随后只终止我方脚本/进程并清理，未改系统/游戏。

### 1.2 第 2 轮（08:38:51–08:39:21，H1.87.41，同一真实 COC2；验证正常关闭游戏窗）
- H 主窗 hwnd `0x210CB8`；UIA「注入运行」=True；t+0.69s 覆盖层 hwnd `0x2F0DCA` rect `1842,54,64×44`；t+0.69s 主进程 PID `21580`（`--remote-debugging-port=51218`），窗口 `Chrome_WidgetWin_1 title='coc2electron' hwnd=0x4A0A80 rect=0,0,1920×1080 client=1904×1041`；稳定后游戏 4 进程 `21580,19576,21620,8876`；关闭前 foreground=`CoC2` pid21580，overlayAlive=True（H 主窗 visible、非前台）。
- **真实发送 `WM_CLOSE` 到 CoC2 游戏窗口 `0x4A0A80`（用户点游戏窗口 X 的等效路径；Electron 没有 `GTBox · *` 宿主可关）**：`sent=True`。
- **444ms 后**：`overlayGone`（覆盖层已关闭）、`mainForeground`（前台=`GTBox — 游戏翻译工作台`，H PID 7356）、`returnedToMain=True`；主进程与 2 个子进程退出。
- **但 4 个 CoC II 进程中仍有 1 个 helper PID `8876` 在 15s 观察期内未退出**（`gameGoneMs=-1`，`residual=8876`；我们的脚本 finally 只针对本轮游戏路径 PID 清掉它，最后 residual 空）。诊断脚本没记录该 PID 的完整命令行，因此**未确认它是 GPU/utility/renderer/crashpad 哪类**，也未再跑第 3 轮（遵守最多 1–2 轮）。
- 与 Round17 对比：Round17 **完全没向任何游戏/overlay 窗口发送关闭**（`sent=False`），所以 4 个全留；第 2 轮真实关闭游戏窗口后主进程+2子进程正常退出、覆盖层关闭、主窗 444ms 回前台；剩 1 helper 是一个新的、较小的关闭清理候选（需下轮带完整命令行/更长观察确认，可用 overlay 面板「结束游戏」的 tree-kill 路径对照）。
- 结束后实测无 `GTBox.exe`/`CoC II.exe` 残留；真实 COC2 目录 `mtime≥08:28` 新修改文件数 **0**；home/data 均在审计隔离目录。

## 2. 代码级根因/对比

### 2.1 Electron 路径按设计是“独立窗口 + 悬浮覆盖层”，不创建/不嵌入 WPF 宿主窗
- `src\GTBox.Core\Runtime\RuntimeHostPlanner.cs`（L44–54）：
  `case "electron": return new(RuntimeHostMode.CdPAttach, null, null, "Electron：由 GTBox 启动后 CDP 附加注入（游戏窗口独立）");`
  只有 native/unity/godot 等走 `runtimeHostMode.Embed` → `NativeHostWindow`。
- `src\GTBox.App\MainViewModel.Runtime.cs`（L172–192）：`if (plan.Mode == RuntimeHostMode.CdPAttach) { new ElectronHostController(game, project); electron.Start(); ... }`，**从不创建 `NativeHostWindow` / `RuntimeHostWindow` / `GTBox · *` 顶层窗**。
- `src\GTBox.App\ElectronHostController.cs` 顶部 XML（L10–13）："Electron/CDP 运行时宿主控制器（无 Window/XAML）：持有 ElectronRuntimeSession 与从零新前端的 ConstructivistHostOverlayWindow。**游戏仍是独立 Electron 窗口；覆盖层只提供统一的悬浮按钮、三页签、状态/动作与危险确认。**" `Start()` L65–72 立即 `_overlay.Show()`；所以真实观测到覆盖层先出现。
- `src\GTBox.App\HostOverlayAnchor.cs` `ElectronWindowAnchor`（L134 起注释）："外部 Electron 游戏窗口的锚点：**不创建/嵌入 WPF 宿主窗口**，按进程找到主窗口并用客户区定位。窗口尚未出现或是最小化时暂用主屏工作区；进程退出时触发 Closed。" `UseExternalTopmost => true`。
- `src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs`：`Title = "GTBox 覆盖层"; WindowStyle=None; AllowsTransparency=true; ShowInTaskbar=false; Topmost=anchor.UseExternalTopmost; Width=66; Height=46;`。`FollowHost()` 跟随 `ElectronWindowAnchor` 客户区位置；`OnOverlayClosed` 里 `NativeHostWindow.ReturnShellToFront(_overlay)` 负责把主窗带回前台。`ElectronHostController.OnOverlayClosed/OnGameExited`：游戏自行退出或关闭工具栏时 `StopAsync(killGame:false)`（仅断开 CDP，不主动结束游戏）；「结束游戏」动作为 `StopAsync(killGame:true)`（`_process.Kill(true)` 杀主进程树）；「关闭工具栏」=只断开 CDP、游戏继续运行。
- `ElectronRuntimeSession.BuildStartInfo`：`--remote-debugging-port={port}`，Remove `ELECTRON_RUN_AS_NODE`，正常 `Process.Start`；`StartAsync` 90s 内轮询 `/json/list` 找 `type=page` 并 `Runtime.enable/Page.enable`，超时或失败时清理本次 proc 树。真实 COC2 命令行确有 `--remote-debugging-port=50889/51218`（H 启动），Stderr 有 DevTools listening；无 `ELECTRON_RUN_AS_NODE`/端口冲突证据；游戏能正常加载其窗口（`coc2electron`→`CoC2`）。

### 2.2 Round17 runner 的 Electron 盲区（直接解释全部异常指标）
`tools\compat-library-triage5\run-actual-host.ps1`（H1.87.40 两轮使用）：
- 主窗识别 L344 排除 `GTBox 覆盖层`（只认 >400×250 且 title 非 `GTBox · *`、非覆盖层的窗）— H 主窗被识别，ok。
- 循环 L402–421：`if ($w.title -eq 'GTBox 覆盖层') { hiddenTopWindows += ...; continue }`；仅 `GTBox · *` 记入 `hostWindowsSeen` 并设 `$hostSeen`。**Electron 根本没有 `GTBox · *` 窗（真实只有 `GTBox 覆盖层`），所以 `hostWindowsSeen=[]`、`$hostSeen=null`。**
- `Save-Stage` L184–185 依赖 `Get-HostWindow`（L176–179 只找 visible title `GTBox · *`）；无 host → 不采样 OCR/pixels/stages，故 `status=not-observed`、无 COC2 OCR/画面、无嵌入检测（`embedded=null` 是因为 `$hostSeen` 永远 null）。嵌入检测 L433–443 只查 host 子窗；Electron 独立顶层窗本来也不会有嵌入子窗。
- 关闭 L517–532：`$hBefore = Get-HostWindow`（null）→ `if ($hBefore) { UIA/UIA/WM_CLOSE } else { $action='无宿主窗口可关'; $sent=$false }`。**从未向 CoC2 的 `Chrome_WidgetWin_1` 或 `GTBox 覆盖层` 发过 WM_CLOSE/UIA 关闭**。之后 `gameGoneMs=-1`、残留 4 个进程、foreground 仍是 `CoC2` 是必然；`hostGoneMs=304/307` 只是空的 hostHwnd 集在循环首轮被记为“host 不存在”，不代表任何宿主窗口关闭。
- **这是本轮 P1 的直接根因**：Round17 报告中的 `hostWindowsSeen=[]`、`status=not-observed`、`embedded=null`、`sent=False`、`hostGoneMs≈304`、残 4、`foregroundAfter=CoC2` 全部与 runner 对 Electron 的判定一致；H 的 Electron overlay 实际可见且 existed at t+0.74s（真实 H1.87.41 实测；r17 H1.87.40 日志也显示 `GTBox 覆盖层 vis=True rect=1842,54,64×44` at 07:46:05.744 / `78,78,64×44` at 07:51:35.631 — Round17 只把它放入 hiddenTopWindows 而忽略）。
- **对比已成功的 Electron Sunmeadow**：同一 `ElectronHostController`/`ElectronWindowAnchor` 路径。此前回归用的 `tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1` 是 Electron-aware：启动真实 H 后按 `Sunmeadow Ranch.exe` 找独立游戏窗口、单独记录 `GTBox 覆盖层`（同 64×44 浮动窗），并 **对游戏窗口 hwnd 发 WM_CLOSE**；实测 `round10-house`/`round10-claire` 等 PASS（`gameGone≈613–1691ms, overlayGone≈1112–1140ms, mainForeground≈1112–1140ms, residual=[]`，见 `docs\evidence\electron-typerwriter4-2026-12-22.md` §2.4 及工具脚本）。Electron 不嵌入、覆盖层 64×44 在 Sunmeadow 上也是正常设计；差别只是 Sunmeadow 窗 160,90,1600×900 不遮满屏，而 COC2 自建窗口占满 1920×1080 且标题 `CoC2`。Round17 runner 对 Sunmeadow 从未用同一 `run-actual-host.ps1` 验证过，故把 Electron 的“无宿主”误判为 P1。

### 2.3 为什么 COC2 看起来“独立全屏占前台”
- CoC2 `resources\app\main.js`：`new BrowserWindow({ width:1920, minWidth:640, height:1200, minHeight:360, frame:true, closable:true, autoHideMenuBar:true, webPreferences:{preload:...} })`；在 1920×1080 桌面上 Windows/Electron 将超尺寸窗口限制到 `0,0,1920×1080`。实测 `style=0x16CF0000`、`client=1904×1041`（比外框少边框/31px 标题栏）证明是 **frame:true 的窗口被夹到桌面大小**，并非真正无边框全屏；`main.js` 另有 IPC `fullscreen()`/`unfullscreen()`，页面入口 `103.7add….js` 在 `isElectron && _updateFullscreen()` 时仅当 `Options.systemOptions.displayMode===1` 才调用 `electronAPI.fullscreen()`；675…大包里默认 `systemOptions.displayMode:0`（窗口模式），本轮审计 home 为全新、无保存覆盖 → 默认窗口模式；所以占满屏主要是 `width:1920,height:1200,frame:true` 被 OS 夹取，不是 H 隐藏/放入全屏。Electron overlay `Topmost=true` 在它之上（实测 WindowFromPoint 命中 overlay）→ GT 浮动按钮可用；H 主窗仍在后台（visible），非被销毁。
- 包结构：`CoC II.exe` 136,189,440B 是正式 Electron 主程序（不是 launcher），`resources\app\` 为**未打包目录**（无 `app.asar`）：`package.json{name:"coc2electron",version:"0.9.7",main:"main.js"}`、`main.js`1,634B、`preload.js`419B、`index.html` 3,830B、~100 个 JS（入口 `103…js`、大包 `673…js` 等）；同目录 `COC2 CN.exe`/`COC2 CN NoSandbox.exe`/`translator\` 是第三方汉化/启动器包装（本轮未用、未运行），`CoC II.exe` 原始 Electron 本身可正常起窗/加载页面标题；无需额外启动参数；未发现加密 asar（无 asar）/端口冲突；`--remote-debugging-port=50889/51218` 由 H 正常附加成功（DevTools listening + 前述独立窗口）。
- **H 无日志落盘**：`ElectronHostController.Log()`（L362–369）只做 `_log += line`（内存；overlay 的「日志」页/复制诊断使用），全类无写文件；`ConstructivistHostOverlayWindow` 也不落盘日志。审计 `data\coc2-h18740*\logs\` 为空是符合代码的；不是 H 没运行。需注意：这使 runner/自动化无法从磁盘判断 H 是否附加/注入/失败；真实 overlay「运行」面板是唯一状态来源（本轮 UIA 读到面板和按钮，但未专门读状态值文本，附 `overlay-panel.png`）。
- **残留 1 helper 观察（第 2 轮）**：真实 `WM_CLOSE` 游戏窗口后，H overlay 444ms 关闭、主窗 444ms 回前台，主进程+2 helper 退出；15s 后 1 个 `CoC II.exe` PID8876 仍在（finally 我们清理，最终无残留）。可能为 GPU/utility/renderer/crashpad 等子进程延迟/未退出（未记录它的 CommandLine，未确认）；与 Round17 的“4 进程全残”不同层，但值得后续观察与清理 hardening。

## 3. 最小修复建议（本轮不改产品；供 lead 下轮落地）

### 3.1 首选（低风险，修测试/验收模型；应解决这次 P1 报告）
1. **把 `tools\compat-library-triage5\run-actual-host.ps1`（或新 Electron runner）加上 Electron 分支**：
   - `engine`/`RuntimeHostPlanner` 判定 `electron` 或存在 `GTBox 覆盖层` 无 `GTBox · *` → 走 `electron-external-overlay`；
   - 将 `GTBox 覆盖层` 记为 `electronOverlay`（不再只丢 hiddenTopWindows），等待并通过真实鼠标点开面板读 UIA/截图（`GTBOX · 运行覆盖层` 面板含状态/日志/按钮）；
   - 采样目标直接用游戏主 PID 的顶层 `Chrome_WidgetWin_1`（`CompatAspect.WinAspect.AllOfPid(mainPid)`），OCR/pixels/embed 判定不再要求 WPF 宿主/子窗；`hostWindowsSeen` 对 Electron 可记 overlay/说明“无嵌宿主（by design）”；
   - 关闭测试对 **CoC2 游戏窗口 hwnd 发 WM_CLOSE**（或点开 overlay 面板后 UIA 点「结束游戏」走 `StopAsync(killGame:true)`），分别观测 `gameGoneMs`、`overlayGoneMs`、`mainForegroundMs`、`returnedToMain`、`residual`；不要用 `GTBox · *` host 是否存在来判定 Electron 失败。
2. 验收报告/看板把 Electron 的 `embedded` 标成“不适用（独立窗口）”，只按“实际 overlay 可用 + 游戏窗口可采样 + 关闭游戏后回主窗/清理”判 P0/P1；Sunmeadow 与 COC2 都用同一 Electron runner 回归。

### 3.2 产品侧最小 hardening（可选；如果希望统一关闭/诊断体验）
1. **日志落盘/可自动化读取**（`ElectronHostController.cs`）：`Log(msg)` 除 `_log` 外追加到 `Path.Combine(AppPaths.DataDir, "logs", "electron-host.log")`（UTF-8，带时间/游戏名；注意失败不影响主流程，文件打开用 append+share/异常 catch）；或给 overlay 状态/日志 TextBlock 设 `AutomationProperties.AutomationId`（如 `electron-status`、`electron-log`）并让 UIA ValuePattern 可读，runner/诊断即可免截图。此改动很小，不改现有行为。
2. **关闭残留 helper 的后续确认/hardening**（证据仅 1 helper 15s 未退，不确认根因）：可先在下轮真实测试记录 `WM_CLOSE` 后 residual 进程完整 `CommandLine` 并多等 30s，区分为 GPU/crashpad 等的正常延迟还是真泄漏；若确认泄漏，在 `ElectronHostController.OnGameExited/OnOverlayClosed` 仅当 `session.HasExited` 且该 PID 仍属于**本轮启动的游戏路径/创建时间**时，做一次短宽限（1–2s）的 `Process.GetProcessById(...).Kill()`/按子进程 CommandLine 匹配 game exe 清理，不要泛杀所有同名进程；或启动时把 Electron 进程放入带 `KILL_ON_JOB_CLOSE` 的 Job Object，由 OS 收尾子进程树（更彻底、改动较大）。`EndGameAsync` 的 `session.StopAsync(killGame:true)` 已用 `_process.Kill(true)` 杀树，可对比验证。
3. **不要**为了 runner 的 `GTBox · *` 检测而假装建 WPF 嵌入宿主/改 overlay 标题：Electron 无嵌入是明确设计（`RuntimeHostPlanner`/`ElectronHostController` 注释），给 overlay 改名为 `GTBox · *` 会让 runner 把 64×44 浮窗误当宿主、截错图/发错关闭语义（关闭 overlay 是“仅断开 CDP，游戏继续”）；避免此项。

## 4. 必要自检/回归方案（下轮若落地 3.2）
- 若只改 runner/验收：无需产品 selftest；直接用改好的 Electron-aware runner 回归真实 COC2（1 warm）+ 真实 Sunmeadow 或已有 Electron 样本，断言：`electronOverlaySeen=true`、`overlayOnTopAtCenter=true`、真实点开面板 UIA 含 `GTBOX · 运行覆盖层`/`结束游戏`/`关闭工具栏`/状态行；`gameWindow` 存在且能采样；`WM_CLOSE gameWindow` → `overlayGone`、`mainForeground`、`returnedToMain=true`、游戏路径 residual（允许短宽限清理后）=0；`COC2` 目录新增修改=0；结束后无 GTBox/CoC 残留。
- 若加 `ElectronHostController.Log` 落盘：加最小纯自检（临时/隔离 data 下调用可测日志 writer 或 source 断言 `electron-host.log`/AppPaths.DataDir；不要写真实 H data）；完整 Debug selftest（当前 1.87.41 基线按 lead 最终报告）与 H 实装 smoke；确认日志不含敏感信息、异常不抛。
- 若加 helper 清理：最小断言/纯判定测试（只清本轮启动 PID/CreationDate 后仍存活的子进程；不误杀其它 CoC/Electron；宽限时间/已退出为 true 不抛）；真实两样本回归; 观察 30s。
- 本轮已验证 H1.87.41（仅 #19 fallback 改动）Electron 路径与 1.87.40 同；未改 H/产品/版本/commit/push/网络；真实 COC2 目录新增修改 0；审计隔离 data/home 留存 `H:\File\DeepSeek\gtbox-audit-20261223\data\r25-coc2` / `home\r25-coc2`；最后无 GTBox/CoC II 进程。

## 5. 证据/文件索引
- 报告：`docs\evidence\coc2-electron-host-p1-2026-12-23.md`（本文件）。
- Round17 原始：`docs\evidence\library-actual-triage17-2026-12-23.md`、`tools\compat-library-triage5\evidence\round17\*`、`H:\File\DeepSeek\gtbox-audit-20261223\logs\r17-host-coc2*.log`（其中 r1 07:46:05.744、r2 07:51:35.631 的 `覆盖层：… GTBox 覆盖层 vis=True` 已在 key-lines 证实）。
- 本轮实测：`H:\File\DeepSeek\gtbox-audit-20261223\evidence\r25-coc2\probe.out.txt` + `overlay-panel.png`（round A：overlay t+0.74s、z-order on top、面板 UIA）；`...\evidence\r25-coc2-close\close_probe.out.txt`（round B：WM_CLOSE→444ms overlayGone/mainForeground/returnedToMain、residual 8876）；`...\r25-coc2\probe.ps1`、`close_probe.ps1`（审计脚本；首版 probe 在 Info().Line 报错未写 result.json，原始 stdout 已归档；未影响产品/游戏）。
- 源码（只读）：`src\GTBox.Core\Runtime\RuntimeHostPlanner.cs`、`src\GTBox.Core\Runtime\ElectronRuntimeSession.cs`、`src\GTBox.App\MainViewModel.Runtime.cs`、`src\GTBox.App\ElectronHostController.cs`、`src\GTBox.App\HostOverlayAnchor.cs`、`src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs`（ReturnShellToFront）、`tools\compat-library-triage5\run-actual-host.ps1`（L176–185/344/402–443/517–557）；`tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1` + `docs\evidence\electron-typerwriter4-2026-12-22.md`（Sunmeadow Electron-aware PASS 对照）。
- 真实 COC2（只读，未改）：`E:\Other\Game\合集\老画风\COC2 Package\`；`resources\app\package.json`/`main.js`/`preload.js`/`index.html`/`103.7add….js`/`673.c301….js`；`CoC II.exe` 136,189,440B；同目录 `COC2 CN*.exe`、`translator\` 为汉化包装未使用。H1.87.41：`H:\Game\Other\GTBox\build-info.json`（sourceCommit `45fb4a2c…`，2026-12-23T00:14:13Z），EXE SHA256 `839AE646…CD87B3`。

## 6. 边界/未验
- 本轮仅 2 轮真机（H1.87.41 + 真实 COC2，warm）；未跑冷启 61s 分支（Round17 已测冷启，本轮 warm 0.69s 出现）；未测 overlay「结束游戏」按钮点击（需面板 UIA 确认弹窗）；未读 UIA ValuePattern 的具体状态文字（仅 UIA 读到面板/按钮/标题；状态是否“已附加”未直接读出，截图 OG 也仅部分识别）—下轮 runner 适配时可加 ValuePattern/日志落盘直接读。
- 第 2 轮 `WM_CLOSE` 后残留单 helper PID8876 未识别（未记录 CommandLine/未等 30s+），不能断定为产品泄漏或正常延迟；需按 §3.2/§4 跟进。
- 本轮不改产品/版本/不提交/不联网；报告只新增至 `docs\evidence\coc2-electron-host-p1-2026-12-23.md`，未修改已提交文件；真实 COC2/原件/H 真实数据未动；无 GTBox/CoC 残留。
