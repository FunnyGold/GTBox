# Round47 边界补测：H1.87.61 失败关闭→同H重试、Chona门控全局Esc取消→重试、Godot正常加载

## 0. 结论（A/B/C三项全部PASS；未发现产品P0/P1）

- 被测 **H1.87.61**：FileVersion **1.87.61.0**，ProductVersion **1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695**，mtime 2026-12-24 05:40:32，SHA256 `E671D70953614E8428266B060E5C98411FC175419B98AE5FF7DDAB0C286597EA`。真实安装H、真实exe直接运行，独立data/home，无副本/无备份/未改存档/未碰真实库/未启动Steam；不改产品/源码/不提交。
- **A（最优先）WOLF失败→加载窗错误态真实点击「关闭」→同一H重试注入成功：completed 6/6 checks PASS**。不再使用旧长FailRetry块：独立短脚本每步硬超时，真实RealClick错误态关闭按钮，全过程无卡死。
  - H PID8544；加载窗首见ms1620；仅终止本次自启Game PID20060（ms5377，stage `嵌入游戏窗口…`@65，hostOnScreenBefore=False）；+958ms进入错误态，阶段/正文：`启动失败：游戏在启动完成前退出。` / `关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`；按钮`关闭`/Aid `LoadingCancelButton`/rect1086,616,96×32。
  - **真实RealClick按钮中心**→**loadingGoneMs=104ms**、loadingStill=False、**hostOnScreenEver=False**、自有Game residual=0、**同一H PID8544 mainAlive=True/mainForeground=True**（H未退出）。
  - 同一H不退出再点`注入运行`→新加载窗first loading ms1559→ms4470嵌入游戏窗口→ms5191等待游戏启动就绪→ms6018等待游戏画面稳定→**host首上屏/loading关闭ms6610**，`hostDuringLoading=False`；overlay含结束游戏；对齐1:1 host472,251,976×578/area480,281,960×540/game960×540，gamePid3524；关闭宿主**gameGone973/hostGone628/mainFg628ms**、appAliveTrue、residual0；测后自有GTBox/Game均0。
  - **R46未验的失败错误态关闭+同H重试已由本次短脚本完整闭环验证通过**（原长FailRetry卡顿已绕过，非产品问题）。
- **B NTRMAN Chona门控期间全局Esc取消→同H重试成功：completed 5/5 checks PASS**。
  - H PID12048；loading首见ms2018 `GTBox · 启动加载` rect720,416 stage`启动游戏并等待主窗口…`@30，`loadingIsForeground=True`，取消按钮`取消启动|enabled=True`；自启Chona相关进程出现后，真实把前台切给**顶层Chona `UnityWndClass` 窗口**：title=`Chona` hwnd`0x4109D8`，**fgOk=True / fgBeforeEsc=0x4109D8 / loadingIsForegroundBeforeEsc=False**（此时加载窗非前台，仍由H1.87.61 Topmost+全局Esc热键保护）。
  - 在非loading前台下**真实SendKeys发送Esc（全局热键）**：**loaderGoneMs=289ms / 自有Chona相关进程goneMs=663ms / mainForegroundMs=663ms**；loadingStill=False、**hostOnScreenEver=False**、residualPids=[]、mainAlive=True、mainForeground=True；只清本次H自启的Chona相关自有进程，未触碰其它进程。
  - **同一H PID12048未退出再点注入**→loadingFirst ms1649→2702启动@30→17057嵌入@65→17639等待启动就绪@80→19135等待画面稳定@80→**host首上屏19682ms/loading关闭，hostDuringLoading=False**；overlay含结束游戏；默认follow host320,110,1280×860/area328,140,1264×822/game328,195,1264×711（client1264×711）inside=True centered=True，gamePid21248（自有同PID）；关闭**gameGone617/hostGone617/mainFg617ms**、appAliveTrue、residualChonaRelatedPids=[]；cleanup own全空。
  - 说明：B首轮因显示宿主瞬间采样重叠将`hostDuringLoading`记True（当轮显示宿主@19780→hostFirst19783，之后实际成功overlay/关闭残0）；调整该瞬时判定并重跑同流程，B最终证据全部5/5 PASS且`hostDuringLoading=False`（clean）；产品无异常，首轮不另计失败。
- **C Godot暖样本正常加载成功：Going Flat，completed 7/7 checks PASS（H1.87.61）**。
  - 真实H库条目`Going Flat`（EngineId godot，warm，既有Godot i18n/visual覆盖已证；真实exe `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`直接运行，无副本/无安全副本改写；自有Game PID19052）。
  - first loading ms1157，`GTBox · 启动加载`rect720,416，stage`启动游戏并等待主窗口…`@30，`loadingIsForeground=True`（fgHwnd0x22089A），取消`取消启动|enabled=True`；加载期`hostOnScreenDuringLoading=False`、firstLoading.hostWindow不存在/不在屏、overlay不提前出现。
  - 阶段：1157ms启动并等待主窗口@30→13415ms嵌入游戏窗口@65→20678ms等待游戏启动就绪@80→22080ms等待游戏画面稳定@80→**host上屏/loadingClosed 24165ms**（`logTimeoutHit=False`，无超时降级）。
  - host`GTBox · Going Flat`rect320,110,1280×860；overlay显示`原生嵌入 · Godot`，names含结束游戏/对齐等；默认follow host1280×860/area1264×822/game1264×711 inside=True centered=True，gamePid19052（自有同PID）；关闭**gameGone655/hostGone655/mainFg655ms**、appAliveTrue、residual0；cleanup own/other全空；最终GTBox=0/GoingFlat=0。
- **D可选RenPy显式附加R44跨引擎**：本轮未补测，如实列未验（A/B/C优先完成；不把未测当通过）。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.61.0 / prod1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695 / SHA `E671D70953614E8428266B060E5C98411FC175419B98AE5FF7DDAB0C286597EA`；各summary.hMeta记录 |
| 真实样本 | WOLF `Game.exe`（A）；Chona `E:\Other\Game\合集\NTRMAN合集\Chona\Chona.exe`（B，独立data的真实H库条目Id0e2d6e63…）；Godot `Going Flat`（C，独立data真实H库条目Id2666dcdd…）；无副本/无备份/未改存档/无Steam |
| 隔离 | 每轮fresh外部`r47-edge-coverage\work\<tag>\{data,home}`；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；library单条真实条目（Chona/Going Flat）或WOLF generic；真实H点`注入运行`；work轮末清；最终GTBox/Game/Chona/GoingFlat=0 |
| 短脚本 | 外部`r47-edge-coverage\r47-common.ps1`、`run-r47-a.ps1`（失败→错误态→RealClick关闭→同H重试，硬超时Error15s/Retry35s）、`run-r47-b.ps1`（Chona门控→切前台Chona→全局Esc→同H重试，Cancel10s/Retry65s）；另Godot复用`r46-multiengine\run-multiengine-r46.ps1 -Mode Success -Engine GODOT`。repo副本`tools\compat-loading\r47-common.ps1/run-r47-a.ps1/run-r47-b.ps1`（外部依赖`r42-follow-persist\v2-helpers.ps1`）；直接物理RealClick/SendKeys/可见顶层rect与UIA，不依赖旧长FailRetry块 |
| 轻证据（repo） | `tools\compat-loading\evidence\library-r47\`（**27文件/178,109B，无PNG**）：`R47A-FailCloseRetry-WOLF\summary.json`+events+state-retry-aligned+uia等；`R47B-Chona-Gate-EscCancel-Retry\summary.json`+events+state-retry-default+uia等；`R47C-Godot-GoingFlat\summary.json`+events+hostlog+state-default+overlay等；根`run-r47-a-console.txt`、`run-r47-b-console.txt`、`run-r47-c-godot-console.txt`；外部audit保留加载/错误态/门控切前台前后/重试/就绪所有PNG。 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r47-edge-coverage\`（脚本/证据/console，PNG外部）；Godot完整外部证据在`...\r46-multiengine\evidence\Success-GODOT-r1`并已拷贝轻量summary到library-r47/R47C-Godot-GoingFlat |

## 2. A 各步骤关键数字（H1.87.61，WOLF）

| 阶段 | 结果 |
|---|---|
| 启动注入→loading首见 | clicked=True；first loading **1620ms**；加载窗可见含取消按钮/进度；hostOnScreenBefore=False |
| 杀本次自启Game | Game PID **20060**；killAt **5377ms**；stage `嵌入游戏窗口…`@65；仅Stop-Process该自启PID，不杀H/其它 |
| 错误态 | errorAt **+958ms**；stage/TEXT `启动失败：游戏在启动完成前退出。`；说明`关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`；按钮 **`关闭` / Aid `LoadingCancelButton`** rect1086,616,96×32；错误态截图`S-loading-error-state.png`/桌面截图外部audit |
| 真实点关闭 | `WinProbe.RealClick`中心(1134,632)；**loadingGoneMs=104ms**；loadingStill=False；hostOnScreenEver=False；自有Game residual=0；**mainAlive=True、mainForeground=True、appPid8544仍在** |
| 同H重试 | 同H PID8544不退出；点注入clicked=True；新loadingFirst **1559ms**；stage 4470嵌入@65→5191等待就绪@80→6018等待稳定@80；**hostFirst/loadingClosed 6610ms**；hostDuringLoading=False |
| 重试成功校验 | overlay names含`结束游戏`；对齐1:1 host472,251,**976×578** / area480,281,**960×540** / game960×540，inside/centered/samePx True，gamePid3524 |
| 关闭宿主 | WM_CLOSE sent=True；**gameGone973 / hostGone628 / mainFg628ms**；appAliveTrue；residualOwnGame=[]；cleanup gtboxPids=[]/gamePids=[] |

## 3. B 各步骤关键数字（H1.87.61，Chona NTRMAN Unity门控）

| 阶段 | 结果 |
|---|---|
| 启动注入→loading | H PID12048；loadingFirst **2018ms** `GTBox · 启动加载`rect720,416 stage`启动游戏并等待主窗口…`@30；`loadingIsForeground=True`；取消`取消启动|enabled=True`；Chona相关进程已出现（self-owned） |
| 门控时给非loading前台 | triggerAt **3194ms** stage`启动游戏并等待主窗口…`；目标顶层Chona窗口 `title=Chona / cls=UnityWndClass / hwnd=0x4109D8`；`fgOk=True`；`fgBeforeEsc=0x4109D8`；**loadingIsForegroundBeforeEsc=False**；Chona窗口仍可见为前台游戏 |
| 真实全局Esc | SendKeys `{ESC}`到当前前台(Chona)；**loaderGoneMs=289** / **Chona相关自有进程goneMs=663** / **mainForegroundMs=663ms**；loadingStill=False；**hostOnScreenEver=False**；residualChonaRelatedPids=[]；mainAlive=True；mainForeground=True |
| 同H重试Chona | H PID12048未退出；再点注入clicked=True；loadingFirst **1649ms**；stages 2702启动@30→17057嵌入@65→17639等待启动就绪@80→19135等待画面稳定@80；**host首上屏19682ms/loadingClosed；hostDuringLoading=False** |
| 重试成功校验 | overlay含结束游戏；默认follow host320,110,1280×860 / area328,140,1264×822 / game328,195,1264×711（client1264×711），inside=True/centered=True；gamePid21248（自有同PID）；未点对齐/未改设置 |
| 关闭宿主 | WM_CLOSE sent=True；**gameGone617 / hostGone617 / mainFg617ms**；appAliveTrue；residualChonaRelatedPids=[]；cleanup gtboxPids=[]/chonaRelatedPids=[] |

- 重点验证：门控加载期间加载窗自身先为前台，随后真实切到**顶层Chona Unity门控窗口**（loading已非前台）再发送Esc，H1.87.61全局Esc热键仍成功取消；loading关闭、host全程未上屏、只清本次自启Chona相关进程、主窗回前台且同H重试Chona成功。未单独预启动无关第三方游戏作对照（如实：本轮未设无关预启动对照；只验证本次H自启Chona相关自有进程清除且无其它残留；R45早期UTW无关对照已另外通过）。

## 4. C 各步骤关键数字（H1.87.61，Godot `Going Flat`）

| 阶段 | 结果 |
|---|---|
| H/样本 | H1.87.61；真实H库条目Going Flat（godot，warm）；真实exe直接运行无副本；自有Game PID19052 |
| loading | first **1157ms** `GTBox · 启动加载`rect720,416 stage`启动游戏并等待主窗口…`@30，`loadingIsForeground=True`，fgHwnd0x22089A，取消`取消启动|enabled=True`；加载期hostOnScreenDuringLoading=False/无可视host/overlay不提前 |
| 阶段 | 1157启动并等待主窗口@30→13415嵌入游戏窗口@65→20678等待游戏启动就绪@80→22080等待游戏画面稳定@80→**host首上屏/loadingClosed 24165ms**；logTimeoutHit=False（无超时降级） |
| 就绪后 | host`GTBox · Going Flat`rect320,110,1280×860；overlay显示`原生嵌入 · Godot`，含结束游戏/对齐等；默认follow host1280×860/area1264×822/game1264×711 inside=True centered=True gamePid19052；未点对齐/未改设置 |
| 关闭 | **gameGone655 / hostGone655 / mainFg655ms**；appAliveTrue；residual=[]；cleanup own/other全空 |

## 5. 未验/限制（如实）

- D可选RenPy显式附加R44跨引擎1轮未跑（未验）；A/B/C均各1轮warm成功（B重试同H共2次注入；A失败+重试同H共2次注入）；未做真实cold启动；B未预启动无关第三方进程对照（只验证自有Chona相关清理，见§3）；门控期间仅全局Esc取消，未另做鼠标按钮取消Chona；Godot仅Going Flat，未测Godot安全副本/其它Godot样本/翻译生效/正文；A错误态点关闭用物理RealClick（UIA取得关闭按钮/Aid、坐标点击），未用InvokePattern；A/B/C使用真实H主窗UIA注入/可见窗口/进程/日志；无人工逐像素目视，外部audit保留桌面/加载/错误态/重试/就绪截图；未改产品/源码/真实库/存档。
- 脚本问题如实：R46旧长FailRetry挂起因交互块误放/清理问题，本轮新短脚本A完全避开并6/6 PASS；B首轮仅采样重叠瞬时flag已调整重跑clean 5/5，均非产品异常；当前最终GTBox=0/Game=0/UTW=0/Chona=0/GoingFlat=0。

## 6. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\startup-loading-edge-coverage-2026-12-24.md`；外部audit同副本`...\r47-edge-coverage\startup-loading-edge-coverage-2026-12-24.md` |
| 轻证据（repo，27文件/178,109B） | `tools\compat-loading\evidence\library-r47\`：`R47A-FailCloseRetry-WOLF\`、`R47B-Chona-Gate-EscCancel-Retry\`、`R47C-Godot-GoingFlat\`（summary/events/state/hostlog/uia等）；根`run-r47-a-console.txt`、`run-r47-b-console.txt`、`run-r47-c-godot-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r47-edge-coverage\`（含A/B桌面/加载/错误态/切前台截图；C外部完整图在`...\r46-multiengine\evidence\Success-GODOT-r1`） |
| 脚本（repo副本） | `tools\compat-loading\r47-common.ps1`、`run-r47-a.ps1`、`run-r47-b.ps1`（外部同版；依赖外部`r42-follow-persist\v2-helpers.ps1`）；C复用`tools\compat-loading\run-multiengine-r46.ps1 -Mode Success -Engine GODOT` |
| 相关报告 | `docs\evidence\startup-loading-multiengine-2026-12-24.md`（R46 H1.87.60三引擎/H1.87.61回归/Chona r2/FailRetry未验）；`docs\evidence\startup-loading-h18760-2026-12-24.md`（R45 WOLF/UTW）；`docs\evidence\startup-loading-focus-dpi-2026-12-24.md`（chona任务225） |
| H版本 | FileVersion1.87.61.0；ProductVersion1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695；SHA256E671D70953614E8428266B060E5C98411FC175419B98AE5FF7DDAB0C286597EA |
