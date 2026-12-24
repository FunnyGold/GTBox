# Round76 发布版 H1.87.67 UTW 最后 `等待游戏画面稳定…` 阶段用全局 Esc 热键取消的单次尝试：**未达成/未验（Esc发送时loading已消失、host先上屏；不记PASS，非产品bug；无重试/无调参）**

## 0. 结论

- **最终 `等待游戏画面稳定…` 阶段 Esc 取消：未达成/未验证**。本轮唯一单次尝试中，目标 stage label 确实在 **triggerMs=13509ms** 被捕获（`等待游戏画面稳定…` progress=80）；但脚本在触发后约 **654ms** 才完成 UIA 获取并发送真实 `keybd_event Esc`（**sendMs=14163ms**），此时 **`loadingInfoPresentAtSend=False`（loading窗已消失）、host已上屏、overlay已出现**；Esc 是真实发送一次（无修饰、全局热键、非UIA点击），但 **未送达已消失的loading窗**，因此未取消成功，UTW正常继续。**不冒充PASS，不判产品bug。**
- **按 lead 指示：仅这1次，不调参、不重试、不再实验。**
- **当前 GTBox=0 / UTW=0 / Game=0**；本次自有UTW PID25588在最终清理检查时已不在进程表（清理结果见`R76-Final-Cleanup.txt`，当前0/无残留）。
- **前序独立已验（不可推广）**：R68 early@30 `启动游戏并等待主窗口…` 真实按钮取消 PASS；R72 mid@65 `嵌入游戏窗口…` 真实按钮取消 PASS；R73 late@80 `等待游戏启动就绪…` 真实按钮取消 PASS。**最后@81 `等待游戏画面稳定…` 阶段本轮按钮（R74）与 Esc（R76）均因host先上屏/loading已消失而未能实际取消→未验。**
- 被测 Released H1.87.67：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW；不改源码/不提交/不push/不Release；隔离GTBox data/home+APPDATA/HOME/TEMP audit；未改游戏/存档。

## 1. 本轮唯一尝试（13:44:25–13:45:01，R46副本改Esc发送方式）

- H PID**23912** main`0x290C12`；真实点`注入运行` clicked=True timing=late；**loading首见t+1393ms**：title`GTBox · 启动加载` rect720,416,480×248，stage`启动游戏并等待主窗口…`，progress30，cancel=`取消启动`，gamePids=[25588]。
- 阶段轨迹（summary trigger.stages）：
  - `1393ms 启动游戏并等待主窗口… progress30`
  - `6025ms 嵌入游戏窗口… progress65`
  - `10846ms 等待游戏启动就绪… progress80`
  - **`13509ms 等待游戏画面稳定… progress80`**（实际捕获到最后目标label；progress记录为80）
- 触发：**triggerMs=13509**，stage=`等待游戏画面稳定…`，progress=80，gamePids=[25588]；trigger时UIA记录 cancelButton=`取消启动` aid`LoadingCancelButton` typeButton clsButton **enabled=True**（本任务不使用UIA点击）。
- **唯一发送方式（R74 runner唯一改动）**：esc分支由原`SendKeys`改为真实 Win32 `keybd_event`：
  - `[R76Native]::keybd_event(0x1B, 0, 0, Zero)`（Esc down，无修饰）→55ms→`keybd_event(0x1B, 0, 2, Zero)`（Esc up）**仅一次**；
  - **不调用UIA按钮/不Invoke/不SendKeys/不激活窗口**（保持全局Esc热键方式；记录发送前后前台=0x2D0C50）；
  - `cancelAction`原文：`keybd_event-Esc(0x1B)-down/up-once-no-modifiers-global-hotkey;sendMs=14163;loadingInfoPresentAtSend=False;fgBefore=0x2D0C50;fgAfter=0x2D0C50`。
  - **实际发送时点sendMs=14163ms（比triggerMs13509晚654ms）**：脚本在触发时调用`Get-LoadingInfo`读取UIA实际信息耗时后，到esc分支发送前loading已消失（`loadingInfoPresentAtSend=False`）；**Esc未在loading仍可见时送达**。
- **观察（afterCancel，R46观察上限8500ms）**：
  - `loaderGoneMs=1807ms`、`loaderStillVisible=False`（loading在触发后约1.8s消失，非Esc取消成功，而是host先上屏交接）；
  - **`hostOnScreenEver=True`、`hostOnScreenDuringLoading=False`、`finalHostOnScreen=True`**；
  - console/check：`hostVisible=True overlayVisible=True`；
  - `gameGoneMs=-1`、`mainForegroundMs=-1`、`residualGamePids=[25588]`；`mainAlive=True`、`mainForeground=False`；
  - checks实际：`cancel-triggered-at-requested-stage=True`（仅匹配目标label）；**`cancel-no-nativehost-on-screen-during-loading=False`**；**`cancel-closes-loading-own-game-no-residual-main-alive-foreground=False`**；R46 `status=completed`仅表示脚本跑完，不代表取消成功。
- **判读**：目标last stage label出现（progress80），但loading→host交接窗口太短；Esc真实发送时`loadingInfoPresentAtSend=False`、host已上屏/overlay出现；Esc没有作用对象/未取消成功，UTW未被结束（residual25588）；**不构成“Esc在host上屏前生效但残留/崩溃”的产品bug，因为Esc发送时loading已消失、未有效送达**；最终@81 Esc取消未达成/未验。

## 2. 清理/未验（如实）

- 本轮自有UTW PID25588：最终清理检查时已不在进程（`R76-Final-Cleanup.txt`记录；本代理外层job清理/验证）；当前 **GTBox=0/UTW=0/Game=0**，无其它自有残留；不重复R74漏清。
- **最后@81阶段按钮（R74）与Esc（R76）均未在loading仍旧可见时实际执行取消**：R74按钮try发送前`method=no-loading`；R76 Esc发送时`loadingInfoPresentAtSend=False`；因此该最后阶段真实取消边界 **未验证**，不能报告成功，也不把host先上屏当作取消失败产品bug。
- 本轮只1次Esc尝试，**无调参、无重试、不再实验**；未测@81按钮实际点击/disabled状态（R74未实际点到）、未测@81期间Esc由用户手动/其它热键状态；未人工逐像素目视；R76 trigger时cancelButton enabled=True只是当时UIA记录，不等于Esc送达。
- R46 Cancel afterCancel JSON不含overlay键，console/check原文`overlayVisible=True`；H `Responding`未单列为JSON字段（mainAlive=True，mainForeground=False因host已上屏）；无产品异常被确认。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\utw-cancel-final-esc-2026-12-24.md`；外部audit同副本`...\r76-utw-cancel-final-esc\utw-cancel-final-esc-2026-12-24.md` |
| 轻证据（repo，4文件/16,606B，无PNG/work） | `tools\compat-loading\evidence\library-r76\R76-FinalEsc-Unattained-HostFirst\`（summary.json、events.log）、根`run-r76-console.txt`、`R76-Final-Cleanup.txt` |
| 脚本（repo副本） | `tools\compat-loading\r76-run-cancel-final-esc.ps1`（R74副本唯一改esc分支为真实keybd_event Esc一次无修饰；其余同R74） |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r76-utw-cancel-final-esc\`（脚本/console/evidence/work隔离data；当前无进程） |
| 相关前序 | `docs\evidence\utw-cancel-finalstage-2026-12-24.md`（R74最后@81按钮未达成）；`docs\evidence\utw-cancel-late-2026-12-24.md`（R73 late@80 PASS）；`docs\evidence\utw-cancel-mid-2026-12-24.md`（R72 mid@65 PASS）；`docs\evidence\utw-loading-cancel-2026-12-24.md`（R68 early@30 PASS） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
