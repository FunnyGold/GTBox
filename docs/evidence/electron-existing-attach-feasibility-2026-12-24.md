# 已运行 Electron 进程附加可行性（Round53，2026-12-24）

- 只读调研；未改产品、未跑GUI/游戏；对照 `ElectronRuntimeSession.cs`、`ElectronHostController.cs`、`MainViewModel.Runtime.cs`、`CdpClient.cs`、`tools\compat-electron-sunmeadow`、`SelfTest.Electron.cs`。
- **结论：可行，中小工程（估计 ~300-450行/3个产品文件+纯自检），建议作为独立小轮开发；必须真实 Electron E2E 后才算完成；8min内不建议仓促实施。真实 Sunmeadow 原件在本机存在，可做端到端；当前无需假装“没有样本”。**

## task233 实现后复核（08:50，尚在 chona 工作树未提交；最终结论：**Ship，无剩余 must-fix**）

- **实现范围**：新增 `src/GTBox.Core/Runtime/ElectronAttachDiscovery.cs`（~14KB，纯parser/filter/URL校验/隐藏CIM发现/ProbePages）；`ElectronRuntimeSession.cs` +111（`AdoptedExisting`/`ShouldKillOnStop`/`ConnectExistingAsync`/Stop&Dispose不杀）；`ElectronHostController.cs` +115/-?（attach-only ctor配置/PID路径校验/expectedPageUrl+targetId pin/断开附加/失败不杀/Core日志）；`MainViewModel.Runtime.cs` +74（Electron discovery/页面确认/无端口Info/OpenHosts去重/project空可只连）；`SelfTest.Electron.cs` +61（3条新断言）。无 wpftmp/无产品文件外副作用。
- **审查发现并已修的需求缺口**：初版确认框只有PID/端口/标题，没有页面URL，且ConnectExisting在确定后自行选第一valid page；已消息lead+chona。当前已补：`ProbePagesAsync`（GET `http://127.0.0.1:{port}/json/list`，仅1.2s只读、不建CDP/不注入；校验ws loopback同端口+page白名单）在发现阶段填充候选`Page`；确认框列出`PID · 端口 · 页面 {URL} · 标题 · 启动时间`，说明固定只附确认页；Controller传`attachPageUrl`/`attachTargetId`→`ConnectExistingAsync(expectedPageUrl,expectedTargetId)`双重精确匹配，找不到即失败不回退其它页面。无有效页面时MainVM独立Info（列出带端口PID/端口，不连/不启动/不杀）。`IsValidAttachTarget`现接受file under game.RootDir、loopback http(s)、以及Electron自定义`app://`（Sunmeadow真实页面为`app://game/game.html?campaign=sunmeadow-ranch`）；拒绝外网http/目录外file/about/devtools/非loopback或错端口ws。
- **安全/不杀边界已确认**：ConnectExisting仅`http://127.0.0.1:{port}/json/list`与校验后的ws（loopback+同port），port 1..65535；`HasUnsafeDebugAddress`拒绝`--remote-debugging-address`非loopback候选；不扫描其它端口/不启动；所有失败/取消只Dispose Cdp/Process句柄不Kill；`AdoptedExisting=true`时`ShouldKillOnStop`永false，StopAsync(killGame:true/false)与DisposeAsync均不Kill；正常自启`AdoptedExisting=false` Stop(killGame:true)仍Kill、killGame:false原行为不变；Controller attach前复核MainModule路径==game.ExePath；`_adoptExisting`下参数不合法直接失败不落入自启；EndGameAsync对附加走killGame:false/标签「断开附加」确认只断CDP不结束，CloseToolbar/OnOverlayClosed/OnGameExited均false；成功后才Core.Log.Info/失败Core.Log.Warn；MainVM OpenHosts去重且取消零副作用；project空只连接不伪造译文；无Loading。普通自启文案/结束游戏kill true/CloseToolbar不杀静态未变；MZ/Twine原不支持Info未动；普通无port Electron仍不支持，仅把旧通用提示换成更明确的“无调试端口/如何启动”路径提示（行为不启动/不探测/不杀）。
- **fresh selftest**：`r53-electron-existing-attach\chona\build-debug\selftest.log` **1557/1557 PASS**；3条新断言：parser matrix（= / 空格 / 大小写 / 引号 / 多次最后 /0/65536/-1/abc/缺值/缺省+unsafe address检测）；FilterSameExe（同exe全路径+非`--type=`子进程+有效port；其它exe/无port/=0/子进程跳过）；IsValidAttachTarget（file under root/loopback http/app://通过；非loopback ws、错port、目录外file、远程http、about拒绝）+ShouldKillOnStop真值表。Target text仍写"file/loopback http/Electron app://通过"（测试通过）。
- **真实 Electron E2E（Sunmeadow Ranch，`tools`外 audit `r53-electron-existing-attach\chona\evidence\Sunmeadow-r53\summary.json`，08:47重跑，已读）**：手动以`--remote-debugging-port=9333 --user-data-dir=<隔离>`启动真实原件（**须移除继承的`ELECTRON_RUN_AS_NODE=1`**；首轮手动启动报`bad option`即此env，不是游戏/产品不支持；产品BuildStartInfo原本会移除；chona修脚本后正常）。**11/11 checks True**：`confirm-lists-pid-port-title`、`confirm-lists-page`（UIA confirmText实读：`1. PID 15328 · 端口 9333 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch · 启动于 08:47:04`，并含只注入/不嵌入/不重写/不启动新进程/断开不结束/无译文只连/固定页面/普通双击无port说明）、`confirm-capability-honest`、`cdp-attach-logged`（`[08:47:09] INFO 显式附加已运行 Electron…PID15328端口9333页面app://…`）、`overlay-attached-disconnect-label`（「断开附加」可见、无「结束游戏」）、`no-new-electron-from-attach`、`dedup-activates-existing-no-second`、`disconnect-keeps-existing-electron-alive`（断开后原Electron rootAlive=True/windowVisible/同进程集）、`disconnect-returns-main`（overlayGone416ms/mainVisible）、`reattach-same-instance`（同实例再次附加成功）、`h-exit-keeps-electron`（GTBox退出原Electron仍活；之后仅测试脚本cleanup强杀自有进程树）。首轮两个False（confirm-lists-page/cdp-attach-logged）是脚本正则未含真实`app://`及日志找`已显式附加`措辞，更新断言重跑全绿；非产品bug。
- **静态残余（非阻断）**：①真实E2E当前项目无译文（overlay“无可用译文”），验证了真实CDP附加/断开/重连/保活，但**非空词典译文实际DOM注入/开关/统计**未在本轮E2E证明（复用既有InjectAsync路径）；library/后续可用seed译文补。②无port普通启动→诚实Info、错误端口/页面不杀、正常自启结束游戏kill真机未在本E2E覆盖（纯断言/静态已查）。③`DiscoverAsync`隐藏powershell CIM 4s，权限/执行策略失败安全返回空但主窗文案可能写“未检测到”而非权限提示；`Process.GetProcessById`未显式Dispose小句柄（非阻断）。④`app://`不校验页面路径归属（同exe主进程+explicit loopback port授权下接受；如需更严可要求匹配asar/app名，但真实Sunmeadow需要app://）。⑤MainVM StatusText“正在附加…”成功后不更新；可后续优化。⑥PID复用极小窗口已由MainWindow路径校验缓解（不可读时忽略）；ConnectExisting仍依赖Controller校验。**结论：task233静态复核Ship，无剩余must-fix；建议chona冻结/lead归档，library可用备用脚本做安装版真实E2E与译文注入补强。**

## 1. 当前现状（为什么现在一律不支持）
- `RuntimeHostPlanner` Electron=`CdPAttach`，`NativeEmbedSession.SupportsExplicitAttach`只返回`Embed`；`MainViewModel.AttachRunningGameAsync`非Embed直接Ui.Info不支持（含 Electron）。
- `ElectronRuntimeSession` 注释明确只支持 GTBox 启动：`StartAsync` FreePort→`Process.Start`带`--remote-debugging-port`→等`127.0.0.1:{port}/json/list`→`CdpClient.ConnectAsync`→注入；构造函数私有需 `Process`；`StopAsync(killGame:true)`/`DisposeAsync`会 `_process.Kill(true)`；无外部 attach/port连接API。
- `ElectronHostController.StartAsync`总是`FreePort`+`ElectronRuntimeSession.StartAsync`；`EndGameAsync`=`StopAsync(killGame:true)`，`CloseToolbarAsync`/`OnOverlayClosed`/`OnGameExited`已killGame:false；`OpenHosts`去重；`ElectronWindowAnchor.Bind(pid,HasExited,MainWindowHandle)`。

## 2. 真实样本/证据可用性
- **真实原件存在且未运行**：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe`（188,784,640B）。旧隔离副本 `H:\File\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow` 已不存在；README旧隔离根 `E:\Downloads\...`也不存在。可直接用原件/或由library建隔离副本并带隔离`--user-data-dir`（注意旧README：Electron可能不认隔离APPDATA，使用真实`%APPDATA%\Sunmeadow Ranch`；必须避免污染/备份原件、仅测试临时profile）。
- 仓库自检夹具只有 `tests/fixtures/GameAsar/resources/app.asar` **913B**，`SelfTest.Electron.cs`只测ASAR提取/模板UI，无真实Electron二进制；`tools\compat-electron-sunmeadow`历史有真实端到端脚本/CDP探针/证据，可复用探针经验。**没有真实Electron E2E就不能把此功能标记通过，自检仅覆盖解析/决策。**

## 3. 最小可交付设计（明确给chona）

### A. `ElectronRuntimeSession.cs`（~150-200行）
- 新增 record `ElectronRunningCandidate(int Pid, int Port, string Title, IntPtr WindowHandle, string PageUrl/Title? 或由Probe得到)`。
- `FindRunningCandidates(game)`：
  - 仅枚举与`game.ExePath`完整路径相同的进程（防其它目录/其它游戏）；**跳过 `--type=` 的 renderer/gpu/utility 子进程**（Electron主/浏览器进程才有远程调试端口和主窗）；要求可见顶层主窗（`MainWindowHandle!=0`/IsWindowVisible 或复用 ElectronWindowAnchor/Process.MainWindowHandle；无窗/权限读不到→跳过）。
  - **读命令行**：项目无 `System.Management` 包，需P/Invoke读只读命令行（如`NtQueryInformationProcess(ProcessCommandLineInformation=60)`；注意x64/x86缓冲区/UNICODE_STRING、访问拒绝catch跳过并记“无法读取命令行/权限”提示）；不要为了这个引入在线NuGet依赖。
  - 严格解析显式 `--remote-debugging-port=NNN`（可兼容 `--remote-debugging-port NNN`，Chromium实际等号形式；大小写按Chromium惯例；拒绝0/非数字/不在1..65535；多个取首个/仅一个明确；**绝不做端口扫描**）。
  - 如果命令行含 `--remote-debugging-address=` 且值不是 `127.0.0.1`/`localhost`/`::1` → 对该候选拒绝/明确警告（不能把暴露0.0.0.0的调试端口当安全本地附加；至少不自动接受）。
- `ProbeAttachAsync(candidate)`（可在MainVM确认前调用，结果放入确认框）：对 `http://127.0.0.1:{port}/json/list` 短超时(3s)GET；解析`type=="page"`，跳过`devtools://`；选页面（多个时列出URL/标题供确认/选择；最小可只接受第一页并在确认显示）；校验`webSocketDebuggerUrl`：
  - URI必须是`ws://127.0.0.1:{port}/...`（或localhost严格解析为loopback），**host非loopback/port不符拒绝**；
  - 页面URL安全校验：`file:`路径应位于 `game.RootDir`/包含其`app.asar`；`http(s):`仅允许loopback host；其它陌生远程URL拒绝或至少显著警告（建议首版拒绝，保守）；若是`app://`等自定义 Electron scheme，可允许但仅当PID/端口来自确认且展示完整URL；最好白名单game root/file或loopback。
  - 查询`/json/version`可选，确认Browser含`Electron/`或至少端口确为该Electron进程（无System.Management下部分验证）；**不连接未确认端口**。
- `AttachAsync(GameEntry game, int port, int expectedPid, IntPtr expectedHwnd, string expectedPageUrlOrId, CancellationToken ct)`：
  - 重验expectedPid同exe全路径、仍活、expectedHwnd可见且属该PID（用已有Win32 helper/GetWindowThreadProcessId）；重验端口1..65535；
  - 仅连 `http://127.0.0.1:{port}/json/list`（无任意host），找到与确认的页面URL/target id/wsUrl完全匹配的page；找不到抛可读错，**不回落其它页面/端口/不启动进程**；
  - `CdpClient.ConnectAsync(new Uri(wsUrl),ct)` + `Runtime.enable`/`Page.enable`；失败catch只Dispose已连Cdp，**绝不Kill/不启动**；
  - 构造session持有现有`Process.GetProcessById(pid)`（只读句柄），新增 `_ownsProcess=false`（外部附加）；`AttachExisting=true`/public属性如需。**启动路径StartAsync保持`_ownsProcess=true`原样。**
- **所有权最小改造**（最易回归处）：`StopAsync(killGame)`若`!_ownsProcess`：无论killGame都**不Kill**，只`await _cdp.DisposeAsync()`，可Dispose Process句柄（不杀）；`DisposeAsync`同样对`!_ownsProcess`只DisposeCdp/Process，不Kill。确保`OnGameExited`/`CloseToolbar`/`OnOverlayClosed`用false不受影响。

### B. `ElectronHostController.cs`（~60-100行）
- ctor新增可选 `bool attachExisting=false, int attachPort=0, int attachPid=0, IntPtr attachHwnd=default, string? attachPageUrl=null`（默认false不影响现有自启调用）。
- `StartAsync`开头分支：若attachExisting→Log“附加运行中 Electron…（仅CDP注入，不启动/不写回/不结束游戏）”；`session=await ElectronRuntimeSession.AttachAsync(_game,attachPort,attachPid,attachHwnd,attachPageUrl)`（不FreePort/不StartAsync/不Process.Start）；失败`_startFailed=true`、Log、不动原进程/不kill；成功后续`_session/ _pageUrl/_anchor.Bind(session.ProcessId,...)/InjectAsync/Stats`原流程复用；`_port=attachPort`。启动失败时overlay已有错误显示；可按需保留/可点关闭；取消/关闭overlay时`StopQuietly(false)`只断CDP。
- `_attachOnly=attachExisting`；`BuildActions`：
  - 若_attachOnly：原「结束游戏」改 Label **「断开附加」**、Confirm“只断开CDP注入与悬浮工具栏，不会结束你已经打开的 Electron 游戏。继续断开附加…？”、Execute走`CloseToolbarAsync`（或共用新方法，killGame:false）—最安全；`关闭工具栏`仍可保留/也可同一动作；
  - 若不attachOnly：保持原文案/`EndGameAsync` killGame:true。
  - 或`EndGameAsync`内部`killGame:!_attachOnly`+文案/Confirm条件；务必保证附加路径任何按钮/自动关闭都**不Kill**。建议首版直接让_attachOnly的danger动作走`CloseToolbarAsync`，避免误用EndGameAsync。
  - `SessionDisabledReason`/日志/状态详情应区分“附加已运行 Electron（仅注入译文，不拥有进程）/断开不结束游戏”；overlay header可以保留但详情注明外部附加。
- `OnOverlayClosed`已`StopQuietlyAsync(killGame:false)`安全；`OnGameExited`已false安全；`DisposeAsync`外部不杀见A。

### C. `MainViewModel.Runtime.cs`（~70-110行）
- `AttachRunningGameAsync`在`plan=RuntimeHostPlanner.Plan(game)`后：若`plan.Mode==CdPAttach`→专走 `AttachRunningElectronAsync(game, plan)`；若其它非Embed保留原诚实Ui.Info（MZ/Twine/普通双击无port提示可保留/更具体）；Embed走原逻辑不变。
- Electron分支：
  1. `Busy`/SelectedGame/后台project加载同原；先查 `ElectronHostController.OpenHosts.FirstOrDefault(h=>h.Game.Id==game.Id && !h.IsClosed)`→存在则Activate+StatusText/Ui.Info“已有 Electron 悬浮宿主，已切到前台，不会重复附加”；如普通 NativeHost 同游戏开着可选提示/不让双宿主。
  2. `ElectronRuntimeSession.FindRunningCandidates(game)`→空：`Ui.Info`明确“未检测到已以远程调试端口启动的本游戏 Electron。\n普通双击/Steam 启动没有 `--remote-debugging-port`，GTBox无法事后打开；请关闭后用「运行（CDP）」由GTBox启动，或以 `--remote-debugging-port=<端口>` 启动后再点附加。\n本次不会扫描端口/不会启动/不会改动任何进程。”；权限读不到命令行也给提示；不创建host。
  3. 候选→逐个/首个Probe得到页面URL/标题；多候选/多页面列PID/端口/页面URL/标题（可按首个或让用户选；诚实）。
  4. 确认对话框：列PID/端口/页面URL/标题；明确“只通过本机CDP注入译文/悬浮工具栏，不嵌入、不启动、不改写游戏文件；断开/取消/关闭不结束你已打开的Electron游戏；仅连接本机确认端口；需要游戏本身以--remote-debugging-port启动；日区启动不适用；没有译文时仅附加可随后注入？”；无译文时说明“项目暂无译文，只附加不注入”；取消零副作用。
  5. 确认后再次OpenHosts去重；获取/加载当前project（同InjectRunCore的Project null fallback；无project也可empty dict）；`new ElectronHostController(game, project, attachExisting:true, attachPort:c.Port, attachPid:c.Pid, attachHwnd:c.Hwnd, attachPageUrl:probe.PageUrl).Start()`；`StatusText="附加运行中 Electron…（仅注入译文，不结束原游戏）"`；**不要先写成功日志**；可写Core.Log.Info“显式附加 Electron 尝试：PID/port/page/only CDP”；控制器成功后写成功/置overlay；失败保留诚实错误不杀。重复附加/关闭后重开测。
  6. 原Embed确认文案helper可复用新增Electron专用纯文案helper（列PID/端口/页面）；非Electron支持说明更新：不再说 Electron一律不支持，而是说“未检测到开启调试端口的Electron/需以port启动；普通双击无法附加”。
- `RuntimeHostPlanner.Plan.Reason` Electron现“由GTBox启动后CDP附加注入”；UI可更新为“支持GTBox启动或已带--remote-debugging-port的已运行实例附加（需确认）”，自检/文案同步。

### D. 自检/测试点
- 纯helper：命令行解析（`--remote-debugging-port=9222`、`--remote-debugging-port 9222`、大小写/引号、0/65535/65536/非数字、无port、`--type=renderer`排除、多个port取法、`--remote-debugging-address=0.0.0.0`拒绝、同exe路径比较、权限null）；WS URL/页面URL校验（127.0.0.1:<port>通过；localhost?；127.0.0.2/外网/错port/非ws拒绝；file under RootDir/app.asar通过；remote https拒绝/warn）；ownership逻辑（`_ownsProcess=false`时Stop(true)/Dispose不调用Kill；true时保持kill）；控制器_attachOnly动作Label/Confirm/执行分支（可纯helper，若抽）。
- 真实E2E（必须）：手动带`--remote-debugging-port=<临时空闲端口>`启动真实Sunmeadow（记录PID/窗口/端口；避免与其它进程冲突；隔离profile）；H启动→「附加运行…」→若支持 Electron分支应显示候选PID/端口/页面URL确认→确定→overlay出现/已附加日志→加载/注入译文（用旧seed project或标题测试）→切换开关/统计→点「断开附加」确认→overlay关闭、CDP断、**Sunmeadow PID仍alive、无新Electron进程（new PIDs=[]）**、GTBox主窗仍alive；重复附加≥2；无port普通启动→无候选诚实Info不弹/不启动/不扫描；错误port或无page/非游戏target→拒绝，不kill原进程；关闭GTBox/overlay不杀外部；若失败后重试仍可手动port附加。必须才可称完成；仅有selftest不足以通过。
- 现有启动路径回归：「运行（CDP）」仍启动/注入/结束游戏kill自有进程；CloseToolbar不杀；自检原Electron断言不回归。

## 4. 安全边界（必须落实）
- 仅读取同exe主进程命令行（read-only，权限失败跳过+提示）；**不扫描端口/不做任意端口探测/不连接非127.0.0.1**；仅接受显式`--remote-debugging-port`且1..65535；WS目标必须`ws://127.0.0.1:{同port}/...`；页面URL白名单（file under game.RootDir/app.asar或loopback http；陌生远程拒绝）。
- 命令行`--remote-debugging-address`非loopback→拒绝候选（防暴露CDP）；不自动加`--remote-allow-origins=*`等。
- **确认框必须告知CDP能在页面执行JS**、仅用于该游戏译文/统计；用户点确定才连接；取消/失败不连接/只断已连接Cdp、**任何路径不Kill外部进程/不启动**。
- 不写回/不改游戏文件（RuntimeInjection仅DOM/JS运行时）；不杀/不隐藏用户Electron窗口（overlay独立跟随窗口）；RunInJapanese不适用；不自动fallback到launch。
- 外部进程ownership字段必须在Stop/Dispose/EndGame/Close全路径生效；`Process.Dispose`只释放句柄不终止进程（确认 .NET Dispose不kill）。

## 5. 范围/工期/结论
- 复杂度中等：**3个产品文件+自检（可加`SelfTest.ElectronAttach.cs`），约300-450行**；真正难点不是CDP（已有），而是①C#读命令行（项目无System.Management，要NtQueryInformationProcess P/Invoke，权限/位数/UNICODE_STRING安全）②Electron多进程/多页面pin与URL校验③`ElectronRuntimeSession` ownership避免误杀（EndGameAsync/DisposeAsync原都会Kill）④真实E2E操作。
- **建议：可行且值得做（需求②明确提到 Electron/CDP），但作为下一独立小轮（chona 1-2h + library真实Sunmeadow E2E），不在本轮8min/无GUI窗口内仓促交付。** 如果工期不允许，则保留当前“Electron仅GTBox启动”的诚实提示（并明确告知需要`--remote-debugging-port`；不要把普通双击 unsupported 写成技术可附加）。真实样本存在，无需因缺样本放弃；但无真实E2E不得宣布Ship。
- 未验：实际Sunmeadow命令行/子进程行为、`/json/list`页面URL形态、权限/非管理员、`--remote-debugging-address`默认绑定；需E2E确认。
