# Round68 发布版 H1.87.67 UTW 加载窗早期真实取消：1285ms首见加载窗→真实点`取消启动`→721ms内加载窗与自有UTW树消失、host从未上屏/无overlay、H回主窗alive，残0

## 0. 结论（PASS 3/3；本轮仅1轮、未重试；无产品bug；现GTBox=0/UTW=0/Game=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW `UTW_Gothic-Win64-Shipping.exe`；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；复用R46成熟runner，隔离GTBox data/home+APPDATA/HOME/TEMP audit；只清理本次自有H/UTW树。
- **执行（R46 Cancel模式 early/button，12:56:44–12:56:58）**：
  - H PID**17752** main`0x60CA8`；真实点`注入运行` clicked=True（timing=early）。
  - **加载窗首次可见 t+1285ms**：title **`GTBox · 启动加载`**，rect **720,416,480×248**，onScreenVisible=True；stage **`启动游戏并等待主窗口…`**，progress **30**；cancel按钮 **`取消启动`** aid **LoadingCancelButton** type Button enabled=True；此时自有gamePids=[3348]（游戏进程刚起）；stages=[{ms1285,启动游戏并等待主窗口…,progress30}]。
  - **真实按钮取消**（不是仅Esc）：`method=uia-button:取消启动|aid=LoadingCancelButton`；触发取消在 **ms=1285**（首见同一采样/early即点），stage尚`启动游戏并等待主窗口…`/progress30。
  - **取消后**（R46 15s窗口采样+final）：
    - **loadingGoneMs=721ms**、**gameGoneMs=721ms**、**mainForegroundMs=721ms**；loaderStillVisible=False；
    - **residualGamePids=[]**（本次H自启UTW自有进程树清0；无UTW/Game残留）；
    - **hostOnScreenEver=False、hostOnScreenDuringLoading=False、finalHostOnScreen=False**（宿主从未上屏）；**overlayVisible=False**；无host/overlay/加载窗残留；
    - **mainAlive=True、mainForeground=True**（H回主窗存活且前台），无崩溃异常；
    - cleanup `ownGtbox=[] / ownGame=[]`；当前GTBox=0/UTW=0/Game=0。无重试（按任务可注记未重试本轮）。
  - 全部3项checks=True：
    - `cancel-triggered-at-requested-stage=True :: timing=early triggerMs=1285 stage='启动游戏并等待主窗口…' progress=30 gamePids=[3348] method=uia-button:取消启动|aid=LoadingCancelButton`
    - `cancel-no-nativehost-on-screen-during-loading=True :: hostOnScreenEver=False hostOnScreenDuringLoading=False`
    - `cancel-closes-loading-own-game-no-residual-main-alive-foreground=True :: loaderGoneMs=721 gameGoneMs=721 loaderStill=False residual=[] mainAlive=True mainFg=True hostVisible=False overlayVisible=False`
- **判读**：UTW启动虽已知慢，但本次加载窗在点注入后约0.6s内可见（H启动至加载窗首见1285ms含H启动/按钮点击延迟；脚本记录loaderFirstMs=1285）；在最早阶段真实点取消启动后721ms内loading与自有UTW进程同时消失，host从未上屏/无overlay、H回主窗alive，无残留/无崩溃，满足预期 **PASS**；未发现取消后仍上屏host/UTW残留>8s/H崩溃等真实bug。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW `...\UTW_Gothic-Win64-Shipping.exe`；H normal自启（点注入运行）；外部`r68-utw-loading-cancel`独立data/home/APPDATA/TEMP audit（R46内置隔离）；无副本/未改存档；未预启动其它Game |
| 脚本/runner | 复用既有`r46-multiengine\run-multiengine-r46.ps1 -HostExe <安装H> -Mode Cancel -Engine UTW -Round 68 -CancelTiming early -CancelVia button -StartupTimeoutMs 60000 -OutRoot r68...`；未修改产品/无需重写；repo副本`tools\compat-loading\r68-run-multiengine-cancel.ps1` |
| 轻证据（repo，3文件/12,222B，无PNG/work） | `tools\compat-loading\evidence\library-r68\Cancel-UTW-early-r68\`：summary.json、events.log；根`run-r68-console.txt`（summary含trigger/button坐标aid/enabled、afterCancel时间线、hostOnScreenEver/overlay、cleanup等完整结构） |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r68-utw-loading-cancel\`（runner入口/console/evidence含summary/events/work隔离data/home；当前无残留进程） |

## 2. 未验/限制（如实）

- **本轮仅1轮，未重试**（任务只验早期取消边界）；`CancelTiming=early`即加载窗首见1285ms时触发真实UIA按钮取消，未另测mid/late/多次取消。
- **R46 Cancel summary字段如实在证据**：记录`mainAlive=True、mainForeground=True、mainForegroundMs=721、loaderStill=False、residualGamePids=[]、hostOnScreenEver/HostDuringLoading/overlayVisible=False`；**未单独输出H `Responding`/`mainVisible`探针字段**（mainForeground=True且mainAlive=True、事件正常完成可佐证H存活前台；未另行探针不冒充Responding已单测）。未做预启动无关进程抗误杀对照（启动前GTBox/UTW/Game=0，只操作自有）。
- 未人工逐像素目视；UTW加载窗title/stage/progress/enabled/取消方式来自真实UIA；取消后自有UTW进程树清0由residualGamePids=[]及当前0证实；无产品异常/无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-loading-cancel-2026-12-24.md`；外部audit同副本`...\r68-utw-loading-cancel\utw-loading-cancel-2026-12-24.md` |
| 轻证据（repo，3文件/12,222B） | `tools\compat-loading\evidence\library-r68\Cancel-UTW-early-r68\`+根`run-r68-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r68-utw-loading-cancel\` |
| 相关前序 | `docs\evidence\h18766-cross-feature-regression-2026-12-24.md`（R60/H1.87.66 WOLF loading）；`docs\evidence\resolution-align-oversized-2026-12-24.md`（R65 UTW启动慢26295ms正常）；R46历史loading取消测试runner |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
