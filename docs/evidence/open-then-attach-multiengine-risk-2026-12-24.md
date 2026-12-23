# Round48 R44 adoptOnly 显式附加 × 预启动 Ren'Py/Unity/VX Ace/Godot 风险小分析（2026-12-24）

- 工作根 `H:\File\DeepSeek\GTBox` HEAD `ff03c25a`（1.87.61，R44 adoptOnly 代码自 `d89496c2` 未改）。**只读小分析，不改产品**；唯一写入本报告。library 正做预启动真实游戏实测；未拿到其本轮新结果前本报告为静态清单。
- **task228/R48b 方案B最终复核（06:36，产品提交 `9cfd9c35` 1.87.62；仅2函数文件+87/-15+版本号）：无must-fix，文案/能力诚实修复正确，不改注入行为；真机VX Ace sayoko证据已复制repo并核对。** `RgssAdoptHonesty` 纯helper（Host.cs尾部 :2001+）：
  - `CheatHint(isVxAce,installed,adoptOnly)`：installed优先→已装F8原文（不误伤）；adoptOnly&&vxace&&!installed→`AdoptCheatHint`明确“显式附加仅接管…不启用RGSS运行时注入，需注入运行/装脚本重启；若游戏仍在启动，请等进入标题/主菜单后再附加”；普通vxace仍原文“默认关闭…env”；非vxace RGSS仍原“可装脚本”。
  - `OverlayCapabilities(...)`：supportsRgss false→—；adoptOnly&&vxace&&!installed→“显式附加不启用RGSS运行时注入（需注入运行/装脚本）”“显式附加不启用RGSS运行时注入”；其余保留原注入/补丁/需安装分支（`rgssWillInject`多`&&!injected`但injected分支优先，普通行为不变）。`OverlayDetails`传参正确（`_adoptOnly`/CheatInstallButton可见性）。
  - `OverlayCheatTextVxAce(...)`：installed→null交回原已装路径；adoptOnly→`AdoptOverlayCheatText`明确不启用/不加载探针/不启用F8或地图（不含等待/30秒/启用承诺）；普通自启 injected/optIn/默认关闭原文案逐字保留。`OverlayCheatText`/`SetupCheatPanel`已接线helper。
  - `InitRgssInjectionAsync`/`StartAdoptOnlyAsync`/`StartAsync`未改，普通自启/已装脚本/无env/已注入均原行为；仅UI文案分流。
  - 新自检4条（total **1549/1549 PASS**，repo轻证据 `tools\compat-open-attach\evidence\chona-r48\selftest-r48-debug.log` 06:27:21已读；校验adopt不承诺等待/30秒/F8、已装照常、普通opt-in原文、无opt-in/已注入原文）。**R48b真机sayoko（预启动+隔离data/env GTBOX_RGSS_INJECT=1未装脚本；`chona-r48\sayoko-r48-summary.json` completed checks 5/5 True，UIA文案已读）**：预启动PID9204/hwnd0x3909DA→显式附加host0x1E0AC4 child同PID/HWND；作弊页实读仅“显式附加模式仅接管窗口/悬浮栏，不启用RGSS运行时注入；F8/地图需注入运行自启(opt-in)或装脚本重启…不会加载运行时探针，也不会启用F8或实时地图。”；状态详情`作弊 显式附加不启用RGSS运行时注入（需注入运行/装脚本）·实时地图 显式附加不启用RGSS运行时注入`；无“正在等待/约需30秒/等待注入就绪/已启用运行时”；断开后原sayoko aliveTrue。**同env普通自启（清理预启动后点注入运行）**：作弊页原文`已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）…`，详情`运行时注入（等待游戏就绪）/等待注入就绪`，显式附加不启用=False→原样保留；首轮06:32 normal False是脚本5s查太早（host尚在离屏加载），06:33重跑全绿。报告 `docs\evidence\open-then-attach-rgss-honesty-2026-12-24.md` 11.3KB 已落盘。残余未验：真实安装作弊脚本后的已装F8路径仅selftest（未真实安装）、鲁克斯利亚/普通自启30s后实际注入F8、H1.87.62安装/library多引擎；一般附加确认框尚未加“等进入标题/主菜单再附加”（仅VX Ace作弊hint有），非阻断。**本条必须修已闭环，无剩余must-fix。**

## Round49 追加只读复核（06:59，diff未提交）：通用确认框统一“先等标题/主菜单”提示 — **Ship，无must-fix**

- diff仅 `MainViewModel.Runtime.cs +19/-5`、`SelfTest.EmbedDisplay.cs +18`（另未跟踪临时 `GTBox.App_ljulrdfa_wpftmp.csproj` 为构建临时文件，提交前应清理）；**未改 `AttachRunningGameAsync` 候选/确认/取消/去重/建Host任何行为**。
- 新增 `AttachConfirmCopy.Build(candidateList,runtimeNote)`：原完整文案保留——头部“检测到正在运行的游戏（将附加第一个候选，其余保持运行）：\n{候选PID/标题/启动时间}”、新增 `StartupWaitHint`（“若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。”）、原“只会接管现有窗口和悬浮工具栏，不会重写游戏文件”、{按引擎runtimeNote}、原“运行时翻译仅在…不保证注入译文”、原“取消或关闭只解除附加，不结束你已经打开的游戏”、原“继续附加…？”。新提示位于候选后、只接管句前，**统一覆盖所有走确认框的 Embed 引擎（WOLF/UTW/Unity/Ren'Py/VX Ace/Godot/通用）；非Embed（MZ/Twine/Electron）走更早的Ui.Info不支持提示，不弹此框也无歧义**；日区附加备注仍由 runtimeNote 追加，保留。
- 调用处：`var ok = Ui.Confirm(AttachConfirmCopy.Build(list, runtimeNote)); if (!ok || !ReferenceEquals(SelectedGame, game)) return;` 与旧逻辑一致；取消不扫描/不改进程/不建host；候选列表/确认后PID/HWND绑定/去重不变。纯文案helper无副作用。
- SelfTest新增1条断言（预期Debug1549→1550；chona fresh日志待）：含StartupWaitHint/标题或主菜单/启动Loading黑屏，且原候选PID标题启动时间/仅接管/不重写/运行时说明/不保证译文/取消不杀/继续附加全保留；覆盖单一样例；无逻辑测试需要。**静态Ship，无must-fix；只需提交前清掉临时wpftmp并给fresh selftest计数。**
- **R49最终证据复核（07:07，产品2文件+32/-5 + 版本号，外部build0错、wpftmp已清；报告 `open-then-attach-confirm-hint-2026-12-24.md` 7.5KB、轻证据 `tools\compat-open-attach\evidence\chona-r49\` 已读）**：fresh selftest **1550/1550 PASS**（源07:00:02，新增1断言实读）；WOLF预启动（PID13212 hwnd0x85087E，当时System Start-up标题）→H Debug点附加运行→`uia-confirm-dialog.json` UI A实读完整新提示+原PID/启动时间/只接管不重写/runtimeNote/不保证译文/取消不杀/继续附加全在；`WOLF-confirm-r49-summary.json status=completed` 内部 **9/10 True**：文案相关6项（hint-title-mainmenu/candidate-pid-title-time/only-takeover-no-rewrite/no-translation-guarantee/cancel-dose-not-kill/continue-attach-question）+ `cancel-original-game-alive-same-pid=True pids=[13212]/newGamePids=[]`、`cancel-no-host-created=True`、`cancel-main-alive=True`；**唯一False=`cancel-dialog-closed`**：点取消后约900ms WinProbe仍枚举到ThemedDialog可见窗口（`afterCancel.dialogGone=false`），同时appAlive/mainVisible/mainForeground=True、原Game活、无新Game、无host、无残留。chona报告§3如实注明非产品问题（关闭动画/枚举滞后或脚本判定；首轮/二轮一致；主窗已回前台且清理无残留），未夸称句柄即刻消失——**同意不作为产品must-fix/不阻碍Ship**，但证据口径应为文案6/6+取消行为核心True、内部9/10而非“全绿”；如需严格确认可后续复查窗口句柄/枚举消失。未验：RenPy/Unity/VXAce逐引擎实读（同一Build静态覆盖）、确定→附加→断开同轮未跑、H1.87.63/library。**最终：R49 Ship，无must-fix；fresh selftest1550，与文档/报告一致。**
- 对照：`NativeEmbedSession.FindRunningCandidates/AttachExistingAsync`（:905-998）、`NativeHostWindow.StartAdoptOnlyAsync`（:约795-840）、`MainViewModel.AttachRunningGameAsync`（:62-121）、`EmbedDisplay.IsTrustworthyAspect`、`RuntimeTranslationPrep`（Unity/Godot/RenPy）、RGSS `InitRgssInjectionAsync`/`OverlayDetails`/`OverlayCheatText`/`SetupCheatPanel`、R44审查/可行报告。

## 结论

- **adoptOnly 的“只接管窗口、不启动、不写回、不Prep、不断言已注入译文”总体成立**：FindRunningCandidates 仅同 exe 全路径 + 可见顶层窗；确认后 PID/HWND 绑定；无候选不启动；Ren'Py/Unity/Godot 运行时译文依赖 Prep/已安装桥；UI `runtimeNote` 对 unity/godot/renpy/vxace 已保守说明“通常依赖启动前准备/写回；单纯附加不会注入译文”，MZ/Twine/Electron 不支持提示诚实。
- **发现 1 个明确的 must-fix/一致性 bug（VX Ace 显式附加 + `GTBOX_RGSS_INJECT=1` 作弊桥虚假承诺）**，已立即消息 lead+chona（见下）。其余为高风险观察/重点实测清单，不是已证明的广泛回归。
- 另建议（非阻断文案）：adoptOnly 跳过 VX Ace 6s 首帧稳定等待与 Unity NTRMAN 启动门控；预启动游戏已进入标题时没问题，但若用户在启动/黑屏阶段就点附加，可能复现黑屏/停 Loading；确认框可加“请等游戏进入标题/主菜单后再附加”。

## Must-fix（已消息 lead+chona）：VX Ace adoptOnly 不注入 RGSS，却显示“等待/已启用运行时注入”
- **触发**：VX Ace 游戏未安装 RGSS 作弊脚本 + 环境 `GTBOX_RGSS_INJECT=1` + 用户先手动启动游戏 → GTBox「附加运行…」→确认→`StartAdoptOnlyAsync`。
- **代码事实**：`StartAdoptOnlyAsync` 只调 `AttachExistingAsync`/`TryEmbedAsync`/自动重排/对齐，**从不调用 `InitRgssInjectionAsync`**（普通 `StartAsync` 在 Embed 后会调）；故 `_rgssInject` 永远 null。但 `OverlayDetails`（NativeHost:288-290）`rgssWillInject = RgssCheats.Supports && vxace && !IsInstalled && RgssRuntimeInjectionOptIn()` 仍 true → 显示 **“运行时注入（等待游戏就绪）”/“等待注入就绪”**；`OverlayCheatText:317-318` 显示 **“已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）；就绪后游戏内按 F8…实时地图自动显示”**；`SetupCheatPanel:1735` 也提示设 env 后重启选择启用。实际永不发生→用户等待、F8无效、实时地图空，明显误导。
- **最小修（二选一，倾向 B 最小诚实保守；需 lead 派单）**：
  - **B（推荐）**：保持首版 adoptOnly 只接管不改注入；`OverlayDetails/OverlayCheatText/SetupCheatPanel` 在 `_adoptOnly`/adopted 时明确显示“显式附加首版不启用 RGSS 运行时注入；F8/实时地图请安装作弊脚本后重启游戏，或关闭后用「注入运行」（opt-in）”，不再显示“等待/已启用”；README/报告注明限制。
  - **A（可选，需真机）**：adoptOnly 嵌入后也按原 opt-in 条件调用 `InitRgssInjectionAsync()`（远程 attach 已运行进程不涉及 Prep/写回）；但属首版外新增行为，需确认对预启动 VX Ace 远程 LoadLibrary/Eval、权限和取消清理均正常。
- 影响范围仅 opt-in+未装脚本 VX Ace 的显式附加；普通启动/写回/已装脚本不受；非阻断翻译主流程，但文案是明确 false promise，故列 must-fix。

## 各引擎预启动 adoptOnly 风险/实测项

### Ren'Py
- **命中/进程**：FindRunningCandidates 只认同 `game.ExePath` 完整路径且有可见顶层主窗的进程。Ren'Py 发行常见 `Game.exe`（或 `game.exe`/自定义名）；若用户先开的是 Ren'Py launcher（另一 exe）再由其启动子进程游戏、或游戏由不同 exe/启动器 stub 重启，可能路径不匹配→“未检测到正在运行”。library 应用预启动真实 Ren'Py 样本确认实际进程 exe/窗口。
- **覆盖层**：adoptOnly 跳过 `RuntimeTranslationPrep.PrepareRenpy`，不会写/刷新 `game\GTBoxTranslate.rpy`；若用户之前用过 GTBox 留有覆盖层，预启动会加载**旧版覆盖层**（可能过时）；若从没生成则原文。UI runtimeNote 已说“通常依赖启动前准备/写回，单纯附加不会注入译文”；overlay Details 翻译显示“不适用”（_apply=null）。不是 bug，但可在确认框更具体：“仅当 game 目录已有旧覆盖层时 Ren'Py 可能显示旧译文，不会写入新覆盖层”。
- **启动速度/标题**：Ren'Py 冷启动窗口先出现后渲染；adoptOnly 无加载窗/无 WaitReady，立即 Embed；若用户点附加时游戏还在黑屏/启动，可能接管早/显示黑屏 loading，最终会完成；预启动已到标题则正常。4:3 Ren'Py：Embed 捕获客户区 aspect 与 launchAspect1.778 差异>0.02→IsTrustworthy=true→GameAspect=1.333，Resize按实际4:3 Fit，不强制16:9；无DPI/比例必须修。
- **实测项**：预启动 TheHeroine/其它 Ren'Py→候选标题/PID/HWND→确认→嵌入/Overlay→disconnect原Game顶层/残0；有旧gs overlay与无overlay文本差异；launcher/多进程；取消/断开；键盘/IME/焦点。

### Unity
- **XUnity 译文**：adoptOnly 跳过 `PrepareUnity`：不导出最新 gtbox.txt、不起/复用 XUnityBackendServer、不写 AutoTranslatorConfig/校验。预启动 Unity 只有在**启动前已安装 BepInEx+XUnity**时才可能翻译；若 XUnity 已装但配置指向已关闭的 GTBox 本地后端，未命中词典可能等/失败；若仅 GTBox 之前内嵌时临时起过后端，本次无后端。UI runtimeNote 对 unity 明说“通常依赖启动前准备/写回；单纯附加不会注入译文”，Overlay 翻译能力“不适用”，基本诚实；建议确认框明确“Unity需游戏启动时已加载XUnity；附加不会安装/启动后端”。
- **NTRMAN 启动门控**：普通 StartAsync 对 Chona/ChristaAndTonyo 会先顶层等 Player.log+settle再 Embed（防提前 SetParent/前台切换停 Loading）。adoptOnly 不走 gate、不等待6?；用户手动预启动通常已过 gate；但若窗口刚出现/仍 Loading就点附加，可能提前 SetParent 触发同样 Stuck Loading（注释509-510的风险）。建议确认文案“等进入标题/主菜单再附加”；library 实测预启动“刚开窗/已加载”两种时点（NTRMAN若可）。
- **窗口/多实例**：Unity 可能有 splash/owned窗口；PickGameWindow 面积>10000、严格/放宽owner找最大，`p.MainWindowTitle` 可能显示 splash/启动中标题；绑定HWND正确但确认列表标题可能不直观。有权重/启动器/子进程不同exe则不命中。4:3/非16:9 Unity按实际 GameAspect 适配（若客户端比例恰好16:9则Design16:9一致）；无必须修。
- **实测项**：预启动 Adelaide_Inn/Chona→attach overlay/geometry/键鼠/IME；XUnity 有无两种；刚启动 vs 已到标题；launcher/多实例。

### VX Ace
- **RGSS opt-in虚假承诺**：见上必须修。
- **跳过6s首帧稳定等待**：普通 StartAsync 对 vxace 固定 `Delay(6000)` 后再 Embed（防早 SetParent/改样式偶发黑屏）。adoptOnly 无此等待，若游戏还停在启动/初始化阶段就点附加，可能黑屏/画面异常；预启动已进入标题通常安全。确认文案建议要求等标题/主菜单后附加；library可测早/晚时点。
- **翻译/补丁**：adoptOnly 不写回、不 Prep；预启动 VX Ace 只有游戏启动前已经写回/已装兼容补丁时显示译文；UI runtimeNote“运行时译文依赖启动前准备/写回”正确。作弊脚本仍可在 Overlay/作弊页手动安装（写 Data\Scripts.gtbox.*，装后需重启才生效，附加入口不会写）；非自动，无违背“不写回翻译”。
- **窗口/比例**：VX Ace `Game.exe`/顶层可见；sayoko warm game1075×822 非16:9；adopt Embed 实测 aspect1.307 vs launch1.778→trusted GameAspect，Fit按实际宽高比，正常；无DPI必须修。
- **实测项**：预启动 sayoko→attach（早/标题后）、opt-in env时Overlay F8/地图实际（预计无效→验证是否命中上述bug）、安装作弊脚本重启后附加F8、翻译写回前后、disconnect顶层/残0、键盘/IME。

### Godot
- **安全副本/覆盖包不生效**：普通 StartAsync 的 `---main-pack` ExtraArgs 或 `GodotRunCopy` 安全运行副本只在 GTBox 启动时准备/传入。预启动原 Godot exe 是用户手动启动、无 overlay参数→adoptOnly 仅接管窗口，不注入覆盖包/不切换到安全副本；UI runtimeNote“godot通常依赖启动前准备/写回；单纯附加不会注入译文”诚实。
- **路径/候选**：只匹配 `game.ExePath` 原 exe；若之前 GTBox 安全副本进程仍在跑（副本 exe 在 GTBox data 目录，路径不同），FindRunningCandidates 不会当作原游戏；若同游戏已有 GTBox host 打开 TryActivateOpenHost 会先激活；用户 detach 安全副本后再附加原exe则可能无候选；属边界。Godot 导出一体exe无launcher通常命中。
- **启动/全屏**：Godot 可能有独占全屏，Embed TryDerestrictFullscreen 失败返回false，host 留外部窗口；adoptOnly无加载窗；预启动已窗口化正常。800? adopt无WaitReady，若仍启动中窗口较早则接管快；预启动到标题测。
- **实测项**：预启动 Going Flat/其它Godot→attach 候选/嵌入/Overlay/关闭残0；确认无覆盖包译文；原exe vs安全副本路径；全屏。

### MZ/Twine/Electron/未知
- RuntimeHostPlanner.Mode=StaticHttp/WebFile/CdPAttach→SupportsExplicitAttach只Embed→MainVM Ui.Info“首版仅支持原生窗口嵌入引擎…Electron普通双击无调试端口…MV/MZ/Twine内置宿主不附加已打开exe…原因”；不建host/不启动，诚实。若游戏实为Electron/NW但被识别为mz/generic，可能入口不支持或generic仅接管；按引擎识别结果测试。MZ运行时面板只在其WebView2路线，预启动exe不会附加；非bug。
- 若预启动的是错误引擎识别（generic标签导致 runtimeNote走通用句）仍不妨碍native attach；如识别成mv/mz/twine会不支持；library记录实际 EngineId。

## FindRunningCandidates / 确认流程共性风险（实测清单）
- **只认同 exe 完整路径 + 可见顶层主窗（面积>10000）**：①launcher/启动器先开，再由不同exe子进程显示游戏→若 library.ExePath 是启动器或子进程路径不匹配→“未检测到”；②splash/0×0壳/延迟出主窗→候选暂时空；③以管理员启动/保护进程 `MainModule` 读不到→候选空（文案已提示权限）；④同exe多实例按PID升序，prompt列全部并明确只附第一个（不能选）；⑤`p.MainWindowTitle` 可能为启动标题/壳标题/空→显示不稳，但HWND/pid校验绑定；⑥确认后首实例消失/窗口变化→expectedPid/HWND校验抛错Close，不回退不启动（R44已修/已验WOLF）。
- adoptOnly不运行加载窗/就绪等待/auto gate/6s；prestarted assumed loaded；早附加风险如Unity NTRMAN/VXAce；建议确认框统一加“请确保游戏已进入标题或主菜单；若仍在启动/黑屏，等一会再附加”。
- `adoptOnly` 无 `_prep`，OverlayDetails翻译显示“不适用”，_apply/_restore=null；对Ren'Py已有旧覆盖层仍可能显示旧译文（非GTBox本次写入）；不杀既有/断开/顶层恢复已由WOLF/UTW H版验证；其它引擎待library。

## 建议 library 实测优先级（预启动真实样本）
1. **VX Ace sayoko**：无env附加（应正常仅接管、无等待注入文案）；`GTBOX_RGSS_INJECT=1`未装脚本附加（验证上述虚假承诺/决定修法）；已写回/未写回文本；刚启动vs标题后附加；装作弊脚本重启后F8；disconnect残0。
2. **Unity**：Adelaide_Inn或NTRMAN预启动（推荐 NTRMAN若可用）→刚出窗/已到标题两时点；XUnity有无；Overlay/译文/黑屏；键盘/IME；断开残0。
3. **Ren'Py TheHeroine**：预启动已装旧覆盖层/无覆盖层两态译文；launcher/子进程；焦点/输入；disconnect残0。
4. **Godot Going Flat**：预启动原exe/windowed/全屏/安全副本残留；确认仅接管无译文；断开残0。
5. **MZ/Twine/Electron**：点击「附加运行…」→诚实不支持Info且无新进程/无host；确认UI不溢出旧UIA门禁。
6. **通用**：多实例列表/首PID、launcher不同exe、权限受限候选空；确认后首个退出不附第二个；`GTBOX_RGSS_INJECT`文案修复后复测。

## 结论/边界
- 静态未发现 adoptOnly 的“无候选启动/写回/Prep/杀既有”主安全回归；**唯一明确must-fix是VX Ace RGSS opt-in虚假等待/启用状态**（已报lead+chona），建议B最小文案/能力诚实化或A已验证式补调用。其余为风险/实测项；预启动真实引擎数据由library本轮给出后再更新最终判定；本报告只读、未改产品/脚本。
