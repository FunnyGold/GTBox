# GTBox 1.87.61 更新说明（Round46b/80；ponytail；加载窗口加固：加载期 Topmost + 全局 Esc 热键 + 嵌入后恢复加载窗焦点 + Reveal/DPI 变化后按正确显示器重排 + 多引擎真实加载验收）

本版针对 1.87.60 加载窗口在**真实焦点/顶层游戏/多显示器**场景的加固，并完成多引擎实测：加载窗口在加载期间置顶（**Topmost**），即使 Unity 启动门控把顶层游戏还回前台或 Embed 时把游戏设前景，用户仍能看到加载窗并取消；注册 **全局 Esc 热键**（仅加载窗存活期间）使 Esc 在任何焦点/主窗下都能取消；嵌入后若仍在等待就绪，把键盘焦点恢复到加载窗；宿主从离屏恢复到屏幕后立即+后台各一次按正确显示器 DPI `ResizeSessionToHost`，并监听 DPI 变化。**仅 2 个函数文件 +100/-1**（`ConstructivistLoadingWindow.xaml.cs` +76、`NativeHostWindow.xaml.cs` +25/-?）+版本号 7 文件；**未改普通自启/adoptOnly/对齐策略**。本地构建/安装/commit/镜像；**未push/未Release/未签名**。

## 1. 实现（基于 7f68684f / 1.87.60，仅加载路径）

- **`Views\ConstructivistLoadingWindow.xaml.cs` +76**：
  - HwndSource 初始化后 `RegisterHotKey(hwnd, 0x4754, MOD_NOREPEAT, VK_ESCAPE)`；Hook `WM_HOTKEY`→`HandleGlobalEscape`：正常取消走 `RequestCancel()`，错误态/已允许关闭则 `Close()`；`OnClosed` `UnregisterHotKey`+`RemoveHook`；`IsEscHotKeyRegistered`；`FocusCancelButton`。
  - 注册失败不崩：保留 PreviewKeyDown(Esc)+Topmost+按钮点击兜底；热键只在加载窗存活期间占用，取消/失败/成功关闭都注销（进程异常由 OS 回收）。
  - 错误态按钮/×/Esc 关闭；正常态保留取消启动按钮。
- **`NativeHostWindow.xaml.cs` +25**：
  - `_deferReveal` ctor：`_loadingWindow.Topmost=true`（加载期保持置顶，宿主仍 `-32000,-32000` 离屏不露）；Cancel/HandleStartupCancelled/失败/Reveal/异常 catch 复位 `Topmost=false`；失败 `ShowError` 后 `Show()+Activate()` 确保错误窗可见。
  - `TryEmbedAsync` 后若 `_deferReveal && !_startupReady`：单次 `_loadingWindow.Activate()+Focus()`+FocusCancelButton（恢复等待阶段键盘焦点；不改变 Unity 门控把前台归还游戏的逻辑，不频繁抢焦点）。
  - `RevealHostAfterReady` 移到 owner 居中/Show/Activate/UpdateLayout/_startupReady=true/EnsureOverlay 后：立即+`Dispatcher.BeginInvoke(Background)` 各一次 `ResizeSessionToHost()`（按已移入显示器 DPI 重算嵌入尺寸）；defer ctor 订阅 `DpiChanged`：仅 `!_hostClosed && _startupReady` 时 Background Resize（非 defer/普通自启不变）。
  - 启动日志新增 `启动加载窗已启用：Topmost=…，全局Esc热键注册=…`；Reveal 后仍写 `启动加载完成…`。
- **generic 独立审查**（`docs\evidence\startup-loading-multiengine-risk-2026-12-24.md`25KB，含R46b更新）：先静态发现2个高概率风险（加载窗非Topmost/Embed/Unity门控抢焦点导致Esc失效或遮挡；Reveal未按新显示器DPI重排），修复后最终 **Ship 无剩余must-fix**；未发现Godot/RenPy/VXAce准备逻辑依赖宿主前台。
- **版本号7文件** 1.87.60→1.87.61。

## 2. 验证（H1.87.61 + Debug + 多引擎）

### 基础门禁
- **chona最终外部Debug selftest 1545/1545 PASS**（`tools\compat-loading\evidence\chona-r46\selftest-r46-debug.log`，源05:32:26；无新增断言，基线保持1545）。
- **H安装版** prod`1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695`；H首次 selftest **1548/1548 PASS exit0**（`H:\File\DeepSeek\gtbox-audit-20261224\h18761-selftest\logs\selftest-20261224-054446.log`）；H库80/0；H全页UIA **97/97 6/6 exit0**（`r46-round66-uia-smoke-H18761`）；H聚焦UIA **46/46 PASS exit0**（`r46-focused-transfer-H18761`）。

### chona真实Debug WOLF（StableMs=3000拉长等待阶段，100%DPI）
（报告`docs\evidence\startup-loading-focus-dpi-2026-12-24.md`；轻证据`tools\compat-loading\evidence\chona-r46\`）
- **Esc 取消 8/8 checks True**：等待阶段`等待游戏启动就绪…`；loading rect `720,416,480×248` **Topmost=True（Win32 exstyle）**；host `-32000,-32000,1280×860`离屏；**先把前台给主窗（foregroundWasMain=True fg0x5608CE）后再真实 keybd_event(VK_ESCAPE)** → 全局热键取消成功：`loadingGone755 / hostGone756 / gameGone756ms`、host 从未上屏、appAliveTrue、mainVisibleTrue、mainForegroundTrue、residual[]；主日志 `[05:36:13] INFO 启动加载窗已启用：Topmost=True，全局Esc热键注册=True`；cleanup空。
- **× 取消 8/8 True**：同等待阶段/TopmostTrue/离屏，UIA点「关闭加载窗口」→`loadingGone986/hostGone987/gameGone987ms`、host未上屏、主窗可见前台、残0。
- **加固后 WOLF normal success 10/10 True**：加载期loading可见/阶段3段/宿主不上屏无overlay；ready宿主`320,110,1280×860`、loading关闭、Overlay GT`1514,194,64×44`正常按钮、HostArea1264×822/game960×540；关闭796/798/799ms、appAliveTrue/resid[] → Reveal后立即+Background DPI Resize未破坏显示/几何/Overlay/关闭。

### library 多引擎真实样本
（H1.87.60/1.87.61，真实exe直接由H自启，无副本无备份不改存档；报告`docs\evidence\startup-loading-multiengine-2026-12-24.md`+轻证据`tools\compat-loading\evidence\library-r46\`待最终落盘为准）
- **H1.87.60 三引擎成功路径各7/7 PASS**（检查 loading窗先显480×248/阶段/取消按钮，加载期host不上屏/无overlay，就绪后host上屏/loading关闭/overlay含结束游戏/默认follow几何合理/关闭自有Game回主窗残0）：
  - **Unity `Adelaide_Inn_v1.0`**：首加载1049ms `启动并等待主窗口@30`→5648ms稳定@80→host上屏/loadingClosed7621ms（无超时降级）；host320,110,1280×860、game1264×711 same原PID、关闭2241/1847/1847ms。
  - **Ren'Py `TheHeroine-0.1.6.5-pc`**：首加载1060ms→15837嵌入@65→16678等待就绪@80→18123稳定@80→host19725ms；game1264×711、关闭766ms。
  - **VX Ace `sayoko`**：首加载1177ms→8544等待就绪@80→10082稳定@80→host12142ms；game1075×822、overlay有地图VX Ace标记、关闭493ms。
- **H1.87.61 回归成功**：WOLF-r1、Unity（Adelaide_Inn）r2、Ren'Py（TheHeroine）r2 全部 completed 无失败检查、timeoutFalse（Unity hostOnScreenFirstMs5891、game1264×711同PID、关闭2057/2057/1613残0等）；确认 Topmost/全局Esc/Reveal DPI Resize 未破坏成功路径。
- **H1.87.61 Esc/×取消**：WOLF Esc（等待阶段）与×关闭 completed 无失败检查（库脚本采样，按可见loading；与chona Debug相互印证）。
- **H1.87.61 FailRetry**：加载中仅杀自启 Game→加载窗可读错误/host未上屏/自有Game清/主窗alive/resid0 四项 console checks PASS；随后脚本在错误态关闭/重试自动化处挂起（>2min CPU空转，lead仅终止该自用脚本），**“失败后点关闭→同一H重试成功”自动化未完整跑完，如实列未验**；非产品崩溃（H已正常回主窗）。
- **未测**：NTRMAN Unity 启动门控（Chona/ChristaAndTonyo）特殊样本（普通Unity Adelaide成功）；Godot真实样本；异DPI多显示器真实；Ren'Py/VX Ace取消/键盘/IME/覆盖层译文实际渲染；RegisterHotKey失败兜底/多loading窗/错误态真机；详见报告未验。

## 3. 交付/未验
- 代码提交 **b2f961c7b2b8c92b0047bae6ac92bb0c16b24695**（1.87.61）；docs收尾另提交。产品2函数文件 +100/-1+版本号7文件+报告/证据。
- H prod`1.87.61+b2f961c7…`；产物 Setup **95,981,353B** / zip **105,329,419B**；H dist仅留 **1.87.61**（+公开清单1.87.53 9408B）；镜像删最旧1.87.56保留 **1.87.57/58/59/60/61 五版**；未push/未Release/未签名；H真实库/模板/游戏exe未改，无副本无额外备份，收尾无GTBox/WOLF/UTW/Game/Steam残留。
- **仍未验/下一步**：需求①②③首版均已落地；继续多引擎（NTRMAN Unity门控/Godot/其它）与真实混合DPI、Esc按键在其它引擎/IME、失败关闭重试、热键注册失败兜底、多loading窗、真冷启动、更多真实样本；需求②深化多候选选择/竞态/更多引擎分层；需求①非100%DPI/多显示器真实clamp等。整体Objective未完成；目标active。


## 4. 最终补记（2026-12-24 06:00）
- **NTRMAN Unity启动门控真机通过（H1.87.61 library，Chona暖样本）**：首轮脚本observe24s太短（阶段21403ms刚进入等待就绪，host仍离屏loading未关）误报一项False；延长观察上限后 **r2全7/7 PASS**：loaderShownMs991、loading rect720,416,480×248含取消按钮/启动游戏并等待主窗口@30；**顶层Unity门控约16.9s期间加载窗保持可见/前台（Topmost加固）**；阶段 →16893ms 嵌入游戏窗口@65 →17727ms 等待游戏启动就绪@80 →18654ms 等待游戏画面稳定@80 → **hostOnScreenFirstMs20457/loadingClosedMs20457**（同刻先隐藏loading后host上屏）、host320,110,1280×860可见、overlay含结束游戏/对齐、game1264×711同自有PID18488 inside+centered；关闭gameGone713/hostGone713/mainFg713ms/appAliveTrue/resid0。→ NTRMAN Unity门控特殊路径（Topmost加载窗覆盖在顶层游戏加载期间，不阻止Unity获得前台加载）实跑成功。
- **library H1.87.61 FailRetry**：脚本在错误后重试自动化仍挂起未完成（已终止自用脚本/未重跑）；console四checks PASS（错误可读/宿主未露/自有Game清/主窗alive/resid0）， “点关闭后同H重试成功”自动化列未验（取消后重试已真机3/3；Do not claim failure-retry）。
- **报告/轻证据**：chona `startup-loading-focus-dpi-2026-12-24.md`+`tools\compat-loading\evidence\chona-r46\`；generic `startup-loading-multiengine-risk-2026-12-24.md`25.3KB（R46b更新Ship）；library `startup-loading-multiengine-2026-12-24.md`+`tools\compat-loading\evidence\library-r46\`（最终大小以落盘为准）。代码提交 **b2f961c7b2b8c92b0047bae6ac92bb0c16b24695**（1.87.61）；docs收尾另提交；H+镜像同步；Setup95,981,353B/zip105,329,419B；H prod`1.87.61+b2f961c7…`；H首次selftest1548/1548 PASS（h18761-selftest logs/selftest-20261224-054446.log）；全页UIA97/97 6/6；聚焦46/46；镜像删最旧56保留57–61五版；未push/Release/签名；无副本无额外备份；收尾无GTBox/WOLF/UTW/Game/Steam残留。
- **总未验**：NTRMAN Unity门控取消（仅成功轮真机；During gate Topmost/可见/可请点击由成功轮+chona Esc前台非Unity验证；Unity gate取消按钮未单独真机）、Godot加载窗口真实样本、异DPI多显示器真实、Ren'Py/VXAce取消/键盘/IME/覆盖层译文渲染、RegisterHotKey注册失败/多loading窗/错误态关闭后重试、真冷启动、其它引擎。多遍/冷启动继续；整体Objective未完成。


## 5. Round47补测补记（2026-12-24 06:15，无代码改动/H1.87.61）
- library报告`docs\evidence\startup-loading-edge-coverage-2026-12-24.md`14.5KB+轻证据`tools\compat-loading\evidence\library-r47\`27文件178KB：**A FailCloseRetry WOLF 6/6 PASS**（失败错误态真实点关闭104ms→同H重试成功host6610ms/关闭628ms残0；R46未验闭环）；**B Chona Unity门控取消+同H重试5/5 PASS**（前台给顶层Chona后全局Esc loaderGone289ms/自有进程gone663ms/host未上屏残0；同H重试成功host19682ms关闭617ms残0）；**C Godot Going Flat 7/7 PASS**（Godot4.4.1：loading1157ms→嵌入13415→等待20678→稳定22080→host24165ms/关闭655ms残0；加载期host不上屏无overlay）；**D R44显式附加RenPy/Unity未跑列未验**。H/镜像仍1.87.61 clean；未push/Release/签名。
