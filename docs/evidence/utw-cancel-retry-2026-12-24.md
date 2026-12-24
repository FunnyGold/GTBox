# Round70 发布版 H1.87.67 UTW 加载窗早期真实取消→同一 H 再次「注入运行」重试成功：取消723ms清自有树/host未上屏；重试 loading1138ms首见→16.4s host上屏/loading关闭→overlay含结束游戏+对齐→正常关闭3.075s残0

## 0. 结论（PASS 5/5；同H实例不重启完成取消+重试；无产品bug；现GTBox=0/UTW=0/Game=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW原exe；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；复用R46成熟runner `-Mode Cancel -Engine UTW -CancelTiming early -CancelVia button -Retry -StartupTimeoutMs 90000 -Round 70`，隔离GTBox data/home/APPDATA/HOME/TEMP audit；只清理本次自有H/UTW树。
- **单次H实例（PID21212 main0xF6089A）完整经历取消→重试→关闭，未重启H**（13:11:00–13:11:45）：
  - **取消阶段**：真实点`注入运行` clicked=True；加载窗首次可见 t+**1305ms**，title`GTBox · 启动加载` rect720,416,480×248，stage **`启动游戏并等待主窗口…`**，progress **30**，cancel按钮`取消启动` aid`LoadingCancelButton` typeButton enabledTrue；gamePids=[23656]刚起；**真实UIA按钮取消**（非Esc）`cancelAction=uia-button:正在取消…|aid=LoadingCancelButton`（触发ms=1305同最早stage/progress；点击后按钮文本变为正在取消…）。
    - 取消后：**loaderGoneMs=723ms、gameGoneMs=723ms、mainForegroundMs=723ms；loaderStillVisible=False；residualGamePids=[]（本次UTW自启树清0）；hostOnScreenEver=False、hostOnScreenDuringLoading=False、finalHostOnScreen=False；overlayVisible=False；mainAlive=True、mainForeground=True**。
  - **同H重试阶段**：取消并确认H回主窗后，再次真实点`注入运行`（R46 -Retry，同H PID21212），重新自启UTW：
    - loading再次首见 **loaderMs=1138ms**；阶段：`1138ms 启动游戏并等待主窗口…@30 → 4201ms 嵌入游戏窗口…@65 → 11251ms 等待游戏启动就绪…@80 → 14684ms 等待游戏画面稳定…@81`（UTW真实较慢，脚本耐心等，不提前FAIL）；**host首次上屏/loading关闭 t+16425ms（diff0ms）；timedOut=False**；加载期`hostOnScreenDuringLoading=False`；
    - host窗口 **0x120036C** title **`GTBox · UTW Kuros Room 0.5.2 (Unreal Shipping)`** rect320,110,1280×860；
    - **overlay names含`结束游戏`、`对齐游戏分辨率`、`重新嵌入`、`截图`、`结束游戏`、`关闭宿主`等**，engineLabel=`原生嵌入 · 自定义/未识别引擎（通用文本）`；`hasEnd=True`、`alignOK=True`；
    - 真实点对齐：aligned=`[192,109,1536×863]`，area=`[200,139,1520×825]`，game=`[200,139,1520×825]`（gameClient1520×825），gamePid8532，inside=True/centered=True/samePx=True；clicked=True；
    - **正常关闭host**：closeSent=True → **gameGoneMs=3075、hostGoneMs=3075、mainForegroundMs=3075；appAlive=True（H回主窗）；residualPids=[]**；R46 cleanup ownGtbox=[]/ownGame=[]；当前GTBox=0/UTW=0/Game=0。
  - **5项checks全True**：
    - `cancel-triggered-at-requested-stage` (timing=early triggerMs=1305 stage=启动游戏并等待主窗口… progress30 gamePids=[23656] method=uia-button:正在取消…|aid=LoadingCancelButton)
    - `cancel-no-nativehost-on-screen-during-loading` (hostOnScreenEver=False hostOnScreenDuringLoading=False)
    - `cancel-closes-loading-own-game-no-residual-main-alive-foreground` (loaderGoneMs=723 gameGoneMs=723 loaderStill=False residual=[] mainAlive=True mainFg=True hostVisible=False overlayVisible=False)
    - `retry-after-cancel-succeeds-loading-host-visible` (loaderMs=1138 hostFirstMs=16425 loadingClosedMs=16425 timedOut=False)
    - `retry-host-overlay-align-close-normal-resid0` (hasEnd=True alignOK=True close=3075/3075/3075 residual=0)
- **判读**：UTW加载窗早期真实取消干净（只清本次自启UTW树、host未上屏/无overlay、H回主窗alive）；同一H无需重启即可再次真实点注入运行，重试成功恢复到host上屏/overlay含结束游戏+对齐、正常对齐/关闭返主窗残0。**PASS，无产品bug。**

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW `...\UTW_Gothic-Win64-Shipping.exe`；H normal自启UTW（点注入运行）；R46内置隔离data/home+APPDATA/HOME/TEMP audit；无副本/未改游戏/存档；只清自有H/UTW |
| 脚本/runner | 复用既有`r46-multiengine\run-multiengine-r46.ps1 -HostExe <安装H> -Mode Cancel -Engine UTW -Round 70 -CancelTiming early -CancelVia button -Retry -StartupTimeoutMs 90000 -OutRoot r70...`（R46原生-Retry即同H取消后重试；未改产品/未新建脚本；repo已有R46副本`tools\compat-loading\r68-run-multiengine-cancel.ps1`） |
| 轻证据（repo，9文件/49,214B，无PNG/work） | `tools\compat-loading\evidence\library-r70\Cancel-UTW-early-r70\`：summary.json、events.log、overlay-Cancel-UTW-early-r70-retry.json、state-Cancel-UTW-early-r70-retry-aligned.json、uia-host-aligned.json、uia-overlay-before-...-align/overlay-attempt0/open-attempt0.json（共8）；根`run-r70-console.txt`；PNG（S-desktop-loading-...）仅外部audit保留 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r70-utw-cancel-retry\`（runner/console/evidence含PNG/work隔离data/home；当前无进程） |

## 2. 未验/限制（如实）

- 本轮仅1轮取消→同H重试（未多次重试/未测重复取消后再次重试）；UTW重试本次从点注入到host上屏/loading关闭16425ms（样本/缓存热启动条件，非冷启动；R46 `StartupTimeoutMs=90000`未超时）；未测极慢>90s/冷启动。
- 取消用真实UIA按钮（点击后按钮名`正在取消…`，非Esc）；R46 cancel summary字段未单列overlayVisible，但console/check明确`overlayVisible=False`；H `Responding`未单列为JSON字段（mainAliveTrue/mainForegroundTrue在取消后、重试正常完成host/overlay/对齐/正常关闭appAliveTrue；不冒充单独Responding探针）；未有人工逐像素目视。
- 重试对齐后host1536×863/panel+game1520×825为本次UTW重试后默认游戏client；inside/centered/samePx True/alignOK True；未与之前R65 UTW2304×1296混同（R65专门超大边界另文）；无产品异常/无自有残留/当前0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-retry-2026-12-24.md`；外部audit同副本`...\r70-utw-cancel-retry\utw-cancel-retry-2026-12-24.md` |
| 轻证据（repo，9文件/49,214B） | `tools\compat-loading\evidence\library-r70\Cancel-UTW-early-r70\`+根`run-r70-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r70-utw-cancel-retry\` |
| 相关前序 | `docs\evidence\utw-loading-cancel-2026-12-24.md`（R68早期取消）；`docs\evidence\utw-cancel-no-collateral-2026-12-24.md`（R69不误杀Electron）；`docs\evidence\resolution-align-oversized-2026-12-24.md`（R65 UTW超大）；`docs\evidence\electron-adopt-cancel-retry-2026-12-24.md`（R67 Electron取消重试） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
