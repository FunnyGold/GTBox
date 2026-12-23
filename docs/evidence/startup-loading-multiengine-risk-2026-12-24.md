# Round46 H1.87.60 加载窗口 deferReveal 路径多引擎风险静态审查（2026-12-24）

- 工作根 `H:\File\DeepSeek\GTBox` 初查 HEAD `7f68684f`（1.87.60）；**R46b 更新：产品已提交 `b2f961c7`（1.87.61，仅2函数文件+100/-1+版本号；本审查只读，不改产品）**。唯一写入本报告。

## R46b（b2f961c7）复核更新（05:40，优先读；下文初查结论以本节状态为准）

针对本报告两项高风险，chona 已冻结 `b2f961c7`（已读 diff、`docs\evidence\startup-loading-focus-dpi-2026-12-24.md`、`tools\compat-loading\evidence\chona-r46\`）：
- **焦点/Esc 已修（高概率风险#1）**：LoadingWindow `OnSourceInitialized` `RegisterHotKey(h,0x4754,MOD_NOREPEAT|VK_ESCAPE)`+`HwndSource.AddHook(WndProc)`→`WM_HOTKEY` `HandleGlobalEscape`（正常RequestCancel/错误或allowClose关闭）；`OnClosed` UnregisterHotKey+RemoveHook；`IsEscHotKeyRegistered`/`FocusCancelButton`。NativeHost defer ctor `_loadingWindow.Topmost=true`；CancelStartupAsync/HandleStartupCancelled/HandleStartupFailureAsync/Reveal前 `Topmost=false`；`TryEmbedAsync`后（defer&&!ready）`Activate/Focus/FocusCancelButton`一次；错误态`Show()+Activate()`；启动日志记录Topmost/热键注册。**Unity gate前台归还逻辑未改**（必要）；Topmost+全局Esc使Unity gate/Embed拿焦点时loading仍置顶可见、鼠标/UIA可点、Esc仍WM_HOTKEY取消；Embed后恢复loading键盘焦点。静态：同UI线程多个loading窗同HotKeyId第二个注册失败→fallback Topmost/PreviewKeyDown不崩；Closed注销；Reveal后极短窗口Esc触发loading正在取消文案但Host因startupReady忽略且立即关闭，无功能影响。**结论：风险#1代码已修；残余RegisterHotKey失败兜底/Unity NTRMAN gate实际/错误态真机边界。**
- **混合DPI Reveal 已修（风险#2）**：`RevealHostAfterReady` 在Show/Activate/UpdateLayout/`_startupReady=true`/EnsureOverlay后**立即+Background `ResizeSessionToHost()`**；ctor defer订阅 `DpiChanged` 仅`!_hostClosed && _deferReveal && _startupReady`时Background Resize；加载期仍不Align/不动host位置。覆盖WM_DPICHANGED先于/晚于ready的时序（立即+Background兜底）；非defer不变。**结论：风险#2代码已修；真实异DPI副屏仍待library H1.87.61，静态无must-fix。**
- **R46b chona证据（已读）**：selftest **1545/1545 PASS**（`chona-r46\selftest-r46-debug.log`）；`WOLF-esc-r1` **8/8 True**（等待阶段`等待游戏启动就绪…`、Topmost=True Win32 exstyle、host -32000、**前台先给主窗 fg0x5608CE 后keybd_event Esc仍取消**：loadingGone755/hostGone756/gameGone756ms、host从未上屏、appAlive/mainVisible/mainForeground/residual[]、日志`Topmost=True，全局Esc热键注册=True`）；`WOLF-x-r1` **8/8 True**；`WOLF-success-r1` **10/10 True**（ready host320,110,1280×860/area1264×822/game960×540/overlay1514,194,64×44/正常按钮/close796/798/799 appAlive/resid0；Reveal新DPI Resize不破坏）。注：消息称9/9，summary实际Esc/x各8项、success10项。
- **library H1.87.60 多引擎真机（`gtbox-audit-20261224\r46-multiengine\run-*-console.txt`，已读）**：**Unity Adelaide_Inn 7/7 PASS**（loading可见@30→等待画面稳定@80；host offscreen至Reveal；ready320,110,1280×860/overlay含结束游戏/game1264×711 inside+centered；close2241/1847/1847/resid0）；**Ren'Py TheHeroine 7/7 PASS**（Launch30→Embed65→WaitReady80→WaitStable80；overlay；game1264×711 centered；close766）；**VX Ace sayoko 7/7 PASS**（Launch30→WaitReady80→WaitStable80；overlay含地图；game1075×822 centered；close493）；均loading窗真实可见/阶段/加载期宿主不上屏/关闭残0。另library WOLF **Esc取消(等待就绪)/×取消**均PASS（H1.87.60 pre-R46b）、FailRetry WOLF（嵌入阶段杀自有→`启动失败：嵌入游戏窗口失败。`可读、host未上屏、resid0、mainAlive）。**边界**：library Unity样本是普通Unity Adelaide_Inn，**不是NTRMAN Chona/ChristaAndTonyo startup gate**；Unity门控前台归还+Topmost loading特殊路径仍未真机；Ren'Py/VX Ace未测取消/键盘/IME/覆盖层译文文本；Godot未测；异DPI未测。**R46b后总结：静态无剩余must-fix；两风险已最小加固并验WOLF Esc/×/success；不要求chona再改产品，交library H1.87.61重点验NTRMAN Unity门控、异DPI、IME/键盘、Godot。**
- 对照代码：`NativeHostWindow.xaml.cs` StartAsync 正常 defer 路径/StartAdoptOnlyAsync/EnsureOverlay/AlignHost/WaitStartupReadyAndReveal/RevealHostAfterReady；`NativeEmbedSession.cs` StartAsync（Unity startup gate、VXAce 6s wait、launcher handoff、Embed/SetForegroundWindow/SetParent/ApplyPlacement）、`RuntimeTranslationPrep.cs`（Unity/XUnity、Godot overlay/RunCopy、RenPy overlay）、RGSS opt-in/cheat/map 定时器、Overlay/对齐/自动重排/FindWindow；前序审查 `startup-loading-cancel-review-2026-12-24.md`。
- **权限**：未编译/未运行 GUI/游戏/网络；仅静态代码 + 已落盘 WOLF/UTW/H、Timeout/AttachRegression 证据与 chona/library 进行中测试信息。

## 结论摘要

- **Godot 安全副本/覆盖包、Ren'Py 覆盖层、VXAce RGSS opt-in/cheat/map、Unity XUnity 后端准备本身都不依赖宿主窗口前台/可见/屏幕坐标**：均在窗口准备/进程/文件/远程线程层面工作；离屏 `-32000`、`ShowInTaskbar=false`、宿主未 Reveal 不改变这些逻辑（WPF 离屏窗口仍 IsVisible/Loaded，HostArea 布局/HWND 存在）。未发现“某引擎注入逻辑必然因离屏失效”的确定性 must-fix。
- **但发现 2 个跨引擎高概率风险（已消息 lead+chona；建议按 must-fix 候选处理/必须真机重点验）**：
  1. **加载窗键盘焦点被 `Embed`/Unity 启动门控夺走 → Esc 取消可能失效；长预嵌入等待时顶层游戏窗可能盖住加载窗**（NativeEmbedSession.Embed:738 `SetForegroundWindow(GameHwnd)`；Unity gate:611-619 主动 `SetForegroundWindow(gameHwnd)`；VXAce Embed前6s Delay；Unity gate最长45s/实测15-22s；loading窗非 Topmost、TryEmbed后未重新 Activate/Focus loading）。WOLF/UTW 真机只验证了 UIA 点击「取消启动」，未测 Esc；Unity/VXAce/Ren'Py/Godot 需 library 重点核实。
  2. **多显示器混合 DPI：离屏宿主按最近(通常主屏)DPI 嵌入；Reveal 移到 owner 所在屏后没有 `ResizeSessionToHost()`/DpiChanged 处理**（RevealHostAfterReady 只 ShowInTaskbar/Left/Top/Show/Activate/UpdateLayout/EnsureOverlay；FitTimer 仅前8s，长加载已停）。owner 在异DPI副屏时，游戏窗口物理尺寸可能按错DPI，转屏后溢出/裁切/错位直到手动 resize；100%单屏/WOLF/UTW/H 真机无法暴露。建议 Reveal 后/DPI变化后重排Resize；library 如可能加高DPI副屏或至少记录100%单屏未验。
- **没有立即要求 chona 改产品**：chona 待命；上述两项若 library Unity/RenPy/VXAce 实测确认即最小修（loading.Topmost+Embed/gate后Activate；Reveal后Resize/DPI处理）。Round45 WOLF/UTW 100% DPI 结论仍 Ship；多引擎整体暂为“静态通过准备项、两项高优先级风险待真机/修复”。

## 一、各引擎在 offscreen defer 下的依赖分析

### 1) Unity（尤其 NTRMAN Chona / ChristaAndTonyo startup gate）
- **启动门控**（NativeEmbedSession:509-640）：只对 `engine=unity && company=NTRMAN && (Chona.exe/Chona 或 ChristaAndTonyo.exe/ChristaAndTonyo)` 通过 `Player.log` 标记解锁；其他 Unity 不走此门控。门控等待在 **game 仍为顶层窗口** 时进行（未 SetParent/未嵌入）；`WaitUnityStartupGateAsync` 每200ms：
  - `fg=GetForegroundWindow()`；若前台窗口属于 GTBox 进程（**现在加载窗是 GTBox 前台**）且 `GetParent(gameHwnd)==0`，就 `SetForegroundWindow(gameHwnd)`把前台还给游戏（最多日志3次但**代码每次都调用**，直到 gate 完成）；这是为规避“Unity窗口一出现就 SetParent/前台切换会停 Loading、CPU/WS恒定”的实测问题（注释509-510、595）。
  - Player.log 路径用 KnownFolder LocalLow（不受 USERPROFILE 隔离影响）；标记 Chona `TITLE_CG created`+600ms、Christa `unused Assets to reduce memory usage`+1500ms；45s保底超时仍嵌入并 Warn。
- **与加载窗交互风险（高）**：loading.Show() 为 GTBox 前台→Unity gate 立即把前台交给顶层游戏（设计必要，不能阻止，否则Unity停Loading）；加载窗失焦且非Topmost，可能被顶层Unity窗口遮挡；键盘Esc不再发加载窗。门控结束 settle 后 `Embed` 又 `SetForegroundWindow(GameHwnd)`把焦点给离屏child宿主；Host之后进入 WaitReady/Reveal 前未重新 Activate loading。UIA/鼠标点Topmost/可见加载窗才可靠取消；若loading被Unity盖住，取消按钮不可见/不可点。
- **准备/翻译**：`RuntimeTranslationPrep.PrepareUnity` 在加载窗显示后、NativeEmbedSession.StartAsync 之前后台运行：检查 BepInEx/XUnity、导出 GTBox.txt、起/复用 XUnityBackendServer、写 AutoTranslatorConfig 并查询校验；不依赖宿主前台/可见。Embed离屏不影响 XUnity DLL注入（在Unity进程启动时加载）；XUnity 导出文件初始化/后端请求在游戏启动期间；门控确保加载完成再嵌入（与原自启一致）。Unity `Application.runInBackground` 等在前台游戏下正常（gate会还前台）。
- **就绪/Reveal**：gate结束后嵌离屏→WaitReady用GameHwnd GetWindowText/响应稳定800ms；Unity标题一般非loading词，等待正常；随后Reveal Activate/EnsureOverlay。未验证 XUnity实际译文渲染/字幕/字体在离屏启动期间是否受窗口不可见影响（log/API请求不依赖可见；渲染可能依赖Unity要处于前台/聚焦，gate已把前台给游戏直到Embed，Embed后又把前台给离屏child，通常仍active）。
- **library必测**：NTRMAN Unity样本（若可用）：加载期间加载窗是否被顶层游戏盖住/是否仍可点取消、Esc是否失败；取消在 gate期间是否只清自有、不杀既有；Unity是否仍不卡Loading；gate一直有前台；Reveal后键盘/IME/XUnity译文/Overlay/对齐；若有其它Unity非NTRMAN样本，验证无gate时嵌入/就绪/焦点。

### 2) Godot（安全副本/覆盖包）
- `RuntimeTranslationPrep.PrepareGodot`（:214-293）：允许路径覆盖且过闸的4.0–4.4→`ExtraArgs="--main-pack overlay"`（不改原文件）；不支持/4.5+/3.x→`GodotRunCopy.Build` 在 GTBox data目录建安全运行副本，返回 `RunCopyGame`；Host `_prep.RunCopyGame`→`launchGame=runCopyGame`（NativeHost:约1115-1128），`_prep.ExtraArgs` 传入 NativeEmbedSession.StartAsync。以上都在加载窗已显示后、进程启动前完成，**不依赖宿主窗口坐标/可见/前台**；loading 阶段Prepare长时进度停留在5%可能看似慢（非阻断）。
- 启动 game 用副本 exe（或原exe带main-pack），进程/路径与门控无关；NativeEmbedSession窗口发现/Unity gate不适用于godot；正常等到可见顶层窗→Embed到离屏host→WaitReady用GameHwnd标题/响应；Godot标题通常游戏名，800ms稳定→Reveal；Overlay在Reveal后创建；Embed后`SetForegroundWindow(GameHwnd)`焦点问题同上（加载窗失焦/Esc），Godot本身不要求前台才初始化（多数可后台运行）；safe copy在原目录外、`IsSafeRunCopy`禁用Apply、Overlay正常。
- 风险：仅高DPI问题/焦点；**Godot尚无library/真机本版证据**（WOLF/UTW已证伪通用离屏布局；Godot安全副本+加载需至少1真实样本验安全副本exe/嵌入/标题/关闭残0/译文覆盖）。若Godot 4.5+安全副本启动慢，等待100? NativeEmbedSession 120s足够，loading最长 prep+gate不超；ForceRelayout/autoRelayout离屏工作。

### 3) Ren'Py（官方覆盖层）
- `RuntimeTranslationPrep.PrepareRenpy`（:178-212）：写 `game\` 官方 `translate None strings` 覆盖层（.rpy/.rpyc）；无译文/失败时返回 NeedsFileWriteback/Hint；这些独立于宿主可见性/坐标，加载窗显示时已完成（若写文件慢UI仍响应Cancel）。覆盖层由**Ren'Py启动时加载**；加载窗 defer 不改变游戏启动/Prep顺序（Prep仍在NativeEmbedSession.StartAsync前、同旧自启）；无额外Pre-embed delay；窗口出现→Embed离屏→WaitReady（GetWindowText/响应800ms）。无 library 本版 Ren'Py 真机证据；重点风险：
  - Ren'Py 窗口/标题可能较早响应但首帧渲染慢；800ms响应+标题稳定可能早于画面就绪→Reveal显示黑/加载中（Should-fix#5风险；需真机截图/OCR）；若标题含“Loading…”会等；超时12s兜底。
  - Ren'Py 可能因失焦暂停/限制渲染（若游戏设置 pause on focus loss/后台节流）；Embed后前台被切到离屏child，通常仍active；但loading窗失去焦点/Esc问题同通用。
  - 覆盖层渲染/自定义字体在嵌入后是否正常（依赖游戏自身SDL窗口/GL上下文，SetParent离屏与旧自启相同，只是host之前不可见/位置-32000但HwndHost仍创建，SDL窗口大小Resize到HostArea）需真机；HostArea布局/DIP与100%DPI同WOLF/UTW。
- 可接受：覆盖层文件准备不依赖宿主；若Ren'Py覆盖层写入失败仍按原启动，错误/Hint日志/Overlay显示应保留（旧行为）。

### 4) VX Ace（RGSS/RGSS opt-in/cheat/map）
- NativeEmbedSession.StartAsync `if(vxace) await Task.Delay(6000,ct)`（:499-508）在 **Embed前** 固定等6s让首帧/标题稳定（旧行为保留）；期间游戏是可见顶层窗口，且比WOLF/UTW更久→**加载窗最可能被顶层游戏盖住/失去前台**，用户只能靠可见的加载窗/任务栏/Alt-Tab取消；CT取消仍能中断Delay并走自有清理（Wait用ct）。6s后Embed→`SetForegroundWindow(GameHwnd)`把焦点给离屏game child。
- RGSS运行时注入：Host StartAsync在TryEmbed后、Wait/Reveal前启动 `InitRgssInjectionAsync`（仅 `RgssCheats.Supports && engine==vxace && !RgssCheats.IsInstalled && GTBOX_RGSS_INJECT=1`）；先 `Task.Delay(4000)`→`RgssInjectionClient.TryAttachByGameWindow(session.GameHwnd, session.Process)`（OpenProcess/枚举模块/远程 LoadLibrary 探针 DLL/GetProcAddress）→delay30s→`client.Eval(snippet)` 远程线程 RGSSEval。**这些只依赖 game HWND/进程句柄/模块/远程线程，不依赖宿主前台/可见/窗口坐标**；因此离屏defer不应阻断RGSS注入；Eval在Reveal后~34s执行（除非准备/等待极长）。若用户取消加载，`CancelStartupAsync`停session/Close host→OnClosed `_rgssInject?.Dispose`；InitRgssInjectionAsync随后因`_hostClosed`/session身份/`HasActuallyExited`/handedOver守卫不再转交（Round40）；尚待真机确认无RGSS线程残留/崩溃。
- RGSS非opt-in/已安装补丁路径：`SetupCheatPanel`/Overlay map/cheat按钮在ctor已初始化；`_rgssMapTimer`每250ms `PollRgssMap()` 从ctor即启动，离屏期间只读 `live-map/*.json`/状态文件，不依赖main窗可见；Overlay只Reveal后创建；`TeleportRgssMapAsync` 写命令文件或remote Eval；`RgssCheats.IsInstalled`等文件操作不依赖host。F8/作弊面板/传送/变量等游戏内键盘交互需Reveal后焦点正确到游戏（风险焦点/IME；当前Reveal `Show/Activate`宿主未必把输入焦点给游戏child，可能需用户点击游戏；library需测按键/文本框/日文IME）。
- 风险：VXAce 6s顶层等待遮挡加载窗/取消Esc；RGSS opt-in在离屏期间远程注入是否受窗口不可见影响（静态否）；加载中取消时RGSS异步清理；高DPI/焦点；VX Ace真机library正在测。

### 5) WOLF/UTW / 通用 Native Embed（已验证部分）
- WOLF×3、UTW×2 library H1.87.60 + chona Debug 成功/取消/失败/Timeout/AttachRegression 已通过：离屏HostArea的布局/嵌入/Resize（面板1264×822等）在-32000正常；Reveal后几何/Overlay/对齐1:1/关闭残0正常；Godot/Unity/RenPy/VXAce共享同一路径，无额外宿主坐标依赖。Timeout-WOLF-r1 library 8/8 PASS（log含“就绪等待超时/按当前窗口状态显示”、host晚reveal、对齐/关闭正常）——**Round45待验超时真机已被library证实通过**；AttachRegression-WOLF 6/6 PASS（显式附加无loading窗、同PID/HWND、断开原Game顶层可见、宿主去重/对齐）——**R44 adoptOnly 非defer Overlay回归已真机确认（EnsureOverlay修复有效）**。通用残余：加载窗Esc未被测；IME/键盘首焦点未测；顶层游戏窗口启动瞬间可能闪出（既有）；DPI混合见下。

### 6) Electron / RuntimeHost(MV/MZ/Twine) / 显式附加
- `_deferReveal` 只在 normal `Embed` 分支传入；`adoptExistingOnly=true` / Electron `CdPAttach` / RuntimeHost `StaticHttp/WebFile` / autoTest 不弹loading；EnsureOverlay守卫已限defer；library AttachRegression 6/6已证显式附加无loading且overlay正常。无新风险。

## 二、跨切面依赖（可见性/前台/坐标/DPI/Input/Overlay/FindWindow）

1. **可见性/IsVisible/Loaded/HwndHost**：defer宿主以off-screen -32000 Show，WPF IsVisible/Loaded=true、HostChild HWND存在、HostArea有实际layout；StartAsync原有的 `_hostClosed || !IsLoaded || !IsVisible` 守卫不会误判；Warm WOLF/UTW/Timeout证实嵌入/Resize/ForceRelayout正常。真正屏幕可见性仅Reveal后；加载窗独立可见。
2. **前台/焦点（高风险，见结论#1）**：`Embed:738 SetForegroundWindow(GameHwnd)`；`Unity gate:615 SetForegroundWindow(gameHwnd)`；`Reveal Activate()`只激活宿主top-level。加载窗失焦→Esc无效；Reveal后键盘焦点是否落在embedded game child（HwndHost）未验证；IME/日文输入/文本框、F8/RGSS作弊、WOLF/UTW操作可能需点击游戏。Unity gate主动还前台是防卡Loading必要逻辑，不能简单阻止；建议加载窗Topmost+Embed后重新Activate loading（取消时）、Reveal后确保focus game。
3. **坐标/尺寸**：LaunchW/H与ResizeSessionToHost用HostArea.ActualWidth/H DIP（离屏布局正常）；Embed `ApplyPlacement`对HostChild客户坐标；ForceRelayout/ReapplyChrome/SetWindowPos用相对Host；100% DPI WOLF/UTW/Timeout证实。**混合DPI多屏（高风险#2）**：`GetDpi(window)`在-32000取最近(通主屏)DPI；Reveal移动到owner副屏后无重排/DpiChanged；FitTimer在长加载(>8s)已停；可能出现game物理尺寸与HostArea不匹配。建议静后将 `ResizeSessionToHost()` 放Reveal后（Dispatcher.Delayed/OnDpiChanged），并保FitTimer或显式recheck；加载期仍不autoAlign。
4. **DPI缩放**：100%单屏无影响；125%/150%主屏同源时GetDpi应该同主屏→WOLF/UTW Math.Round逻辑；异DPI副屏是风险。library如无法混合屏，应在报告明确“多DPI未验”。
5. **IME/键盘**：代码库未发现自定义ImeHelper/ImmAssociateContext/InputMethod逻辑；IME由游戏窗口自身/OS管理；SetParent+offWindows不销毁HWND，但焦点变化可能令IME上下文失活/首次键入丢失。Unity/Ren'Py/VXAce游戏内输入/中文输入法/手柄、WOLF/UTW键盘焦点需真机；当前只测过UIA按钮与鼠标点击Overlay。
6. **Overlay/对齐/自动重排**：Overlay只Reveal后建（EnsureOverlay defer guard）；Align :549 guard拦加载期任何来源；StartAsync autoRelayout仍在Reveal前离屏执行（ForceRelayout `Thread.Sleep(70)`步阻塞UI~140ms，加载窗短暂卡进度但可接受）；autoAlign match在Wait/Reveal后执行（Timeout/对齐 H证据正常）；非defer/AttachRegression H 6/6已证。`_rgssMapTimer` ctor启动只读文件/后台轻任务，不依赖可见；RGSS Eval远程线程不依赖前台；Overlay/RGSS map panel只在Reveal后可见。
7. **FindWindow/launcher**：窗口发现发生在Embed前，枚举可见顶层游戏窗口；离屏host为GTBox进程不同class/位置不影响；Unity gate要求game顶层parent0正常；`SetForegroundWindow(gameHwnd)`只针对game；launcher handoff等待/取消Token不受host离屏影响；没有因host -32000而找不到窗口的逻辑（真实 WOLF/UTW 启动均成功）。游戏自身顶层窗口在Embed前显示是既有行为；长时间预嵌入（VXAce6s/Unity gate/RenPy慢/Launcher）时可能盖住loading，属#1。

## 三、对 library 真机验证的优先级清单

- **P0（必须先看，直接对应高风险）**：
  1. **Unity NTRMAN（Chona/ChristaAndTonyo）**：加载窗是否可见且可点击/不被顶层Unity遮住；Esc是否生效；点取消是否中断gate、清自有进程、不杀既有、主窗alive、重试成功；Unity是否仍正常通过gate不卡Loading；Reveal后键盘/XUnity译文/Overlay/对齐/关闭。
  2. **VX Ace 样本**：6s顶层等待期间loading窗可见/可取消（UIA/鼠标/若可能Esc）；RGSS非opt-in启动/覆盖层译文；若可 `GTBOX_RGSS_INJECT=1` 测试离屏阶段Init注入/reveal后F8/实时地图/传送是否正常；取消时RGSS异步清理；键盘焦点/IME；关闭残0。
  3. **Ren'Py 样本**：Prep覆盖层写入→加载窗→游戏启动/嵌入→800ms响应是否太早（首帧黑屏/loading截屏OCR）；覆盖层译文显示；取消/失败；焦点/输入。
  4. **高DPI/异DPI副屏**：如环境允许 owner置于异DPI显示器；至少记录主屏100/125%加载/Reveal后Resize/对齐实际；若异DPI出现尺寸错→升级must-fix并修Reveal后Resize/DpiChanged。
  5. **Esc/键盘首焦点/IME**：WOLF/UTW/H 也可补：加载窗出现/嵌入后按Esc是否取消（当前疑似被Embed SetForegroundWindow抢走→可能失败）；Reveal后直接键盘操作（不点击game）能否输入、日文IME切换；若失败按#1修（loading Topmost/Activate）并保证reveal后focus game。
- **P1**：Godot 一个真实样本（含安全副本/RunCopy或--main-pack；原exe不被改/覆盖译文/关闭残0/标题等待）；旧版Unity非NTRMAN一般样本（无gate）确认嵌入/焦点；launcher→子进程样本的加载窗/取消；高负载/长Prep(Unity/Godot/RenPy)时loading进度心跳（目前长时间30%可能似卡）；autoTest/adoptOnly AttachRegression H已6/6通过，可加旧Host窗口overlay回归只读确认。
- **已由 library H1.87.60 补证（更新前序未验）**：**Timeout-WOLF-r1 8/8 PASS**：loading visible/waiting stability/timeout日志/最终host reveal/overlay/align1:1/close residual0（logTimeoutHit=True）；**AttachRegression-WOLF 6/6 PASS**：显式附加无loading窗、同PID/HWND、无新Game、Overlay「断开附加」非结束游戏、对齐1:1、断开后原Game可见顶层/残0、主窗回前台；**WOLF Fail r1** 启动阶段杀自有Game显示可读反馈/host未露/残0/mainAlive。Round45报告可据此更新未验。

## 四、建议（只读；若 library 实测确认，最小改动）
1. **加载窗焦点/置顶（高优先）**：defer 期间 `_loadingWindow.Topmost = true`（仅加载期；Reveal前SW_HIDE/Close；错误态仍Topmost可读；不能阻止Unity gate把前台给游戏）；`TryEmbedAsync` 后/ Unity gate 返回后重新 `_loadingWindow.Activate()` 并聚焦取消按钮（让Esc有效）；Reveal后确保 `SetForegroundWindow/SetFocus(GameHwnd)` 或明确需要用户点击一次；若Topmost loading在Unity gate遮挡游戏但仅顶部小窗、不应让游戏失焦卡Loading（Topmost不抢激活；UIA/鼠标点击取消可）。
2. **Reveal后DPI校正**：`RevealHostAfterReady` 末尾（Show/UpdateLayout后）及 `DpiChanged`/Delayed Dispatcher 调 `ResizeSessionToHost()`（仅defer、_startupReady后；加载期仍不移动/Align）；覆盖 owner 在副屏异DPI；FitTimer在长加载已停，不能依赖。
3. **长预嵌入阶段可见性/心跳**：VXAce6s/Unity gate/launcher/Prep长时可在loading窗显示等待秒数或进度心跳（非必须）；可选确保loading窗Topmost/在游戏顶层之上；不阻断Unity拿前台。
4. **输入焦点**：Reveal 后 Activate宿主是否把键盘focus传给HwndHost/game child需实测；必要时 `SetFocus(GameHwnd)`/点击；WOLF/UTW/Ren'Py/VXAce IME输入验证。
5. 其它小项：Progress在SetForegroundWindow阻塞/ForceRelayout Thread.Sleep期间短暂停顿；加载窗取消（Topmost）不改变现有取消只清自有；Unity gate期间Esc不可用时至少Turn Topmost button visibly可点，报告如实注明键盘限制。

## 五、未验/结论边界
- 本报告为静态；未运行 Unity/RenPy/VXAce/Godot 真机；library 正在 Unity/RenPy/VXAce（截至报告时无新 console 结果；仅 WOLF/UTW/Timeout/AttachRegression/Fail 可读）。Unity gate前台归还/顶层游戏遮挡加载窗/焦点 Esc、VXAce 6s延迟遮挡/RGSS opt-in离屏、Ren'Py首帧早reveal为高概率但需实测确认；Godot无本版证据；混合DPI未验；IME/键盘未验。**不要在未补证前宣称“多引擎加载全部通过”**；WOLF/UTW/Timeout/AttachRegression已由chona+library通过。
- 证据：`r45-startup-loading` library `run-timeout-wolf-console.txt`（8/8 PASS）、`run-attachregression-wolf-console.txt`（6/6 PASS）、`run-fail-wolf-console.txt`；前序 `startup-loading-cancel-review-2026-12-24.md` 已记 WOLF×3/UTW×2/Cancel/Fail；chona `startup-loading-cancel-2026-12-24.md`。
- 本轮只写本报告；未改产品/脚本/未编译/未联网。
