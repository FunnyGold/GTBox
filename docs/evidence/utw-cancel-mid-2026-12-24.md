# Round72 发布版 H1.87.67 UTW 加载中段真实取消：实际 stage=`嵌入游戏窗口…` progress=65 @7991ms 真实点`取消启动`→loading 4309ms消失/UTW树5534ms清0、host从未上屏/overlayFalse、H回主窗alive前景、残0

## 0. 结论（PASS 3/3，有效中段轮实际 stage=嵌入游戏窗口…@65，不是 early@30；无产品bug；现GTBox=0/UTW=0/Game=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW `UTW_Gothic-Win64-Shipping.exe`；不改源码/不提交/不publish/不Release；无副本/无备份/未改游戏/存档/无Steam；隔离GTBox data/home+APPDATA/HOME/TEMP audit；只清自有H/UTW。
- **触发实现（复用R46小改轮询条件）**：复制R46 runner到`r72-utw-cancel-mid\run-r72-cancel-mid.ps1`，把`CancelTiming=mid`仅当实际stage label含`嵌入游戏窗口`或`等待.*就绪/稳定`才触发（刻意排除“启动游戏/等待主窗口”，不用早期progress30；最终有效轮要求真实嵌入label，未靠仅progress或宽泛正则冒充mid）。
- **有效中段轮（13:19:42–13:20:09）**：
  - H PID**14980** main`0x330CB0`；真实点注入运行 clicked=True timing=mid。
  - **加载窗首见 t+1474ms**：title`GTBox · 启动加载` rect720,416,480×248，stage **`启动游戏并等待主窗口…`**，progress **30**，cancel按钮`取消启动` aid`LoadingCancelButton` enabledTrue；gamePids=[24104]；stages记录 `{ms1474,启动游戏并等待主窗口…,@30}`。
  - 继续等待中段：**触发取消 ms=7991**（距加载窗首见约6.5s；不是最早早期），**实际stage=`嵌入游戏窗口…`，progress=65**，gamePids=[24104]，cancel按钮`取消启动` `LoadingCancelButton` enabledTrue；`cancelAction=uia-button:取消启动|aid=LoadingCancelButton`（真实UIA按钮，非Esc）；stages=`{min1474,启动游戏并等待主窗口…,@30} → {ms7991,嵌入游戏窗口…,@65}`。**确为加载中段/嵌入阶段，不是@30早期。**
  - **取消后观察/终态**：
    - **loaderGoneMs=4309ms、gameGoneMs=5534ms、mainForegroundMs=3076ms**；loaderStillVisible=False；
    - **residualGamePids=[]**（本次自启UTW已起树全部清0，无隐藏孤儿；cleanup ownGtbox=[]/ownGame=[]）；
    - **hostOnScreenEver=False、hostOnScreenDuringLoading=False、finalHostOnScreen=False**（host从未上屏）；**overlayVisible=False**（R46 console/check原文`hostVisible=False overlayVisible=False`；summary的afterCancel JSON本身不含overlay键，以console/check为准）；
    - **mainAlive=True、mainForeground=True**（H回主窗存活前景，无崩溃/卡死）；
    - **当前GTBox=0/UTW=0/Game=0**。
  - 全部3项checks=True：
    - `cancel-triggered-at-requested-stage=True :: timing=mid triggerMs=7991 stage='嵌入游戏窗口…' progress=65 gamePids=[24104] method=uia-button:取消启动|aid=LoadingCancelButton`
    - `cancel-no-nativehost-on-screen-during-loading=True :: hostOnScreenEver=False hostOnScreenDuringLoading=False`
    - `cancel-closes-loading-own-game-no-residual-main-alive-foreground=True :: loaderGoneMs=4309 gameGoneMs=5534 loaderStill=False residual=[] mainAlive=True mainFg=True hostVisible=False overlayVisible=False`
- **判读**：在UTW加载已实际进入`嵌入游戏窗口…@65`中段时真实点取消启动，loading约4.3s消失、已起UTW自有树约5.5s清0无隐藏孤儿、host从未上屏/overlay未出现、H回主窗alive且前景；未出现取消后host仍上屏/overlay出现/自有UTW残留>8s/H崩溃等真实bug，**PASS**。

## 1. 尝试/脚本问题如实（非产品异常）

- **Attempt1（13:18:03–13:18:18）**：首版mid正则`等待.*(就绪|稳定|窗口)`误匹配`等待主窗口`，在加载首见@30（ms1472）就触发取消；实为early，**不作mid有效证据**（产品该次取消仍正常PASS3/3）；已弃用并保留在`R72-Attempt1-InvalidEarly`+console。
- **Attempt2（13:18:47–13:19:08）**：改为progress≥65或嵌入/等待就绪稳定；触发在ms4412 progress65，但当时实际stage文本仍是`启动游戏并等待主窗口…`（未出现嵌入label）；按任务“不冒充mid”，**不作为最终中段证据**；保留在`R72-Attempt2-Progress65-StageStart`+console（该次取消也正常PASS）。
- **Attempt3（有效，13:19:42–13:20:09）**：要求必须实际stage label=`嵌入游戏窗口…`或等待就绪稳定才触发；在ms7991实际捕获`嵌入游戏窗口…@65`，真实按钮取消后全部通过；报告/证据取该有效轮，Attempt1/2保留供透明核对。
- 三 attempts均为同一UTW真实取消的实现调参，无产品异常；每轮结束当前均0，无残留。

## 2. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW；H normal自启（点注入运行）；R46内置隔离data/home+APPDATA/HOME/TEMP audit；无副本/未改游戏/存档；只清自有；启动前GTBox/UTW/Game=0 |
| 脚本/runner | 外部`r72-utw-cancel-mid\run-r72-cancel-mid.ps1`=R46副本，仅小改`CancelTiming=mid`触发条件/对应trigOK（必须实际嵌入/等待就绪稳定label；排除启动游戏/等待主窗口）；repo副本`tools\compat-loading\r72-run-cancel-mid.ps1`；未改产品/未改R46原件 |
| 轻证据（repo，9文件/38,110B，无PNG/work） | `tools\compat-loading\evidence\library-r72\`：`R72-Mid-Success\`（summary.json、events.log）；`R72-Attempt1-InvalidEarly\`（summary.json、events.log）；`R72-Attempt2-Progress65-StageStart\`（summary.json、events.log）；根`run-r72-console.txt`（有效）、`run-r72-attempt1-early-console.txt`、`run-r72-attempt2-progress65-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r72-utw-cancel-mid\`（脚本/console/evidence含attempt1/2/final/work隔离data/home；当前无进程） |

## 3. 未验/限制（如实）

- 本轮最终有效mid仅1轮（实际捕获stage`嵌入游戏窗口…`@65）；未测late（等待就绪/画面稳定@80/81后取消）、未测mid持续后段/嵌入已经完成时取消的其它时刻、未重复多轮；Attempt1/2为脚本触发条件调参非产品异常，均如实保留不计作有效mid。
- R46 summary的afterCancel JSON未包含overlayVisible键；console/check原文明确`overlayVisible=False`；H `Responding`未单列为JSON字段（mainAliveTrue/mainForegroundTrue/mainForegroundMs=3076且正常完成；不冒充单探针）；未人工逐像素目视；无产品异常/无自有残留/当前0。

## 4. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-mid-2026-12-24.md`；外部audit同副本`...\r72-utw-cancel-mid\utw-cancel-mid-2026-12-24.md` |
| 轻证据（repo，9文件/38,110B） | `tools\compat-loading\evidence\library-r72\R72-Mid-Success\`、`R72-Attempt1-InvalidEarly\`、`R72-Attempt2-Progress65-StageStart\`、3份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r72-utw-cancel-mid\` |
| 相关前序 | `docs\evidence\utw-loading-cancel-2026-12-24.md`（R68 early）；`docs\evidence\utw-cancel-no-collateral-2026-12-24.md`（R69）；`docs\evidence\utw-cancel-retry-2026-12-24.md`（R70 early→同H重试）；`docs\evidence\resolution-align-oversized-2026-12-24.md`（R65 UTW） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
