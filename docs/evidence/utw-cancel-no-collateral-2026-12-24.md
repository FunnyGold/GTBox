# Round69 发布版 H1.87.67 UTW 加载窗早期真实取消「不误杀既有独立 Electron 实例」：预启动 Sunmeadow 9446 全程同 PIDs/同窗口 alive/未被注入，UTW 本次自启树 897ms 清0、host 从未上屏，最后只清自有全0

## 0. 结论（PASS 3/3；无产品 bug；现 GTBox=0/UTW=0/Game=0/Sunmeadow=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实 UTW 与真实 Sunmeadow；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；隔离 GTBox data/home+APPDATA/HOME/TEMP audit；Electron 使用自有 audit `--user-data-dir`、去 `ELECTRON_RUN_AS_NODE`；只操作/清理自有预启动 Electron root tree+H；真实 OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍`2026-12-22 20:25:36`未变。
- **A 先用自有隔离环境预启动独立 Electron（不经 H、不由 H 启动）**：
  - 真实 Sunmeadow 带 `--remote-debugging-port=9446 --user-data-dir=<work\Electron-NoCollateral\userdata-9446>`；root **PID7412**；主窗口 **0xCA0B50** title`Sunmeadow Ranch` rect160,90,1600×900 **visible=True**；页面`app://game/game.html?campaign=sunmeadow-ranch` pageTitle`Sunmeadow Ranch`；自有进程树 `pidsPre=[372,7412,21500,24736]`。
  - 预启动只读 CDP：`hasGtbox=undefined, statsFn=undefined, enabled=null, installed=null, hits=null, dictType=object, dictSize=0, title=Sunmeadow Ranch`（初始未注入）。
  - 启动前全机 GTBox/UTW/Game/Sunmeadow 均为空（`beforeProcs=[]`）。
- **B 同环境再运行 H1.87.67 normal 自启 UTW（R46 Cancel early/button，真实按钮取消）**：
  - R46 的 H 启动/点 `注入运行`（加载窗首见 t+**1708ms**）：title`GTBox · 启动加载` rect720,416,480×248，stage **`启动游戏并等待主窗口…`**，progress **30**，cancel按钮`取消启动` aid`LoadingCancelButton` enabled；gamePids=[23200]刚起。
  - **真实按钮取消**（非仅 Esc）：`cancelAction=uia-button:取消启动|aid=LoadingCancelButton`，triggerMs=**1708**（同最早stage/progress）。
  - **取消后结果（R46 checks/console/summary）**：
    - **loaderGoneMs=897ms、gameGoneMs=897ms、mainForegroundMs=897ms**；loaderStillVisible=False；
    - **residualGamePids=[]**（本次 H 自启 UTW 自有树清0，无 UTW/Game 残留）；清理后 R46 runner 的 ownGtbox/ownGame=[]；
    - **hostOnScreenEver=False、hostOnScreenDuringLoading=False、finalHostOnScreen=False**（host 从未上屏）；
    - **overlayVisible=False**（R46 console/check 输出`hostVisible=False overlayVisible=False`；注：R46 summary JSON 的 afterCancel 对象未输出 overlayVisible 键，故wrapper该字段空，以 R46 console/check原文为准）；
    - **mainAlive=True、mainForeground=True、mainForegroundMs=897**（H 回主窗存活前台、无崩溃）；
    - R46 rc=0 / status=completed；R46三 checks 全 True：`cancel-triggered-at-requested-stage` / `cancel-no-nativehost-on-screen-during-loading` / `cancel-closes-loading-own-game-no-residual-main-alive-foreground`。
- **C 取消+UTW/H清理后，既有独立 Electron 全程未被误杀/注入（关键）**：
  - `rootAlive=True`、root **PID7412** 同PID；窗口 **post hwnd=0xCA0B50** 与 pre 同 hwnd、title`Sunmeadow Ranch`、**visiblePost=True**；`pidsPost=[372,7412,21500,24736]` 与 `pidsPre` **完全相同 sameAsPre=True**；**`newElectronPids=[]`（H 没有创建新 Electron）**；
  - HTTP `/json/list` 仍可访问，`pagePost=app://game/game.html?campaign=sunmeadow-ranch`；
  - **CDP post=`hasGtbox=undefined, statsFn=undefined, enabled=null, installed=null, hits=null, dictSize=0, title=Sunmeadow Ranch`**（与 pre 一致；H 未附加/未注入，`notInjected=True`）；
  - 即：UTW 真实取消只清本次 UTW 启动树，既有独立 Electron root+三个子进程全部 alive、同PIDs、同窗口可见、未被注入/未被结束；无 H 新建 Electron。
- **D 最后清理仅自有**：所有证据记录后才按自有 root7412 taskkill `/T /F` → **`finalGtbox=[] / finalUTW=[] / finalGame=[] / finalElectron=[]`**；当前 GTBox=0/UTW=0/Game=0/Sunmeadow=0，无孤儿/残留。
- **判读**：UTW 早期真实取消本身快（loading/UTW树 897ms 消失、host从未上屏、overlayFalse、H mainAlive/mainForeground True），且不误杀不应触碰的既有独立 Electron 实例；**PASS**，未发现真实bug。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实Sunmeadow electron预启动(独立audit userdata-9446) + 真实UTW由H normal自启；wrapper/R46隔离GTBox data/home+APPDATA/HOME/TEMP；未改真实用户数据/存档；无预启动其它Game |
| 脚本/runner | 外部`r69-cancel-no-collateral\run-r69-no-collateral.ps1`（wrapper：独立启动Sunmeadow9446+CDP前后只读探针+调用现有R46 Cancel early/button UTW+wrapper检查/最后仅清自有root）；R46 runner未改产品；repo副本`tools\compat-loading\r69-run-no-collateral.ps1`（R46 copy见`r68-run-multiengine-cancel.ps1`） |
| 轻证据（repo，11文件/24,571B，无PNG/work） | `tools\compat-loading\evidence\library-r69\`：`Electron-NoCollateral\`（7文件：summary.txt/checks.txt/events.log/events-precleanup.txt/electron-before.txt/electron-after.txt/final-cleanup.txt）；`Cancel-UTW-early-r69\`（2：summary.json/events.log）；根`run-r69-console.txt`（R46）、`run-r69-wrapper-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r69-cancel-no-collateral\`（wrapper/R46/console/evidence/work隔离data/home+userdata-9446；当前无进程） |

## 2. 未验/限制（如实）

- 本轮仅1轮 early 真实按钮取消（未重试；未测mid/late/Esc）。
- R46 summary JSON 的 `afterCancel` 未包含 `overlayVisible` 键（wrapper r46OverlayVisible为空）；但 **R46 console/check 明确记录 `overlayVisible=False` 且已保留在 run-r69-console.txt**；hostOnScreenEver/DuringLoading/finalHost均False；本报告数据以真实summary+console为准，不掩盖字段缺失。
- 未单独探针输出 H `Responding`/`mainVisible`（R46记 mainAlive/mainForeground=True，mainForegroundMs=897，且正常运行结束；Task R69要求 mainAlive/mainForeground True 已满足）；未做预启动无关进程抗误杀对照（本轮重点已有独立Electron实例已实测）。
- 未人工逐像素目视；本次预启动 Electron 非由 H 启动/附加（真实独立用户数据+端口）；UTW真实取消只清本次自启树；无产品异常/无自有残留；当前全0，真实OS AppData未变。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-no-collateral-2026-12-24.md`；外部audit同副本`...\r69-cancel-no-collateral\utw-cancel-no-collateral-2026-12-24.md` |
| 轻证据（repo，11文件/24,571B） | `tools\compat-loading\evidence\library-r69\Electron-NoCollateral\`、`...\Cancel-UTW-early-r69\`、根两份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r69-cancel-no-collateral\` |
| 相关前序 | `docs\evidence\utw-loading-cancel-2026-12-24.md`（R68 UTW早期取消）；`docs\evidence\electron-multi-instance-attach-2026-12-24.md`（R66）；`docs\evidence\electron-adopt-cancel-retry-2026-12-24.md`（R67）；`docs\evidence\resolution-align-oversized-2026-12-24.md`（R65） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
