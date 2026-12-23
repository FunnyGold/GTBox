# Round44 需求②首版：显式「附加运行中游戏…」（Native Embed only）— 实现与真实 Debug 验证

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；产品代码提交 `d89496c2`（1.87.59 Round44，6 文件 +325/-10；**未再改产品**）。**本代理真机在最终产品代码的 fresh Debug 上完成**（从 d89496c2 重建，临时 `tools\compat-open-attach\build-debug` 真机后已删，repo 保持 clean 供 lead 发布）；测试时 H 安装版仍为 1.87.58（未含显式入口）；H1.87.59 安装版由 lead/library 复测 WOLF/UTW。自检日志在 `tools\compat-open-attach\evidence\selftest-r44-debug.log`（最终 **1541/1541 PASS**）；轻证据已置于 `tools\compat-open-attach\evidence\`（r44-explicit-attach-evidence.json、r44-*-summary.json、r44-*.out、selftest-r44-debug.log）；外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r44-open-attach\chona\` 保留完整 runner/stage/UIA。

## 0. 结论（Debug 真机通过；首版仅 Native Embed）
- **WOLF 2.23 显式附加 ×2 轮完整通过**（每轮 9/9 checks True，status completed，error 空）：先真实启动 WOLF→H 新 Debug 游戏库卡片真实点击 **`附加运行…`**（`AutomationId=AttachRunningButton`）→确认框列出 `PID/标题`+能力说明→点确定→**原预启动 PID/HWND 同实例嵌入**（无新 Game，newPids=[]）→悬浮 GT 可见、展开含 **`断开附加`**（不含 `结束游戏`）与 `对齐游戏分辨率`→对齐 **host 976×578 / HostArea+game 960×540 rel 0/0/0/0**→重复点「附加运行…」走已有 host 去重 Info（“已有打开的宿主窗口，已切到前台，不会重复附加。” hostCount=1）→点 **`断开附加`**→标准 MessageBox“只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？”点是(Y)→**宿主关闭 hostGone 417/622ms、主窗回前 420/624ms、原游戏 PID alive 且恢复独立顶层窗口 `80,80,960×540`（parent=0）、appAlive=True、cleanup finalGtbox=[] finalGame=[]（残0）**。
- **无候选**：不启动任何游戏；Info“未检测到正在运行的游戏…本次不会自动启动新游戏…”；Game 进程 before/after=0、无新 host。
- **不支持（Electron/CdPAttach）**：Info“该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）…Electron 没有调试端口…”；Game 进程 before/after=0、无新 host。
- **UTW 显式附加未由本代理真机测**（时间/按 lead 暂停 GUI 供发布）；由 library 在 H1.87.59 上补测。本代理 R43 独立验证了 UTW 隐式预启动接管/对齐/关闭；R44 显式 attach 的 UTW 候选/嵌入行为基于同一 AttachExistingAsync 路径，报告如实列为未测。

## 1. 代码实现（写作用域 6 文件，+325/-10；提交 d89496c2）
- **A `NativeEmbedSession.cs`（+103）**：
  - `public sealed record RunningGameCandidate(int Pid, string Title, IntPtr WindowHandle, DateTime? StartedAt)`。
  - `FindRunningCandidates(GameEntry)`：只读枚举 `Process.GetProcesses()`，跳过自身、仅匹配 `MainModule.FileName` 全路径与 game.ExePath 完全相同；候选窗口 `PickGameWindow`→`UsableMainWindowHandle`→`MainWindowHandle`，要求 `IsWindow && IsWindowVisible`；返回按 PID 排序的 `PID/标题/窗口/Creation`；不启动进程、不写游戏；无权限/异常仅日志返回空；不暴露不相关进程。
  - `SupportsExplicitAttach(RuntimeHostMode mode) => mode == RuntimeHostMode.Embed`（WebFile/StaticHttp/CdPAttach/Unsupported 均不支持）。
  - `AttachExistingAsync(GameEntry game, TimeSpan? timeout=null, CancellationToken ct=default, int expectedPid=0, IntPtr expectedHwnd=default)`：**绝不启动新进程/不做 Prep/日区/写回**。`expectedPid>0`（MainVM 确认的特定实例）只接受该 PID：`Process.GetProcessById(expectedPid)`、`MainModule.FileName` 仍等于 game.ExePath、`expectedHwnd` 非零且 `IsWindow+IsWindowVisible`、`GetWindowThreadProcessId(expectedHwnd)==expectedPid`；任一不满足立即抛“你确认的游戏实例已退出或窗口已变化；未附加且未启动新进程。”，**不回退其它候选**。`expectedPid==0` 保留旧扫描（selfTest用），候选消失/超时抛“未检测到正在运行且主窗口可用的同 exe 游戏；未附加且未启动新进程。”；成功返回 `NativeEmbedSession{AdoptedExisting=true, LastLaunchSize=(1280,720), DesignAspect=1.7778, GameHwnd=确认窗口}`。普通 `StartAsync` 既有自启/隐式接管路径未改。
- **B `NativeHostWindow.xaml.cs`（+116 左右）**：
  - ctor 新增可选 `bool adoptExistingOnly=false, int attachPid=0, IntPtr attachHwnd=default`（旧调用不传默认 false 不变）；字段 `_adoptOnly/_attachPid/_attachHwnd`；`ModeText` adopt 模式显示“原生窗口嵌入（附加运行中游戏 · 仅接管窗口/不写回）”；`_openHosts` 静态登记（构造加入/Closed 移除）；`TryActivateOpenHost(gameId)` 激活已有非 closed 同游戏 host（不重复创建；由 MainVM 前置+确认后二次去重）。closed 移除静态；`_openHosts.Add(this)` 构造中 add，Closed 总清理。
  - `StartAsync` 最前 `if(_adoptOnly){ await StartAdoptOnlyAsync(); return; }` → **完全跳过** RGSS/边界提示/ProjectSaveQueue Flush/`RuntimeTranslationPrep.Prepare`/SafeRunCopy/写回询问/启动分辨率/StartAsync 自启/RGSS 注入；`StartAdoptOnlyAsync` 只调 `AttachExistingAsync(_game, 3s, cts, _attachPid, _attachHwnd)`，`WatchGameProcess`、`TryEmbedAsync`、首次 `ResizeSessionToHost`、正常 auto relayout/自动对齐（mode=match时）、悬浮 Overlay（Loaded 既有 EnsureOverlay）照常；不执行任何 Prep 依赖翻译；MainVM 传 `apply=null, restore=null`（Overlay/旧按钮应用/还原禁用）。附加失败/取消/实例退出：UI Log+`Core.Log.Warn("附加失败：…（未启动新进程；游戏保持原样）")`+Toast+`Close()` 安全回主窗，不碰原游戏；取消分支只 Log 不抛。
  - **C adopted 断开**：Overlay 运行组动态 `var adopted=_session is {AdoptedExisting:true}`：原「结束游戏」→ Label **`断开附加`**，Confirm“只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？”，Execute=`Close()`（OnClosing `ShouldEndGameOnHostClose(...,adopted=true)=false`→`session.Stop(false)` 只 Detach 并还原顶层样式/可见窗口，绝不杀）；「关闭宿主」Confirm 文案 adopted 版同样说明只解除；`StopGameCore()` 增加 adopted 分支 `Stop(false); _session=null; Log("已断开附加…"); Close()`；旧隐藏按钮 `OnStopGame` adopted 也改断开确认。普通自启仍显示「结束游戏」并 `Stop(true)` 保持原语义。
  - 详情已由 generic 审查 2 must-fix 并复核 static Ship；`_openHosts` 过滤 `!_hostClosed` 激活，未过滤加载中窗口。
- **D `MainViewModel.Runtime.cs`（+65）**：新增 `public async Task AttachRunningGameAsync(GameEntry game)`：Busy return；SelectedGame=game；后台项目加载时等待并身份复核；`RuntimeHostPlanner.Plan` 非 `NativeEmbedSession.SupportsExplicitAttach`→诚实 Info（首版仅原生窗口嵌入、Electron/MV/MZ/Twine 不支持）且不启动；**plan 支持后、候选扫描之前**先 `NativeHostWindow.TryActivateOpenHost(game.Id)`→已有 host 激活+Info“已有打开的宿主窗口，已切到前台，不会重复附加。”返回（解决 GTBox 自己嵌入是 child 不属顶层候选的 must-fix）；`FindRunningCandidates` 无候选→诚实 Info“未检测到正在运行的游戏…本次不会自动启动新游戏…若确实已打开可能权限无法枚举”；有候选：列出 `PID · 标题 · 启动时间`，能力确认文案（只接管窗口和悬浮工具栏，不重写游戏文件；按引擎保守说明运行时翻译依赖启动前准备/写回，附加不保证注入；取消/关闭只解除、不结束已打开游戏；RunInJapanese 时加日区启动不适用）；取消→直接 return 不动任何进程；确认后再次去重；把确认候选的 `candidate.Pid/candidate.WindowHandle` 写入 `new NativeHostWindow(game,null,null,adoptExistingOnly:true,attachPid:...,attachHwnd:...)`；**MainVM 不再提前写 Core.Log 成功行**；Host 真正 attach 成功才写唯一一条 `Core.Log.Info("显式附加宿主已接管：{title}（PID…，HWND…，engine）；仅接管窗口，不写回、不新启动、不结束原游戏。")`；StatusText 设“正在附加运行中游戏…（仅接管窗口，PID…）”（极端 race 失败仍可能短暂停留，见风险）。
- **D UI `ConstructivistShellWindow.xaml`（+16/-?）/code-behind（+6）**：游戏库卡片第2行改两行 Grid：上行原“默认封面 · 素材封面”，下行按钮组：新 **`附加运行…`**（`CButtonPaper`, Padding 8,3 FontSize11, IsEnabled=CanInjectRun, `AutomationProperties.AutomationId="AttachRunningButton"`, Name=“附加运行…”`, Tag/Click=`OnCardAttachRunClick`, ToolTip 说明不启动新游戏/不写回/不结束原游戏）→ 原注入运行→原开始翻译；新 code-behind `OnCardAttachRunClick` 调 `_vm.AttachRunningGameAsync(card.Game)`。两行布局避免 1100 宽三按钮挤压/与左文案重叠（视觉风格不变；BOM 按 generic 提醒保留/恢复）。
- **E 自检 `SelfTest.EmbedDisplay.cs`（+29）**：新增 3 条（Debug 基线 1538→**1541**）：①能力矩阵仅 Embed true、其余 false；②`FindRunningCandidates` 对未运行 exe 返回空 + `AttachExistingAsync(timeout 180ms)` 明确失败且进程数 0→0（不启动新进程）；③`ShouldEndGameOnHostClose(embedded, adoptedExisting=true, ...)` 永远 false、普通 true。已有对齐 5 条+偏好 5 条保持。
- generic 2 must-fix 修复：①MainVM 去重提前到候选扫描前（确认后二次检查保留）；②MainVM 把确认 `expectedPid/expectedHwnd` 传入 Host ctor→`StartAdoptOnlyAsync`→`AttachExistingAsync`，三重校验不匹配抛且不回退；另把 MainVM 提前日志移除、由 Host 成功时唯一 Info。

## 2. 自检
- `dotnet build ... -c Debug --no-restore -v q -o tools\compat-open-attach\build-debug`：**0 错误**（must-fix 后最终构建；从 d89496c2 重建，测试后删除 build-debug）。
- 隔离 `--selftest`（`tools\compat-open-attach\selftest-data-r44`、独立 APPDATA/TEMP）：**1541 / 1541 全部通过**（基线 1538+3；日志 `tools\compat-open-attach\evidence\selftest-r44-debug.log`，源 selftest-20261224-033043.log）。3 条 PASS：能力矩阵；无候选 AttachExistingAsync 失败且 procCount 0→0；adopted never killed。

## 3. 真实 Debug 真机（WOLF 2.23，100% DPI；真实 exe 无副本/无额外备份；独立 data/home）
外部 runner `r44-open-attach\chona\run-explicit-r44.ps1`（真实 UIA 点击卡片按钮/对话框/悬浮层；每轮独立 data/home；结果 `chona\evidence\{WOLF-r1,WOLF-r2,nocandidate,unsupported}\summary.json`、`attach-wolf-r1.out/r2.out`、`nocandidate.out`、`unsupported.out`；完整舞台/UIA 文件在上述外部 evidence 目录，不入 repo）。
### 3.1 WOLF-r1（完整流程 9/9 checks True）
- 预启动真实 WOLF `Game.exe` **PID18408**，可见顶层 `0x2409DC` rect `464,219,976×579` client `960×540`。
- H Debug **PID19668** 主窗 `0x2608BA` rect `320,110,1280×860`；卡片 UIA 找到 `附加运行…` Button aid=`AttachRunningButton`（bounds 614,574,75×36；原注入运行 695,574,80×36；开始翻译 781,574,80×36，三者无重叠，间隔6；**该轮主窗 1320×860**）。
- 点击后出现 ThemedDialog 确认框：文本含 **“检测到正在运行的游戏（将附加第一个候选，其余保持运行）：1. PID 18408 · … · 启动于 …”**、“只会接管现有窗口和悬浮工具栏，不会重写游戏文件”、“如译文尚未写回，运行中的游戏不会因附加而自动出现译文”、“运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文”、“取消或关闭只解除附加，不结束你已经打开的游戏”+“继续附加…？”；点 `确定`=True。
- Host `0x26087C` 出现；嵌入子窗 **`0x2409DC` PID18408**（与预启动同 HWND/PID），rect `480,281,960×540` client960×540；当前同 exe 进程 pids=[18408]（无新 Game）。宿主日志唯一成功行：`[03:44:39] INFO 显式附加宿主已接管：変態兎頭巾（PID 18408，HWND 0x2409DC，generic）；仅接管窗口，不写回、不新启动、不结束原游戏。`（另命中行 `显式附加：命中已确认的运行中游戏 PID=18408 hwnd=0x2409DC …`）。
- 悬浮 GT 可见 rect `1514,194,64×44`；展开 UIA 包含 **`断开附加`**、`对齐游戏分辨率`，不含 `结束游戏`。
- 点击 `对齐游戏分辨率` clicked=True → **host `472,251,976×578` / HostArea `960×540` / game `960×540` client `960×540` rel `0/0/0/0` inside=True centered=True samePx=True**。
- 去重：再次 UIA 点主窗 `附加运行…`→Info“已有打开的宿主窗口，已切到前台，不会重复附加。”→点 `知道了` 关闭→hostCount 仍 1。
- 点悬浮 **`断开附加`** clicked=True→标准 MessageBox 文本 **“只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？”** 按钮 `是(Y)/否(N)`→点 `是(Y)`；**hostGoneMs=417、mainForegroundMs=420、原 Game PID18408 alive=True、恢复独立顶层窗口 `0x2409DC` rect `80,80,960×540`、appAlive=True**；cleanup finalGtbox=[] finalGame=[]。
### 3.2 WOLF-r2（完整流程 9/9 checks True）
- 预启动 PID **8640** 顶层 `0x1B0568` rect464,219,976×579 client960×540；H PID13044 主窗0x1F0820，host `0x140A54`；确认框列 PID8640；嵌入子窗 `0x1B0568` PID8640 rect480,281,960×540，同PID/HWND无新Game；悬浮GT可见、含断开附加不含结束游戏；对齐 **host `472,251,976×578` / area960×540 / game960×540 rel0**；去重 Info 关闭后 hostCount1；点 `断开附加`→MessageBox 是(Y)→**hostGoneMs=622、mainForegroundMs=624、原 Game PID8640 alive、顶层 `0x1B0568` rect `80,80,960×540`、appAlive=True**；cleanup []/[]。
- r1/r2 全部 9 checks：`confirm-lists-candidate-and-capability`, `same-pid-hwnd-embedded`, `host-log-explicit-attach`, `overlay-disconnect-not-endgame`, `overlay-gt-visible`, `align-1to1`, `dedup-activates-existing-no-second-host`, `disconnect-keeps-existing-alive-top`, `disconnect-returns-main` 均 True。
- 说明：03:33/03:39 的早期脚本尝试卡在外部脚本未正确点 Info 的“知道了”/MessageBox“是(Y)”，不是产品问题；修好外部脚本后 03:44/03:45 最终两轮完整通过（数据见上）。产品确认文案/按钮正确。
### 3.3 无候选（`nocandidate`；fresh data 有 WOLF 库项，不预启动游戏）
- 点击卡片 `附加运行…`→Info 文本含 **“未检测到正在运行的游戏。请先用 Steam / 启动器 / 双击打开游戏并保持运行，再点「附加运行…」。本次不会自动启动新游戏，也没有改动任何进程。若游戏确实已打开，可能是当前权限无法枚举进程/窗口。”**；点 `知道了`；同 exe 进程 before=[] after=[]；无 GTBox host 创建；cleanup []/[]。
### 3.4 不支持（`unsupported`；隔离库项 EngineId=electron，ExePath 指向真实 WOLF exe，仅能力矩阵验证不启动）
- 点击 `附加运行…`→Info 文本含 **“该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）。…普通双击的 Electron 没有调试端口，无法附加；MV/MZ/Twine 内置宿主不附加已打开的 exe。原因：Electron：由 GTBox 启动后 CDP 附加注入（游戏窗口独立）”**；点 `知道了`；同 exe 进程 before=[] after=[]；无 host；cleanup []/[]。

## 4. 未验/风险/限制（如实）
1. **仅 WOLF 2.23 100% DPI 真机**；UTW 显式附加真机未由本代理执行（lead 停 GUI 发布；H1.87.59 交 library 测）；其它引擎/多显示器/非100%DPI未测；候选枚举对 WOLF/非 Electron 正常工作，无权限环境下仅空候选+提示。
2. **UI 1100 宽 smoke 未由本代理实际运行**（真机卡片为1320宽；三按钮实测 bounds 614..861 无重叠）。XAML 已把卡片第2行拆成上下两行（按钮独占行）防1100挤压，仍应由 library H 的 release-ui-smoke 1100 复测；不排除 1100 下按钮组本身宽度超出卡片，若溢出需 library 反馈（本代理无法在停 GUI 后验证）。旧 UIA 的注入运行/开始翻译名字/位置未改（仅下移一行），本代理 WOLF 测试未直接点旧按钮。
3. **确认→附加之间实例变化竞态**未真机构造：代码 expectedPid/HWND 三重校验不匹配立即抛“你确认的游戏实例已退出或窗口已变化；未附加且未启动新进程”，Host Close 不新启；未用真实消失候选演练；同 exe 多候选只列全部+附加第一个（按PID排序）未测多实例选择；PID复用已由 HWND所属PID+路径校验缓解，未专门压力。
4. **取消确认框**“取消”路径未点击真机（只验证确定/去重Info知道了/断开是(Y)）；代码确认 false return 不改进程；`_adoptOnly` 下 apply/restore=null，Overlay 应用/还原禁用；**未见/未测自动Prep或写回**（代码分支未调用；日志未见翻译准备；未对真实游戏文件做前后哈希，仅按设计不触写）；adopted 的 Follow/auto对齐 match 组合未真机（本轮独立 fresh data 默认 follow；对齐按钮手动验证）。
5. `MainVM.StatusText` 在 Host attach race 失败时可能短暂保持“正在附加运行中游戏…”（非阻断，generic 已建议后续清）；Host 成功才写唯一主日志；附加模式下显示“断开附加/关闭宿主”等文案正确；未改 `结束游戏` 自有游戏杀进程语义（本轮未点自有游戏结束）。
6. 未做显式附加入口加载条/进度提示（需求③未开始）、Electron外部CDP/MV-MZ/Twine附加不支持（明确提示不启动）、未做每游戏记忆附加模式；未改版本/commit/push/Release/签名；未碰真实库/存档/无副本无额外备份；真实游戏自然写自身文件不属测试改动。
7. 清理：fresh Debug `tools\compat-open-attach\build-debug` 真机后已删；selftest-data/home 已删；repo工作树 clean（d89496c2）未留大文件；外部 audit 保留完整脚本/阶段；报告 `docs\evidence\open-then-attach-explicit-2026-12-24.md` 与轻证据已拷入 repo `tools\compat-open-attach\evidence\`（r44-explicit-attach-evidence.json、r44-WOLF-r1/r2-summary.json、r44-nocandidate/unsupported-summary.json、r44-*-out.log、selftest-r44-debug.log）。收尾所有轮次 cleanup finalGtbox/finalGame=[]，无本代理进程残留。

