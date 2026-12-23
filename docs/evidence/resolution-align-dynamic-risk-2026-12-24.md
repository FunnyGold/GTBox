# Round50 需求①动态分辨率 —— 独立只读设计与diff审查（2026-12-24）

- 工作根 `H:\File\DeepSeek\GTBox` 初查 HEAD `849d0520`（1.87.63）；**最终已提交 `ccdb3070`（1.87.64 Round50，3文件+121/-1+版本号；审阅时临时 wpftmp 已由构建结束清掉，当前不存在）**。**只读审查，不改产品。**
- 对照：`NativeEmbedSession.Embed/InitialClient*/GameAspect/Resize/ApplyPlacement/RepositionNativeActualSize/ReapplyChrome/ForceRelayout`、R41/42对齐实现、R50纯helper/diff、已读外部 `tools\compat-resolution-align\evidence\chona-r50\selftest-r50-debug.log`。library正H1.87.63 baseline复现、之后H1.87.64验。

## 结论（Verdict）

**静态 Ship（修复后），无剩余 must-fix；有若干非阻断风险/实测项。**
审查中发现的 **1 个 must-fix（异宽高比自改分辨率时 GameAspect 未刷新）已立即报 lead+chona，chona 当前 diff 已用 `ResolveGameAspectAfterSelfResize` 修复并加纯自检**；其余设计/边界静态成立。最终fresh selftest/真机由chona/library补（见未验）。

## R50最终真机/证据复核（07:41，提交 ccdb3070）

- **chona Debug UTW 真实异比例自改 7/7 True**（已读 `tools\compat-resolution-align\evidence\chona-r50\UTW-r50-summary.json`/`UTW-r50-host.log`/`UTW-r50-uia-overlay-open.json`）：初始 client1520×825 → 外部脚本对嵌入子窗 `SetWindowPos` 到1024×768（4:3）→ 真实UIA点「对齐游戏分辨率」→ **host1040×806 / area1024×768 / game1024×768 inside+centered+samePx=True**；日志`[07:37:27] 检测到游戏自行改变分辨率：1520×825 → 1024×768（当前窗口1024×768，宿主上次摆放1264×686）→已刷新对齐目标` + `已对齐游戏分辨率：游戏1024×768→宿主1040×806 DIP，面板1024×768，实际1024×768px，1:1`；再点幂等仍1040×806/1024×768（已在1px内）；再代理1024×576（16:9）→日志`1024×768→1024×576` + 对齐 **host1040×614 / area1024×576 / game1024×576 inside+centered+samePx**；关闭摘要 `after={appAlive:true, residual:[], closeWaitMs:3174}`（host log记录对自有PID19608强制结束）。**实证刚修的异比例GameAspect生效**（16:9→4:3及4:3→16:9均1:1无黑边）。
- **chona Debug WOLF normal 2/2 True**（`WOLF-r50-summary.json`/host.log）：默认host1280×860/area1264×822/game960×540 → 点击对齐 **host976×578/area960×540/game960×540 inside+centered**；日志固定回退`请求800×600未被采纳…`照旧、`已对齐游戏分辨率：游戏960×540→宿主976×578…1:1`；没有误把固定WOLF当自改；关闭872ms/残0/appAliveTrue（summary checks=`wolf-default-align-host976x578-area-game960x540`/`close-clean`均True）。
- **library H1.87.63 baseline真实复现缺口**（已读 `docs\evidence\resolution-align-dynamic-library-2026-12-24.md`）：H1.87.63 normal UTW嵌入子窗实际client1264×686→代理SetWindowPos到1280×720（实际GetClientRect=1280×720）→点击对齐旧版仍按旧Initial1520×825→**host1536×863/area+game1520×825**（非目标1280×720），gapDetected=true，真实证明旧缓存缺口；测后关闭gameGone3665/hostGone3665ms、appAliveTrue、residual[]无孤儿；library H1.87.64修复验收待其报告追加。
- **证据口径/未验**：chona UTW/WOLF真实窗口动作是外部代理SetWindowPos改变嵌入子窗外部尺寸，不是游戏内菜单/F4实际切分辨率与内部帧缓冲重建；它验证了本功能核心“窗口/客户区自改后目标刷新/异比例GameAspect/对齐/fixed不误判”，但游戏自身切换后渲染内容是否按新尺寸重建、全屏/窗口切换瞬态、ReShade/高DPI unaware/outer-only、dragging/ForceRelayout/FitTimer逐项仍待library/后续真机。selftest current 1554/1554 PASS（含4动态断言：3判定/目标/不误判+aspect）；产品冻结ccdb3070；wpftmp已清。**最终：Ship，无剩余must-fix。**

## 审查发现并已修复的 must-fix：动态自改分辨率只刷新 Initial/_last，不刷新 `GameAspect`

- **场景**：游戏自16:9切到异比例（4:3/16:10/21:9，如1024×768/1280×1024）→ `RefreshGameResolutionIfSelfResized` 成功把 `InitialClient*` 刷成新client、`_last*=新outer`，Resize开头先Refresh后继续；但旧 `Resize` 仍用嵌入时的旧 `GameAspect` 作为 `lockedAspect` 做 `FitAspect`（默认 `EmbedAspect="fit"`，stretch=false）→ 新4:3窗被塞进旧16:9框（上下/左右黑边/比例错）。随后点「对齐游戏分辨率」：此时 planned=上次Resize后的outer≈actual→Refresh不再更新（Initial仍是新4:3），HostArea按1024×768，但 `ResizeSessionToHost` 又用旧16:9 Fit到1024×768→实际游戏窗1024×576居中黑边，而Align日志却写1:1/1024×768。反方向16:9恢复4:3同理。同比例16:9→1920×1080不会暴露，故原始WOLF/UTW常规测试可能漏。
- **修复（当前diff已落盘并复核）**：新增纯函数 `ResolveGameAspectAfterSelfResize(currentAspect, plannedW,H, currentOuterW,H, currentClientW,H, tolerance=4)`：仅当 `IsValidGameClientSize(currentClient)` 且 `ShouldTreatAsGameSelfResize(plannedOuter, currentOuter)` 时返回 `currentClientW/H`，否则保留 currentAspect；`RefreshGameResolutionIfSelfResized` 在确认selfResized后 `GameAspect = ResolveGameAspectAfterSelfResize(GameAspect, plannedW, plannedH, aw, ah, target.width, target.height, …)`。`target.width/height` 在selfResized时=当前client，故新aspect正确；同比例自改也归一为实际比例（无害；Kirikiri `_keepNativeClientSize` 特例分支优先于lockedAspect，不破坏）。SelfTest+1条：16:9→4:3(1024×768) →4/3=1.333；同16:9(1024×576)保持1.778；client32无效保持；host-sized(planned=outer同、client略小)保持。
- **验证时点（fresh已到）**：外部 `chona-r50\selftest-r50-debug.log` **mtime 07:33:51，1554/1554 PASS**，已含4条动态断言（含aspect：43=1.333、same=1.778、invalid=1.778、host=1.778）；当前最终diff `NativeEmbedSession+79/Host+4/SelfTest+39`（3文件+121/-1）；wpftmp已清。

## 已确认通过（当前最终diff）

- **纯判定 `ShouldTreatAsGameSelfResize`**（NativeEmbedSession约782）：planned/current≤0或tolerance<0→false；`|currentOuter-planned|>tolerance` 才true；严格>4（±1/±4不触发）；测试涵盖1264×711 vs960×540/800×600、planned960×540 vs1280×720、1265/712与1260/707不触发、0planned/0current不触发。**比较的是outer外框而非client**：host缩放后请求尺寸将被WindowManager设为planned outer；即使游戏client因边框/非客户区小几px，planned outer≈current outer不触发→不会把host适配尺寸误当原生。WOLF等固定窗口由 `ApplyPlacement` fallback `RepositionNativeActualSize` 同步 `_lastWidth=aw/_lastHeight=ah` 为真实outer，下一次Refresh planned=current→不误判；Resize先Refresh时planned仍上次actual、current仍actual→false，然后ApplyPlacement再fallback更新last→不误。显式/正常follow、WOLF固定、UTW（当前windowed正常resize）静态不回归。
- **`ResolveGameResolutionTarget`**：仅 validClient（[64,7680]×[64,4320]）且selfResized→currentClient；否则返回oldInitial；纯测试1280×720/1024×576更新、32×32/8000×5000/计划无效保持；`IsValidGameClientSize`边界63/64与7680/7681/4320/4321测试。`Refresh`实现同一 `IsValidGameClientSize(cw,ch) && ShouldTreat(...)` 前置，再Resolve（重复检查一致）；异常catch返回old不变；日志仅target变化时写一条（old→new、当前outer、上次planned）；无敏感。
- **`RefreshGameResolutionIfSelfResized`副作用**：selfResized有效时更新 `InitialClientW/H`、`GameAspect`（修复后）、`_nativeSizeOnly=false`、`_lastWidth/Height=aw/ah`（当前真实outer）；不修改位置 `_lastX/Y`；未嵌入/窗口无效返回old；无重新启动/Prep/写回；幂等。
- **刷新调用点/顺序**：
  - `Resize` 开头先Refresh（当前diff :约1351）再计算box；避免先被Resize改回旧尺寸后丢失自改证据；随后Resize照旧按HostArea/新GameAspect计算并把 `_last`=box，`ApplyPlacement`/fallback照旧。
  - `ReapplyChrome` 开头Refresh（当前diff :约1319）再重置style/ApplyPlacement(`_last`)；FitTimer实际顺序是ResizeSessionToHost→ReapplyChrome，通常Resize已刷新并重设_last为box，Reapply再Refresh planned/current≈box不误；若独立Reapply且游戏自改，会按新outer应用并剥边框，不会丢Initial。
  - `ForceRelayout` 开头Refresh，再 `_nativeSizeOnly`分支或取target `_last` 重排；避免自改后仍用旧_last；重排中仅减2px（≤4容差）不会被当自改。
  - `NativeHostWindow.AlignHostToGameResolutionAsync` 开头 `resolutionTarget=s.RefreshGameResolutionIfSelfResized()` 取新gameW/H；随后原有invalid fallback/GetGameClientSize、layout、Resize流程照旧；`ResizeSessionToHost` 中session.Resize再次Refresh时planned已是新outer/actual同值→不自改，使用已刷新的Initial/GameAspect与新host面板→4:3/16:9等可1:1填满。日志仍写new尺寸/1:1。
- **不误判边界（静态）**：组件的 `_lastWidth/_lastHeight` 是上次自身请求box（outer）或fallback实际outer；host窗口拖动不改游戏outer；host SizeChanged/FitTimer调用Resize时，before Refresh比较last actual vs current actual（自身前次摆放）→false，再移动game设新last；普通host resize planned随每次更新，不会把自身造成的current≠旧panel当自改（除非游戏异步拒绝/限制，此时fallback逻辑或确实游戏自选尺寸）。`ApplyRelayoutStep`/`ForceRelayout`中间只±2px≤4；无效/瞬态过小过大client不更新；WI/捕获/外层异常安全。WOLF `_nativeSizeOnly` fallback `_last=actual`，Refresh不重置（planned=current→false）；UTW正常resize不改变语义；follow模式仍按HostArea适配（Initial仅用于对齐/后续目标）。

## 非阻断风险/建议实测（不要求 chona 立即改）

1. **DPI>100%/DPI-unaware外框 vs planned**：动态比较的是outer，`Resize`对DPI-unaware且`EmbedFixDpiScaling`时传逻辑尺寸（`DpiAwareSize`除dpi），`GetWindowRect`/MoveWindow在GTBox DPI-aware调用与目标进程虚拟化的坐标关系在125%/150%可能不是1:1；4px容差是否足够未真机。若outer因DPI虚拟化与planned差>4且client有效→可能误更新Initial/重置native fallback。WOLF `_nativeSizeOnly`高DPI本身也是既有未验边界。**library H1.87.64宜至少补一个高DPI或明确列未验**；纯自检无法覆盖真实DPΙ窗口。
2. **ReShade/边框/标题栏恢复导致 outer 变化>:4而client未变**：`Refresh`会判selfResized，target=currentClient（若=oldInitial不改变target），但会重置 `_nativeSizeOnly=false` 并把 `_last`=带边框outer；若独立ReapplyChrome前调用（FitTimer通常先Resize覆盖_last，风险低），可能下一次摆放把边框宽度算入client（例如+16×39）。建议library若方便用带ReShade/边框恢复样本观察；否则静态风险提示。
3. **快速host resize/游戏异步settle的瞬态**：planned在MoveWindow前更新；若游戏异步短暂报告另一有效尺寸，下一次Resize Refresh可能把瞬态当自改刷新Initial；无debounce/二次确认。游戏若场景过渡/全屏切换中出现有效瞬态尺寸，也可能暂时覆盖目标（最终稳定后再刷新回来）。建议实测快速拖拽host、游戏内连续切分辨率/来回切、全屏/窗口切换；若发现短暂错位再考虑“连续两次观测/延迟确认”。
4. **自改后不会自动重排host/自动对齐**：Refresh仅刷新目标；游戏自改当前窗口后Host窗口/游戏窗不会立刻变HostArea，follow模式由下一次Resize/Align按panel适配；match模式也无新触发器自动把host改为新分辨率（需下次Align/TryRecover/启动）。若用户需求包括“游戏改分辨率→host自动跟随新1:1”，本轮代码只解决目标刷新，需后续补触发/防抖；按lead描述“刷新Initial/目标客户区；Resize先刷新”视为范围内。
5. **只改内部渲染分辨率、窗口/client尺寸不变**：动态检测无法识别（outer==planned），Initial留在旧值；本功能边界应在报告注明；需要host按内部渲染分辨率对齐时无可靠Win32信号。
6. **`GameAspect`刷新对Kirikiri TTVPWindowForm特殊路径**：`_keepNativeClientSize`分支优先不受lockedAspect影响；若Kirikiri窗口真的self-resize，`_nativeClientWidth/Height`仍是嵌入原生，Refresh只改Initial/GameAspect/_last；属既有特例，未真机。
7. **验证边界**：fresh selftest **1554/1554 PASS**（07:33:51，4条动态断言含aspect）已确认；测试只纯函数，未覆盖Refresh真实GetWindowRect/DPI/border/self-resize序；需library baseline H1.87.63复现自改分辨率失败→H1.87.64同场景验证（建议：WOLF固定不误判/UTW同比例切分辨率→点对齐1:1、4:3或16:10样本异比例验证GameAspect、follow默认host缩放不误刷新Initial、快速拖拽/Reapply/ForceRelayout不刷坏Initial）。`GTBox.App_*_wpftmp.csproj`已清。

## 未验/边界

- 本审查只读静态+已有selftest片段；未编译/运行；当前diff可能继续更新（fresh selftest/日志）。library H1.87.63 baseline/H1.87.64修复真实自改分辨率证据未到，最终须以真机行为为准。
- 动态检测以outer外框与上次自身摆放比较；前提是WindowManager立即更新outer且游戏自改后不立即又还原；游戏异步自改/中间尺寸、DPI虚拟化、多显示器/边框特殊工具为上述风险；无窗口尺寸变化的渲染分辨率变更不在范围。

## 关键行号（当前工作树）
- `NativeEmbedSession.cs`：`IsValidGameClientSize`/`ShouldTreatAsGameSelfResize`/`ResolveGameResolutionTarget` :约778-802；`ResolveGameAspectAfterSelfResize` :805-813；`RefreshGameResolutionIfSelfResized` :820-851（GameAspect :842）；`ReapplyChrome` Refresh :约1320；`Resize` Refresh :约1351；`ForceRelayout` Refresh :约1415；既有 ApplyPlacement/fallback :814-830（offset原file line可能因新增右移79）、`RepositionNativeActualSize` :约865。
- `NativeHostWindow.xaml.cs`：Align :562起 `RefreshGameResolutionIfSelfResized` :约564→gameW/H。
- `SelfTest.EmbedDisplay.cs`：Round50 4条（3初始+aspect） :约469-510；`tools\compat-resolution-align\evidence\chona-r50\selftest-r50-debug.log`（07:33:51 **1554/1554 PASS**含aspect）。
- 本轮只写本报告；未改产品/脚本/配置，未联网/未运行真实游戏。
