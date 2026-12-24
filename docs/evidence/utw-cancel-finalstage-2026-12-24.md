# Round74 发布版 H1.87.67 UTW 加载最后 `等待游戏画面稳定…` 阶段真实取消边界：**未达成/未验（取消窗口太短，host先上屏，实际未点到@81取消；非产品bug；无更多重试）**

## 0. 结论（最终@81取消 **未达成/未验证**，不冒充PASS；当前 GTBox=0/UTW=0/Game=0；证据/残留清理如实保留）

- **被测 Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW；不改源码/不提交/不push/不Release；隔离GTBox data/home+APPDATA/HOME/TEMP audit；无存档/游戏文件改动。
- **本轮目标**：复用R73 late runner，把触发改为实际stage含`等待游戏画面稳定…`（约@81），快速轮询希望抢在host上屏前真实点`取消启动`；若host先上屏/来不及/disabled则如实记录未达成，不硬点/不杀已上屏host/不冒充。
- **最终结果（2 attempts，均未实际执行@81取消；按lead指示不再重试）**：
  - **Attempt1（13:31:17–13:31:44）**：仅按实际stage label=`等待游戏画面稳定`触发；H PID14724 main0x220C68；loading首见t+**1452ms** stage`启动游戏并等待主窗口…` progress30 gamePids=[10700]；继续等待但 **直到13:31:41.791 host先上屏仍未命中`等待游戏画面稳定`标签**，R46抛error`取消未在加载窗仍可见时触发 timing=late hostOnScreenEver=True loaderFirst=1452 gameFirst=1452`；**无取消点击/无overlay取消成功证据/无trigger**；R46错误路径关闭H后自有UTW **PID10700**残留（H已退出），已由我按自有路径/PID精确`taskkill /PID 10700 /T /F`清理→当前0；非产品bug（未执行取消）。
  - **Attempt2（13:35:06–13:35:42，唯一1次调参）**：触发条件允许**progress≥81或stage含等待游戏画面稳定**；日志记录每阶段变化，轮询sleep25ms。H PID**22956** main0x370CB0点注入运行clickedTrue timing=late；loading首见t+**1398ms** stage`启动游戏并等待主窗口…` progress30 gamePids=[12128]；阶段轨迹：`1398ms启动游戏并等待主窗口…@30 → 7258ms嵌入游戏窗口…@65 → 13268ms等待游戏画面稳定… progress=80`（**实际捕获到目标label`等待游戏画面稳定…`；progress实际80，不是81**）。
    - 触发记录 ms=**13268**，stage=`等待游戏画面稳定…`，progress=80，gamePids=[12128]；trigger时记录UIA按钮信息 `cancelButton: name=取消启动 aid=LoadingCancelButton type=Button cls=Button enabled=True rect1086,616,96×32`。
    - **但触发瞬间/点击前 loading 窗口已消失、host已上屏**：`cancelAction=no-loading`（R46 `Invoke-LoadingCancel $triggerInfo` 因loading已不在返回no-loading，**没有实际点击/执行取消**）；`afterCancel`: `loaderGoneMs=1422`、`gameGoneMs=-1`（UTW进程未被取消结束）、`mainForegroundMs=-1`、`loaderStillVisible=False`、`residualGamePids=[12128]`、**`hostOnScreenEver=True`、`finalHostOnScreen=True`**、`mainAlive=True`、`mainForeground=False`；console/check：`hostVisible=True overlayVisible=True`。
    - 3项checks实际：`cancel-triggered-at-requested-stage=True`（仅匹配到目标label）；**`cancel-no-nativehost-on-screen-during-loading=False`（hostOnScreenEver=True）**；**`cancel-closes-loading-own-game-no-residual-main-alive-foreground=False`（loaderGoneMs=1422，gameGoneMs=-1，residual=[12128]，hostVisible/overlayVisible True，mainFg False）**。
    - **结论：Attempt2仅“观察到目标stage label并记录按钮当时enabled=True”，但真正点击前loading已消失→method=no-loading，未执行@81取消；host已上屏、overlay已出现，UTW正常继续/未被取消。不是“可点取消失败/残留”的产品bug；是目标阶段取消窗口太短（约@81 label出现时host已上屏）本轮未达成取消，故最终@81取消未验。**
    - R46 cleanup记录 ownGame=[12128]但H已退出后未实际杀掉该自有UTW进程；我已按自有路径/PID精确 `taskkill /PID 12128 /T /F`→当前0；属R46 runner host已上屏/异常路径清理问题（本任务明确不改产品，记录事实，不宣称产品bug）。
- **最终清理/当前**：Attempt1自有UTW10700、Attempt2自有UTW12128均按PID `/T /F`精确清理；当前 **GTBox=0 / UTW=0 / Game=0**，无其它自有残留；无更多retry（按lead指示）。
- **前序已验覆盖（非本轮结论）**：early@30→R68（real button取消成功）；mid@65`嵌入游戏窗口…`→R72（有效轮PASS）；late@80`等待游戏启动就绪…`→R73（PASS）。**本轮最后`等待游戏画面稳定…`真实取消未达成/未验**，不能把early/mid/late@80成果推广为@81取消成功。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW；H normal自启（点注入运行）；R46内置隔离data/home+APPDATA/HOME/TEMP audit；无副本/未改游戏/存档；只处理/清理自有H/UTW；每轮开始前GTBox/UTW/Game=0 |
| 脚本/runner | 外部`r74-utw-cancel-finalstage\run-r74-cancel-finalstage.ps1`（R73 late runner副本：仅stage含等待游戏画面稳定触发；attempt2调参加progress≥81兜底+25ms轮询+阶段/host上屏日志+记录cancelButton enabled/name/aid，enabled才点disabled不点，观察≤8.5s）；repo副本`tools\compat-loading\r74-run-cancel-finalstage.ps1`；R46原件/产品未改 |
| 轻证据（repo，7文件/19,293B，无PNG/work） | `tools\compat-loading\evidence\library-r74\`：`R74-Attempt1-NoTriggerHostFirst\`（summary.json、events.log）；`R74-Attempt2-FinalStageHostFirst-NoLoading\`（summary.json、events.log）；根`run-r74-attempt1-console.txt`、`run-r74-attempt2-console.txt`、`R74-Final-Cleanup.txt`；attempt1 console含error no-trigger/attempt2 events/summary含no-loading/FAIL事实 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r74-utw-cancel-finalstage\`（脚本/console/evidence含Attempt1/2/work隔离data/home；当前无进程） |

## 2. 未验/限制（如实）

- **最后阶段`等待游戏画面稳定…`真实取消本轮未达成/未验证**：Attempt1未在host前捕获label；Attempt2虽在13268ms捕获label`等待游戏画面稳定…`（progress80）且trigger时记录cancelButton enabled=True，但点击前loading已消失（method=no-loading），host已上屏、overlay出现、UTW未被取消；无“实际点击成功/失败”可评判，故不计作取消成功率或产品bug。
- 仅attempt1+1次调参attempt2（按任务最多1次调参）；按lead指示不再重试/不再实验；未进一步缩短轮询或改点更早阶段（那将是mid/early非本轮目标）；未测@81按钮disabled（未到实际可点时刻）；未人工逐像素目视。
- 残留清理：Attempt1 UTW10700、Attempt2 UTW12128由本代理精确`taskkill /T /F`清掉（H均已由runner退出时未见）；当前GTBox=0/UTW=0/Game=0；R46 cleanup在host已上屏路径未杀自有UTW的事实如实记录为runner问题，不宣称产品bug；真实OS数据未改。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-finalstage-2026-12-24.md`；外部audit同副本`...\r74-utw-cancel-finalstage\utw-cancel-finalstage-2026-12-24.md` |
| 轻证据（repo，7文件/19,293B） | `tools\compat-loading\evidence\library-r74\R74-Attempt1-NoTriggerHostFirst\`、`R74-Attempt2-FinalStageHostFirst-NoLoading\`、2份console、`R74-Final-Cleanup.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r74-utw-cancel-finalstage\` |
| 相关前序（均各自独立结论） | `docs\evidence\utw-loading-cancel-2026-12-24.md`（R68 early@30 PASS）；`docs\evidence\utw-cancel-mid-2026-12-24.md`（R72 mid@65 PASS）；`docs\evidence\utw-cancel-late-2026-12-24.md`（R73 late@80 PASS）；`docs\evidence\utw-cancel-retry-2026-12-24.md`（R70 early→重试） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
