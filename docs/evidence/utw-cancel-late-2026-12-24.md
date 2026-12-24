# Round73 发布版 H1.87.67 UTW 加载后期@80真实取消：实际 stage=`等待游戏启动就绪…` progress=80 @11518ms，取消按钮 UIA enabled=True →真实点击→loading 1295ms消失、UTW树3531ms清0、host从未上屏/overlayFalse、H回主窗alive，残0

## 0. 结论（PASS 3/3；首轮直接命中后期@80，无调参attempt；无产品bug；现GTBox=0/UTW=0/Game=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；隔离GTBox data/home+APPDATA/HOME/TEMP audit；只清自有H/UTW树。
- **触发方式（复用R72有效mid runner小改，在R46副本`run-r73-cancel-late.ps1`）**：`CancelTiming=late`仅在**实际stage label已到`等待游戏启动就绪…`或`等待游戏画面稳定…`**才触发（去掉原late的progress≥75/时间兜底）；代码记录点击前UIA按钮真实`cancelButton.enabled/name/aid`；**enabled=True才调用真实按钮，enabled=False则记`disabled-no-click`不硬点**；取消后观察上限缩短为≤8.5s（任务要求≤8s）；本轮首轮即命中late目标stage，无调参attempt、无重试。
- **实测（13:25:45–13:26:14，仅1轮）**：
  - H PID**4544** main`0x250CA0`；真实点`注入运行` clicked=True timing=late；加载窗首见 t+**1480ms**：title`GTBox · 启动加载` rect720,416,480×248，stage`启动游戏并等待主窗口…`，progress30，cancel=`取消启动`，gamePids=[23572]。
  - 阶段进展（trigger.stages）：`{ms1480,启动游戏并等待主窗口…,@30} → {ms9165,嵌入游戏窗口…,@65} → {ms11518,等待游戏启动就绪…,@80}`。
  - **触发取消 ms=11518，实际 stage=`等待游戏启动就绪…`，progress=80**（非early@30、非mid@65）；此时**点击前UIA按钮状态：name=`取消启动`，aid=`LoadingCancelButton`，type=Button，cls=Button，enabled=True，rect left1086/top616/width96/height32**；按钮可点，故真实UIA点击：
    - `cancelAction=uia-button:正在取消…|aid=LoadingCancelButton`（点击后按钮文本变正在取消…；非Esc，未强行点disabled）。
  - **取消后≤8.5s观察（全部在8s内完成）**：
    - **loaderGoneMs=1295ms**（loading约1.3s消失）；**gameGoneMs=3531ms**；**mainForegroundMs=1295ms**（H主窗回前台约1.3s；summary原值1295，不是3076）；
    - `loaderStillVisible=False`；
    - **`residualGamePids=[]`**（本次自启UTW已起树清0，无隐藏孤儿；cleanup `ownGtbox=[]/ownGame=[]`）；
    - **hostOnScreenEver=False、hostOnScreenDuringLoading=False、finalHostOnScreen=False**（host从未上屏）；
    - **overlayVisible=False**（R46 console/check原文 `hostVisible=False overlayVisible=False`；summary afterCancel JSON本身不含overlay键，以console/check为准）；
    - **mainAlive=True、mainForeground=True**（H回主窗存活前景，无崩溃/卡死）；
    - **当前GTBox=0/UTW=0/Game=0**，无残留/孤儿。
  - **3项checks全True**：
    - `cancel-triggered-at-requested-stage=True :: timing=late triggerMs=11518 stage='等待游戏启动就绪…' progress=80 gamePids=[23572] method=uia-button:正在取消…|aid=LoadingCancelButton`
    - `cancel-no-nativehost-on-screen-during-loading=True :: hostOnScreenEver=False hostOnScreenDuringLoading=False`
    - `cancel-closes-loading-own-game-no-residual-main-alive-foreground=True :: loaderGoneMs=1295 gameGoneMs=3531 loaderStill=False residual=[] mainAlive=True mainFg=True hostVisible=False overlayVisible=False`
- **判读**：加载后期真实到`等待游戏启动就绪…@80`（非early/mid）；取消按钮UIA enabled=True确实可点；真实点击后loading 1295ms即消失、自有UTW树3531ms清0、host从未上屏/overlayFalse、H回主窗alive前景、无隐藏孤儿，均满足≤8s；未出现后期按钮不可取消/取消失败/残留>8s/H崩溃等真实bug，**PASS**。本次捕获的是`等待游戏启动就绪…@80`；未单独测`等待游戏画面稳定…@81`阶段（未到该阶段即已取消），如实注未验。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW `...\UTW_Gothic-Win64-Shipping.exe`；H normal自启（点注入运行）；R46内置隔离data/home+APPDATA/HOME/TEMP audit；无副本/未改游戏/存档；只清自有H/UTW；启动前GTBox/UTW/Game=0 |
| 脚本/runner | 外部`r73-utw-cancel-late\run-r73-cancel-late.ps1`=R72有效mid runner副本小改：late仅实际stage=等待游戏启动就绪/等待游戏画面稳定才触发；记录按钮UIA enabled/name/aid；disabled时不点，enabled才uia-button；afterCancel观察8500ms；R46原件/产品未改；repo副本`tools\compat-loading\r73-run-cancel-late.ps1` |
| 轻证据（repo，3文件/14,453B，无PNG/work） | `tools\compat-loading\evidence\library-r73\R73-Late-Success\`：summary.json（含trigger.cancelButton.enabled=True/stages/afterCancel/cleanup）、events.log；根`run-r73-console.txt`（三checks全True）；Png无（本轮无PNG） |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r73-utw-cancel-late\`（脚本/console/evidence/work隔离data/home；当前无进程） |

## 2. 未验/限制（如实）

- 本目标阶段只捕获到`等待游戏启动就绪…@80`；未到/未测下一阶段`等待游戏画面稳定…@81`（触发即已取消退出加载窗）；仅1轮late，无调参attempt/重试；未测late阶段按钮disabled的情况（本次实测enabled=True并可点成功）。
- R46 summary afterCancel JSON不含overlayVisible键；console/check原文明确`overlayVisible=False`；H `Responding`未单列为JSON字段（mainAlive/mainForeground True、mainForegroundMs=1295且正常完成；不冒充单探针）；未人工逐像素目视；无产品异常/无自有残留/当前0。
- 附自身消息更正：发给lead的即时消息把mainForegroundMs误写3076，实际summary=`mainForegroundMs=1295`；本报告/最终结论以1295为准。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-late-2026-12-24.md`；外部audit同副本`...\r73-utw-cancel-late\utw-cancel-late-2026-12-24.md` |
| 轻证据（repo，3文件/14,453B） | `tools\compat-loading\evidence\library-r73\R73-Late-Success\`+根`run-r73-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r73-utw-cancel-late\` |
| 相关前序 | `docs\evidence\utw-cancel-mid-2026-12-24.md`（R72 mid@65）；`docs\evidence\utw-loading-cancel-2026-12-24.md`（R68 early@30）；`docs\evidence\utw-cancel-retry-2026-12-24.md`（R70 early→同H重试含@80 stage时间线）；`docs\evidence\utw-cancel-no-collateral-2026-12-24.md`（R69） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
