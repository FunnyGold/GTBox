# 需求②「打开游戏后再注入 / 附加」可行性调研（2026-12-24）

- 工作根 `H:\File\DeepSeek\GTBox` HEAD `43c0049e`（1.87.57）。**只读调研，未改产品、未编译、未跑 GUI/游戏、未联网**；本文件为唯一写入。结论基于源码静态推断 + 既有真机记录；明确区分“现有已实现”与“仅推断/未实跑”。
- 核心判断：**Window 接管已经存在（NativeEmbedSession AdoptedExisting，隐含在「注入运行」里）；运行时翻译注入大多不存在，不能把“附加窗口”宣传成“已注入译文”。** 用户已同意推进，建议首版只做**显式「附加运行中游戏」**：Native 既有 AdoptedExisting 能力显式化 + 逐引擎能力文案 + 保证不杀既有进程；Electron/CDP 需用户显式提供调试端口，单列为第二阶段/可选；MV/MZ/Twine 外部 NW 不纳入首版。

## 1) 现有 AdoptedExisting：代码到底做了什么

### 触发/识别
- 入口：游戏库卡片「注入运行」`ConstructivistShellWindow.xaml:615` → `cs:1377 InjectRunAsync` → `MainViewModel.Runtime.cs:45` → `RunInHostCoreAsync(true)`；按 `RuntimeHostPlanner.Plan`（`RuntimeHostPlanner.cs`）分派：`twine`=WebFile、`mv/mz`=StaticHttp、`electron`=CdPAttach、`renpy/kirikiri/tyrano/xp/vx/vxace/wolf/bishop/unity/godot`及其它能找到 exe 的未知引擎=Embed。
- Embed → `new NativeHostWindow(...).Show()`（Runtime.cs:149-170）。`NativeHostWindow.StartAsync`（:735）先做 `ProjectSaveQueue.FlushAsync`、`RuntimeTranslationPrep.Prepare(_game, project)`（:772）与边界预检，然后 `NativeEmbedSession.StartAsync(launchGame, 120s, ct, _prep?.ExtraArgs, launchW,launchH)`（约 :880-890）。
- `NativeEmbedSession.StartAsync`（`NativeEmbedSession.cs:76-119`）：**先** `TryAdoptRunning(game, out adopted)`（:98）；命中则返回 `NativeEmbedSession(game, adopted, adoptedHwnd)` 且 `AdoptedExisting=true`（:113-118），**直接 return，不进入新建启动分支**（不调用 `NaninovelEmptySettingsGuard.TryHeal`、不抓启动快照、不等待新窗口）。
- `TryAdoptRunning`（:856-896）：枚举全部进程；只匹配 `p.MainModule?.FileName` 与 `game.ExePath` **完整路径**（忽略大小写）；要求 `p.MainWindowHandle != 0`；命中第一个即返回。没有读命令行、启动时间、窗口标题/类校验；读不到路径（权限/位数/受保护进程）会漏检；`scanned<50` 会记警告（枚举被限制时接管失效）。不使用 `GetProcessesByName` 是因宿主里实测返回0。
- 日区自启动例外：`game.RunInJapanese` 且命中已运行实例时，`StartAsync:100-106` 直接 `Dispose` 并抛 `InvalidOperationException("检测到该游戏已在运行：自研日区启动只能对 GTBox 新建的进程生效，请先关闭正在运行的游戏，再以日区启动。")`——**不接管、也不启动**，UI 应原文提示。
- adopted HWND 选择：`PickGameWindow(adopted)` → `UsableMainWindowHandle` → `MainWindowHandle`（:110-112）；比 TryAdopt 的 `MainWindowHandle!=0` 严格壳窗口筛选（对 Kirikiri TTVPWindowForm 有用）。若游戏是 Launcher→子进程、主窗口属于不同 exe，完整 exe 路径不匹配/或无 MainWindowHandle，**不会命中**（会尝试启动新实例；单实例游戏可能直接 exit=0 报启动失败）。

### 接管后会发生什么
- 命中后 NativeHostWindow 继续原流程：`WatchGameProcess(session)`、`await TryEmbedAsync()`→`session.Embed(host.Hwnd)`（SetParent 嵌入 GTBox HostArea）、`ResizeSessionToHost`、RGSS opt-in、诊断/自动重排等与正常启动相同；**仍会嵌入窗口**，不是只附加后台；之后「对齐游戏分辨率」可对 adopted 使用（Initial 捕获在 Embed 时）。
- `_prep` 已经在调用 StartAsync **之前**执行完毕（NativeHostWindow:772/795-804）：对 adopted 实例，`_prep.ExtraArgs` 不会生效（进程不是 GTBox 起的，没有这些参数）；`_prep.RunCopyGame` 时 `launchGame=runCopyGame`（:800），其 exe 路径与用户先启动的原游戏 exe **不同**→`TryAdoptRunning(runCopyGame)` 不会命中→反而启动安全副本，**不会附加到用户已开的原游戏**；`_prep.Server` 等仍在运行，关闭宿主的 finally/OnClosed 才 Dispose（:730）；Ren'Py 覆盖层/Unity 导出/Godot 覆盖包文件可能已写/已生成但已运行实例不一定加载。**这是目前最大的“接管后翻译不生效/误期待”来源。**
- 翻译真实边界（`RuntimeTranslationPrep.cs:67-76` 及分支）：
  - **Unity**（:79-125）：要求游戏根已安装 BepInEx+XUnity（否则 Summary “没装…本次只启动不翻译”）；`UnityXUnity.Export` 最新 `BepInEx\Translation\<lang>\Text\GTBox.txt`，起/复用本地 `XUnityBackendServer` 并写 `AutoTranslatorConfig.ini` ServiceUrl/Url，做一次真实查询校验。**已运行 Unity**：若它启动时已加载 XUnity，可能读到新导出（文件热重载取决于 XUnity 版本/配置，**未实跑，不能保证**）；若启动前未装/未加载 XUnity，Prep 事后放文件/起后端**不会把 BepInEx 注入已运行进程**→无运行时翻译。`RuntimeHostPlanner` 对 unity 的 Reason 明写“翻译由 XUnity 在运行时生效（需先 xunity --install）”。
  - **Godot**（:214-293）：优先生成 `--main-pack "覆盖包"` 通过 `ExtraArgs` 仅在 GTBox 启动时传入；不可用/4.5+/3.x 闸→生成 `GodotRunCopy` 安全运行副本并让 `launchGame=runCopyGame`。**已运行 Godot 都没带这些参数/不是副本**→即使 Prep 生成也**不作用于已运行实例**；若要运行时翻译需关闭后由 GTBox 重新嵌入启动。
  - **Ren'Py**（:178-211）：`RenpyTranslationOverlay.WriteForProject` 写 `game\` 下官方 `translate None strings` 覆盖层（含 .rpy/.rpyc），注释明写“启动时自动加载”；**已在运行实例是启动前加载旧脚本**，新写覆盖层不会自动注入当前进程（除非游戏自身 reload 机制/重启）→仅接管窗口；要译文需写覆盖层后重启/嵌入启动（或原本已装好覆盖层再开游戏）。
  - **传统引擎（wolf/bishop/kirikiri/tyrano/xp/vx/vxace/其他未知）**：`Prepare` 默认 `NeedsFileWriteback=true, Summary="传统引擎：翻译靠启动前写回"`。`MainViewModel.Runtime.cs:124-147` 仅 `RuntimeHostMode.Embed` 且 `engineId not unity/godot/renpy` 且 `!injectOnly && translated>0` 时弹“写回后再启动？”。**「注入运行」传 injectOnly=true（:45/55）→跳过该询问/写回**；若用户没有事先写回，先打开的原生游戏将保持原文，接管窗口不会翻译。若用户之前已写回且是在启动前写回，运行中游戏自然显示已写回文本；接管只是嵌入，不会把最新译文“注入”进去（需再写回并重启/重载，依引擎）。
  - **VX Ace RGSS**：`NativeHostWindow` 在 StartAsync 后若 `RgssCheats.Supports && vxace && !IsInstalled && GTBOX_RGSS_INJECT=1` 启动 `InitRgssInjectionAsync`→`RgssInjectionClient.TryAttachByGameWindow(session.GameHwnd, session.Process)` 远程 LoadLibrary 探针；这**可对 adopted 运行中进程生效**（技术上是真·打开后注入），但它是**作弊/MapProbe/实时地图**桥（opt-in，默认关闭），不是通用译文注入；且 `RgssCheats.IsInstalled`（已装脚本）时不走运行时注入。VX Ace 普通译文仍走写回。
  - **Naninovel**：若映射为 unity/或其它，Prep 见上；`NaninovelEmptySettingsGuard.TryHeal` 只在新建启动分支（adopt 早 return）不执行；若 Settings 0字节需先手动/重新启动修复。
- adopted 是否安全：
  - `NativeEmbedSession.Stop(killGame)` 开头 `if (AdoptedExisting)`：`if (!killGame) Detach(); try { Process.Dispose(); } catch { } return;`——**任何 killGame 值都不会结束既有进程**；`killGame=false` 时 Detach（SetParent 0/恢复样式/ShowWindow/MoveWindow 回外部窗口）。
  - `NativeHostWindow.OnClosing`（:1460-1465）：`killGame = ShouldEndGameOnHostClose(s.IsEmbedded, s.AdoptedExisting, _userDetached, _embedFailed)`，其中 `:1472-1473 => !adoptedExisting && !userDetached && (embedded || !embedFailed)`——adopted 恒 false；日志“该游戏是 GTBox 启动前已在运行的既存进程：关闭宿主只解除嵌入，不结束游戏。”；`Task.Run(()=>s.Stop(false)).Wait(8s)`。关闭宿主/主机必然不杀 adopted。
  - 启动中途宿主关闭：`StartAsync` 的 `if (_hostClosed || !IsLoaded || !IsVisible)`（:889-891）用 `session.Stop(!session.AdoptedExisting)`，adopted→Stop(false)，不杀。
  - **风险点（待修/须测）**：①「结束游戏」按钮 `StopGameCore` 调 `_session.Stop(true)`；adopted 分支在 `killGame=true` 时**不 Detach**只 Dispose Process 返回→随后宿主 Close 销毁 HostChild，游戏窗口可能成为隐藏/孤儿子窗（进程未杀但用户找不到）；应对 adopted 的“结束游戏”改文案“断开/释放窗口”并 Stop(false)。②无 NativeHostWindow 单例去重：同一已运行游戏重复点「注入运行」会开第二个宿主并尝试再次 SetParent 同一窗口（可能抢走第一个宿主里的窗口；`MainWindowHandle` 对子窗口可能为0→改启动副本/失败）；应阻止重复附加并提示/激活已有宿主（Electron 已有 `OpenHosts` 去重可参考）。③`TryAdoptRunning` 只按 exe 路径+第一个有 MainWindowHandle，多实例无法选、可能接管错实例；没有 PID/窗口标题确认。④既有游戏被嵌入后若嵌入超时/失败，`_embedFailed=true`；ShouldEndGame 仍 false（adopted），安全；关闭宿主不杀。⑤Detach 后 GTBox 再附加可走新会话恢复顶层窗口（未实跑，需测）。
- 仅代码推断（**未实跑**）：先双击/Steam 打开 WOLF2.23 或 UTW→点 GTBox「注入运行」：`TryAdoptRunning` 命中（exe 路径同、有 MainWindowHandle），`AdoptedExisting=true`，NativeHostWindow 嵌入窗口；WOLF 固定 960×540、UTW 按其当前客户区，可对齐；关闭宿主只 Detach 不杀。WOLF/UTW 都是传统写回引擎：若未事先写回/启动前没写回，**窗口被接管但译文不生效**；若启动前已写回，游戏画面带已写回译文，接管不改变文本；Unity/Godot/Ren'Py 见上（运行时桥需事先/启动参数，adopted 不补）。这些必须在真机验证，不能仅据现有 warm（warm 都是 GTBox 自己启动）。

## 2) ElectronHostController / Electron CDP 现状与附加可行性
- 文件：`src\GTBox.App\ElectronHostController.cs`、`src\GTBox.Core\Runtime\ElectronRuntimeSession.cs`、`RuntimeInjection.cs`。
- 现状：`ElectronHostController.StartAsync(:85-145)` 取 `ElectronRuntimeSession.FreePort()`（:90），`ElectronRuntimeSession.StartAsync(_game, port, 90s)`（:95）→`Process.Start` 带 `--remote-debugging-port=<port>`（`ElectronRuntimeSession.BuildStartInfo:69-91`；并移除 ELECTRON_RUN_AS_NODE；日区用 `--lang=ja-JP --accept-lang=ja-JP,ja`），等端口/挑页面 target → `CdpClient`→`ElectronRuntimeSession.InjectAsync(dict)=Cdp.EvaluateRawAsync(RuntimeInjection.BuildScript(dict))`（:169）→`ElectronHostController:120-136` 注入。`OpenHosts` 静态列表仅对**本进程 GTBox 已打开**的控制器去重（Runtime.cs:175-180）。界面“已附加/附加失败”是启动后连 CDP 的用词，**不是附加既有进程**。
- **明确限制**：`ElectronRuntimeSession.cs:11-12` 注释原文“只支持‘由 GTBox 启动’的实例；游戏已经在跑时无法附加（没有调试端口）。” 无 `AttachExisting/AttachByPort` API；`StartAsync` 私有构造需要自己 `Process` 对象/等待新进程；`StopAsync(killGame)` :180-189、`DisposeAsync` :191-198 会 `_process.Kill(true)`，归属默认 GTBox 启动；不能直接复用为外部进程（否则关闭会误杀）。
- 可行性：Chromium/Electron 的 remote debugging port 只能在**进程启动时**由命令行/环境(`--remote-debugging-port=port`、部分支持 `--remote-debugging-address=127.0.0.1`)决定；**普通双击/Steam 启动的 Electron 没有该端口，GTBox 无法事后打开**（除非注入/调试管道等高风险手段，不在建议内）。若用户愿意在 Steam 启动选项/快捷方式加 `--remote-debugging-port=9222`（或 GTBox 提供说明），则可附：
  - 新增 `ElectronRuntimeSession.AttachAsync(game, port)`：只 `new CdpClient("http://127.0.0.1:port")` 连 `/json/list` 找页面 target，不 `Process.Start`、不拥有进程；`ElectronHostController` 增加 `StartAttachedAsync(port)` 分支，`_anchor.Bind` 的 PID 通过用户输入/按 exe 路径匹配同进程窗口或无 PID 时用标题跟随；`Stop/Dispose` 对 `_ownsProcess=false` **只 Dispose CDP、绝不 Kill**；UI 标“已附加（外部启动，不结束游戏）”；`OpenHosts` 去重。
  - 安全边界：只允许用户显式填端口、仅 `127.0.0.1` loopback，禁止远程主机/网段扫描/自动发现全端口；CDP 能执行任意页面 JS（`RuntimeInjection` 直接 Eval），须在确认框说明“连接到本机该端口即允许 GTBox 读写该页”；校验页面 URL/标题属于该游戏目录/标题，防连错其它 Electron；端口冲突/页面未加载/无词典时降级“仅附加不翻译”并明确提示；失败不杀原进程。现有 `CdpClient` 是否支持 attach 只读连接与事件清理需实现时核对（`CdpClient` 在 GTBox.Core.Runtime/Overlay）。
- 建议首版范围：**可以不做 Electron 外部附加**（现有「运行（CDP）」仍是 GTBox 启动 Electron 后附加，保留），把 Electron 放第二阶段；若 lead 希望首版就覆盖，只做“显式端口 + 手动输入 + 不拥有进程的 attach”最小路径并单列真机实验，不要自动扫描/默认宣称可行。

## 3) MV/MZ/Twine 内置 WebView2 与外部 NW 缺口
- `RuntimeHostPlanner`：`twine`→WebFile（`TwineAdapter.FindHtml`），`mv/mz`→StaticHttp（`FindWebRoot` 找 `www\index.html` 或根 `index.html`）；`RuntimeHostWindow` 用 **GTBox 自己的 WebView2** 加载：`RuntimeHostWindow.xaml.cs:753-755 var url = StaticHttp ? server.Url : plan.Url; web.CoreWebView2.Navigate(url)`；MV/MZ 同时挂本地翻译服务/游戏内面板/H2 注入（:854+），Twine 单 HTML 直接注入（:1267-1270）。`MainViewModel.Runtime.cs:193-195 OpenHostWindowAsync`、:229-245 同一游戏只开一个 `RuntimeHostWindow`。
- **不是附已打开 exe**：MV/MZ 游戏 exe 通常是 NW.js/Chromium 壳；GTBox 的 StaticHttp 加载其 `www`/根 `index.html` 静态文件到自有 WebView2，绕过原 exe/进程；用户先启动的 MV/MZ 窗口/进程不会被识别/附加；Twine 同样只加载 HTML，不附浏览器。外部 NW.js 已运行实例若要附加，需要：①该实例启动时带 remote debugging port（NW.js `--remote-debugging-port=9222`/`--remote-debugging-port` 视版本，部分内置打包禁开/参数名不同）→②通过 CDP 连接页面→③与 Electron 同样的 RuntimeInjection/本地服务/H2 机制改写（MV/MZ 还涉及本地翻译服务端口/token/H2 面板注入、对已加载 MV 引擎插件 localStorage/IndexedDB 状态）。当前代码**没有**NW/CDP attach、没有外部 MV 页面注入通道、RuntimeHostWindow 的脚本绑定 GTBox 自己 WebView2/CDP，不是任意页面连接；**首版不做**。若未来做，先验证 NW 调试端口在发行版的可用性（很多打包游戏禁 `--remote-debugging-port` 或被 fuses 限制），仅显式端口+loopback+不拥有进程，能力提示“仅附加页面；已改写的游戏状态可能不同步”。
- Twine 单 HTML 若用户用浏览器打开，GTBox 完全无法附加浏览器（无调试端口/CDP 授权），首版提示“请用「运行（注入）」在 GTBox 内打开，或写回 HTML”；外部浏览器 CDP 风险高不纳入。
- Electron 与 MV/MZ/Twine 的共性是“页面型引擎”，但实现完全不同：Electron 已有独立 CDP 会话/悬浮工具栏/词典脚本；MV/MZ/Twine 的 RuntimeHostWindow 是自建 WebView2+本地服务+游戏内 H2 面板。不能用一个“attach”同时解决；能力矩阵要分开。

## 4) 当前 UI 入口/隐式行为与最小显式 UI 设计
- 现有：游戏库卡片「注入运行」（XAML:615），另有「开始翻译」/流程步骤 `运行（注入）`（MainViewModel.Pipeline.cs:124）、命令面板“在 GTBox 里运行”（Stage3.cs:92）；右侧 `RunHostLabel` 按 Plan 显示“运行（嵌入）/运行（CDP）/运行（注入）”（Runtime.cs:26-38）。**没有“附加已运行游戏”的独立按钮/对话框**；只有“注入运行”在 NativeHostWindow 内隐式 `TryAdoptRunning`。用户把游戏先打开再点「注入运行」时会走接管，但 UI 无“这是已存在进程/仅接管/运行时翻译可能不生效/关闭不会结束游戏”提示（只有关闭时 Log；overlay / 主窗口没有前置能力提示）。改过 Godot 安全副本/Prep 时还可能完全不会接管（见1）。
- 推荐最小显式入口（不改代码设计）：
  1. 卡片主按钮保留「注入运行」= GTBox 启动并嵌入；旁边/更多菜单新增 **「附加到运行中的游戏…」**（仅当 `RuntimeHostPlanner.Plan.Mode==Embed` 时显示；Electron 待二期用「附加 Electron（CDP 端口）…」；MV/MZ/Twine 置灰提示需 GTBox 内运行或写回重启）。
  2. 点「附加…」先只做检测（不启动任何进程、不跑 RuntimeTranslationPrep/写回）：按 exe 完整路径枚举有可见主窗口的候选（PID、标题、启动时间、路径）；0个→提示“未检测到正在运行的游戏，请先启动游戏；要由 GTBox 启动请用「注入运行」”并退出；多个→列表选择（默认最近启动/前台），不要盲取第一个。
  3. 选中后显示**能力/后果确认框**（按引擎分层的固定文案，不伪造已注入）：
     - 通用/传统/固定目录引擎（Wolf、UTJ/UTW Unity、Godot、Ren'Py、Kirikiri等）：标题“仅接管窗口（不重启、不结束游戏）”；正文“GTBox 将把该窗口嵌入并显示；不会把译文注入已运行的游戏进程。运行时翻译生效条件：<引擎特定>；没有生效时请关闭游戏后用「注入运行」或写回译文再打开。”；按钮“附加窗口” / “取消”。
     - Unity：若检测到 BepInEx/XUnity 已在运行路径才可加“检测到 XUnity；附加后可尝试热更新译文，实际以游戏为准（未验证）”，否则明确“未安装/未加载 XUnity：仅接管，不翻译”。
     - Godot/Ren'Py：明确“覆盖包/覆盖层需由 GTBox 启动加载；当前游戏已运行，仅接管窗口，重启/嵌入启动才会加载译文”。
     - VX Ace：若 `GTBOX_RGSS_INJECT=1` 且未装脚本，可注明“将附加作弊/实时地图桥（opt-in）；普通译文仍需写回”；默认关闭则仅接管。
     - Electron 外部调试端口：独立端口输入+安全确认；MV/MZ/Twine：不提供该入口。
  4. 确认后打开 NativeHostWindow 的**仅附加模式**：传入已确认 PID（+HWND/启动时间核对），**不调用 RuntimeTranslationPrep**、不启动新进程、不触发写回询问；若确认后进程已退出/窗口失效→提示“游戏已退出，未附加”并关闭，不得 fallback 启动新实例（现有 `NativeEmbedSession.StartAsync` 会在检测失败时自动启动！必须新方法/参数 `adoptOnly:true` 或 `StartAdoptedAsync(pid, hwnd)`）。UI 标题/状态明确“已附加（仅接管，不结束游戏）”；Overlay/动作里“结束游戏”对 adopted 改为“断开窗口（不结束游戏）”；关闭宿主提示“仅解除嵌入，游戏继续运行”。可复用现有 `TryEmbedAsync`/`ResizeSessionToHost`/对齐/Overlay；对齐目标用 adopted 的 InitialClientWidth/Height（当前嵌入时自动捕获）。
  5. 禁止重复：记录已附加/已打开 host 的单例注册表（`GameId`/PID/host），再次点附加/注入时激活已有宿主而不是再 SetParent；若已有 GTBox 启动的宿主同游戏，先提示关闭/结束或转到已打开宿主。
- 最小修改文件建议（仅设计，不改）：`MainViewModel.Runtime.cs`（新增 AttachRunning 命令/入口分派、跳过 prep/writeback、能力文案/确认）；`ConstructivistShellWindow.xaml(.cs)` 或卡片菜单（新增显式按钮/命令，复用现有 Ui.Confirm/列表对话框）；`NativeEmbedSession.cs`（`AdoptRunning`/`StartAdoptedAsync` 按 PID/路径安全校验，adoptOnly 失败不启动；或暴露检测候选 helpers）；`NativeHostWindow.xaml.cs`（attachOnly 模式跳过 RuntimeTranslationPrep、adopted 状态文案、“结束游戏”→断开、单例提示）；`RuntimeHostPlanner.cs`（能力层/Reason 扩展，可选）；`ElectronHostController/ElectronRuntimeSession`（仅二期端口 attach）。预计首版控制在 3-5 文件、复用现有窗口链，不做新注入器。
- 能力分层（首版诚实矩阵）：
  - **L1 运行时页面注入可事后附加**：仅 Electron **且用户显式提供 `--remote-debugging-port`**（当前未实现 attach，二期）；VX Ace RGSS opt-in 作弊桥可远程 attach，但不等于译文注入。
  - **L2 仅接管窗口（不保证/通常不注入运行时翻译）**：Wolf、UTW/Unity（除非启动前已装 XUnity 且运行中成功热加载，需实测）、Godot、Ren'Py、Kirikiri/Tyrano/XP/VX/Bishop及未知 Native exe——现有 NativeEmbedSession AdoptedExisting 已实现窗口嵌入；翻译需此前已写回/已正确安装运行时桥并启动，或重启走「注入运行」。
  - **L3 不支持打开后附加**：MV/MZ/Twine 的 GTBox WebView2 路线（只能 GTBox 内加载文件/写回；外部 NW/浏览器需调试端口，不在首版）；普通双击 Electron（无调试端口）；Launcher→子进程 exe 不匹配的 native（需手动附加到实际进程或以后支持子进程发现）。

## 5) 首版落地范围与测试矩阵
- **首版建议范围**：
  1. 必须：显式「附加运行中游戏」入口仅对 RuntimeHostMode.Embed 可用；候选检测列表/确认；adoptOnly（失败不启动、不跑 Prep、不写回、不杀进程）；能力提示（按引擎）；“结束游戏”→断开；单一 host 去重；沿用现有嵌入/对齐/Overlay；日志落主日志（附加 PID/路径/引擎/only-takeover/能力原因/不结束游戏）。
  2. 可选同版：Electron 显式端口 attach（需实现 `AttachAsync` 不拥有进程 + 安全边界/测试）；若工期紧放二期并在 UI 明示“Electron 仅由 GTBox 的「运行（CDP）」启动后可附加”。
  3. 明确不做：MV/MZ/Twine 外部 NW/浏览器 attach；自动搜索/扫描 CDP 端口；默认双击 Electron 附加；不注入/安装任何新 native DLL；不改变现有「注入运行」的启动/写回语义（但要在检测到已运行转入接管时给出明确提示，避免静默只接管）。
- **必须真机验证的测试矩阵**（每条：先手动启动游戏→GTBox 识别→附加/仅接管/不支持提示；确认/取消后原进程存活；连接/断开/关闭 GTBox 不杀既有；同一游戏重复附加稳定；关闭 GTBox 既有游戏不误杀；与嵌入/对齐/加载条兼容；并测“进程不存在时绝不新启动”）：
  - **WOLF2.23**：Steam/双击先开→候选检测→附加嵌入（固定960×540窗口按已嵌入逻辑/对齐）；验证未写回时仅接管原文，写回后重启再先开→附加画面带译文；关闭宿主/断开/GTBox退出→游戏仍在原进程、不误杀；重复附加/取消；与对齐按钮。
  - **UTW 库洛房间**：先开→附加（Initial 对应当前真实客户区1520×825或当前窗口尺寸）；仅接管（Unity 游戏运行中无 XUnity 则无译文或已生效情况需明确）；关闭不杀；重复附加/多实例选择；与对齐1:1兼容。
  - **一个 MV/MZ + Twine**：首版无“附加”入口，提示“在 GTBox 内运行/写回重启”；验证不误弹需要预启动、不启动 exe、不伪装附加；若未来外部 NW/CDP 实验另列（非首版验收）。
  - **Electron 样本**：现有「运行（CDP）」仍启动并注入不回归；普通先开双击→明确不支持/无法附加（无调试端口）不伪装成功；若做可选端口 attach，另测手动带 `--remote-debugging-port` 启动→端口附加→仅断开不杀→端口错/非游戏页面拒绝→无译文仅附加；安全 loopback/端口校验。
  - **一个 Unity（已装 XUnity 与未装两态）/Godot/Ren'Py/VX Ace**：先开后附加窗口仅接管（不注入运行时翻译）；Godot SafeRunCopy 案例必须走新启动而非 adopt 原 exe；Ren'Py 覆盖层需重启才显示；VX Ace opt-in RGSS 桥附加作弊/地图可用但非译文；关闭/断开不杀；未装 XUnity 不宣称翻译；Godot/Unity 若“启动前已装桥/写回”测实际效果与预期一致。
  - **通用未知 exe / Launcher→子进程**：主 exe 同路径可接管窗口；Launcher 不匹配/无主窗明确提示未检测；手动选错 PID/窗口不属于该 exe 时拒绝；多实例选择正确；重复附加不抢窗。
  - **安全/生命周期**：先开后点取消/关确认框/关 GTBox/断开关闭均不杀外部游戏；外部游戏自己退出→宿主按既有自动关闭（Round38+）且不误写；GTBox 崩溃/被关时既有游戏(adopted)仍存活（Detach 逻辑现有）；同一游戏 GTBox 自己启动的宿主 vs 外部已开宿主冲突提示；与主日志（持久行 exit/附加记录）、加载条/取消（后续需求①）、对齐功能联动。
- **未验证/仅代码推断**：上述“先开后点注入运行”的 WOLF/UTW/Unity/Godot/Ren'Py 行为均未本审查实跑；`TryAdoptRunning` 对已嵌入子窗口 `MainWindowHandle` 的返回值/多次附加行为未实跑；XUnity 热重载、Ren'Py reload、Godot 已运行实例完全未验证；Electron attach 仅设计未实现；外部 NW 调试端口在发行版的可开性未测；MV/MZ/Twine 的本内置 WebView2 路线不等于外部 attach 已确认；`CdpClient` attach 清理/页面校验需实现前查源码；测试矩阵需专门真机脚本（先启动游戏的外部生命周期）逐项留证。**不得把现有 warm（由 GTBox 启动的 WOLF/UTW）当作需求②已通过证据。**

## 关键文件索引
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`：StartAsync :76-119（Adopt触发/日区拒绝/返回 AdoptedExisting）；TryAdoptRunning :856-896；Stop adopted 分支（约 :1280+，`if(AdoptedExisting){ if(!killGame)Detach(); Process.Dispose(); return;}`）；Embed/Resize/对齐 Initial。
- `src\GTBox.App\NativeHostWindow.xaml.cs`：StartAsync :735 起（Prep :772、边界/launchGame :787-804、NativeEmbedSession.StartAsync 调用/取消清理 :889-891）；OnClosing adopted :1460-1473；RGSS Init opt-in :144-188（Round41 后行号略有增加）；Overlay BuildOverlayActions :534+。
- `src\GTBox.App\MainViewModel.Runtime.cs`：RunInHostCoreAsync :58-195（Plan :68、MV/MZ/Twine 提示 :99-106、translated 0 提示 :117-122、Embed/写回询问 :124-170、Electron :173-186、RuntimeHost :193-195）；InjectRunAsync :45（injectOnly=true）；RuntimeHostWindow :50/229-245；RunHostLabel :26-38。
- `src\GTBox.Core\Runtime\RuntimeHostPlanner.cs`：模式定义与各引擎分支（Twine WebFile/MV-MZ StaticHttp/Electron CdPAttach/原生+Unity+Godot Embed/未知 exe Embed or Unsupported）。
- `src\GTBox.Core\Runtime\RuntimeTranslationPrep.cs`：Prepare :67-76；Unity :79-175（BepInEx/XUnity 前提/导出/后端/配置校验）；Ren'Py :178-211（覆盖层启动加载）；Godot :214-293（--main-pack/RunCopy）。
- `src\GTBox.App\ElectronHostController.cs`：FreePort/StartAsync :85-145；InjectAsync :120-136；OpenHosts :40；界面/结束 :267+；`ElectronRuntimeSession.cs:11-12` 明确只支持 GTBox 启动；BuildStartInfo :69-91；StartAsync :94；InjectAsync :169；StopAsync :180-189；DisposeAsync :191-198。
- `src\GTBox.App\RuntimeHostWindow.xaml.cs`：WebView2 Navigate :753-755；MV/MZ H2/本地服务 :854+；Twine加载 :1267+；`RuntimeHostPlanner` 计划。
- UI：`Views\ConstructivistShellWindow.xaml:615`「注入运行」；`.cs:1377 InjectRunAsync`；`MainViewModel.Pipeline.cs:124` 步骤；`MainViewModel.Stage3.cs:92` 命令面板。
- 参考既有真机（仅由 GTBox 启动、非本需求）：Round41 `resolution-align-overlay-review-2026-12-24.md` / `resolution-align-utw-h18757-2026-12-24.md`；Round38-40 Host adopted/exit 审查；本文只读，不修改产品/脚本/配置，未编译/未运行/未联网。
