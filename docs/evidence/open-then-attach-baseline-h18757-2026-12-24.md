# Round42 需求②真实基线：先直接打开游戏 → H1.87.57「注入运行」接管与悬浮按钮（WOLF2.23、UTW库洛）

## 0. 结论（真实基线通过；未发现新的产品功能bug）

- **H1.87.57 已存在可用的“先打开真实游戏、再由 GTBox 接管”路径（AdoptedExisting）**：在独立隔离 H data/home 下，**真实预启动** WOLF2.23 `変態兎頭巾` 与 UTW Gothic 库洛的房间各1轮，用真实 UIA 点该游戏 `注入运行`：
  - **没有新起第二个游戏进程**：始终只有原预启动 PID（WOLF **15100**；UTW **5444**），H 接管并嵌入的是**原 PID/原 HWND**（WOLF `0xB0030`；UTW `0x110658`）。
  - **宿主/悬浮GT正常**：WOLF host t+0.53s出现、t+0.55s完成嵌入；UTW host t+0.72s出现、t+1.01s完成嵌入（均比冷/嵌入启动快）；H自有`GTBox 覆盖层`浮窗可见（rect1514,194,64×44），物理点击展开后 UIA 明确包含 **`对齐游戏分辨率` / `强制重排` / `脱离窗口` / `重新嵌入`** 四项（边框/文本按钮可用）。
  - **悬浮栏实际动作可用**：两轮都真实点击 `对齐游戏分辨率`→`强制重排`→再对齐→`脱离窗口`→`重新嵌入`→再对齐，全部 clicked=True：
    - WOLF：对齐后 **host `976×578` / HostArea `960×540` / game `960×540`，inside=True/centered=True/samePixelsAsHostArea=True（1:1）**；pre为host1280×860/area1264×822/game960×540。
    - UTW：对齐后 **host `1536×863` / HostArea `1520×825` / game `1520×825`，inside/centered/samePx=True（有效降级窗口客户区1:1）**；pre为host1280×860/area1264×822/game1264×686。
  - **关键：关闭宿主不误杀原游戏**：
    - WOLF 关闭宿主 WM_CLOSE：**hostGoneMs=303、mainForegroundMs=303ms**；H主进程仍alive=True，主窗回前；**原预启动 Game PID15100仍alive=True、恢复独立顶层窗口1个**；无新Game PID。
    - UTW 关闭宿主 WM_CLOSE：**hostGoneMs=301、mainForegroundMs=206ms**；appAlive=True；**原预启动 UTW PID5444仍alive=True、恢复独立顶层窗口 `0x110658` UnrealWindow rect `[80,80,1520,825]`**；无新UTW PID。
  - **脱离窗口**两轮都先验证原游戏继续alive（WOLF15100/UTW5444）且为顶层窗口；`重新嵌入`后恢复同原PID内嵌；最后测试清理只结束本代理预启动的两个自有游戏PID及自有H PID（最终系统GTBox=0/Game=0/UTW=0），未关其它进程。
- 基线未点击「结束游戏」：**lead指出 generic/adopted 的“结束游戏”Stop(true)可能造成孤儿隐藏子窗的产品风险未由本代理点击验证**；本轮只验证「关闭宿主/脱离/重新嵌入/对齐/强制重排」，不把该风险当已验证/已修复；待下一版显式附加入口修复并另测。
- 范围：**WOLF-r1、UTW-r1 各1轮真实基线通过**；WOLF-r2 因同窗口优先转给 chona 跑 R42 Debug/v2 验证而未再跑；UTW-r2未跑；本基线只做 H1.87.57 安装版（无持久化/自动跟随/主日志新功能，那些待v2另测）；未改产品/未写真实库/模板/存档，无副本/无备份，无Steam。

## 1. 环境与隔离

| 项 | 实际值 |
|---|---|
| H安装版 | `H:\Game\Other\GTBox\GTBox.exe`：FileVersion **1.87.57.0**，ProductVersion **1.87.57+487246bb20968892170db5a5bccccdf30f904c7e**，SHA256 `A2002F70E9FA38FCFAC044C81B4C03DCD25D1137A33B423A683FFC97F762B7C1`（与本轮之前WOLF/UTW对齐证据同版） |
| 真实游戏（直接启动，不复制/不额外备份/不改存档） | WOLF：`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；UTW：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe` |
| 隔离H data/home | 每轮 fresh 外部 `r42-open-then-attach\work\<Engine>-r1\{data,home}`；H环境`GTBOX_DATA_DIR`、APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE均独立；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false/Overlay guide skip；library单条指向真实exe（EngineId=generic）；未写真实`H:\Game\Other\GTBox\data`、模板或游戏目录；轮末work清理 |
| 外部脚本/证据 | `H:\File\DeepSeek\gtbox-audit-20261224\r42-open-then-attach\`：`run-open-attach-r42.ps1`（repo副本 `tools\compat-resolution-align\run-open-attach-r42.ps1`，最终修复版，PS解析0错）、`run-wolf1-console.txt`、`run-utw1-console.txt`、`summary-UTW.json`、`evidence\WOLF-r1\`（UIA/日志/console；无原summary，见§2注）、`evidence\UTW-r1\{summary.json,events.log,UIA,hostlog}` |
| 轻量证据（repo） | `tools\compat-resolution-align\evidence\open-then-attach-h18757\`（34文件 / **204,633B**：`WOLF-r1\{reconstructed-summary.json,run-wolf1-console.txt,UIA关键快照,hostlog}`、`UTW-r1\{summary.json,events.log,UIA关键快照,hostlog}`、`run-utw1-console.txt`；无副本/大work/PNG） |
| 启动前空档 | 两轮启动前 `GTBox=0`、同引擎Game/UTW=0；各轮结束最终`GTBox=0/Game=0/UTW=0`；只自有H/预启动Game PID被清理；未与chona/lead真实GUI并发（lead确认空档窗口；UTW跑完即停止GUI让出chora Debug） |

## 2. WOLF2.23 预启动 → 接管（H1.87.57，2026-12-24 02:10:03–02:10:43）

- **预启动**：02:10:03.633 直接启动真实 `Game.exe`，**PID15100**；02:10:05.110 出现顶层窗口 **`0xB0030`** title `…System Start-up…`，`rect=[464,219,976,579]` **client=`960×540`**，alive=True。
- **H**：隔离H **PID9916** 主窗 `0x109DC`（`GTBox — 游戏翻译工作台`）；02:10:12.197 真实UIA点击`注入运行`=True（当前游戏进程仍仅15100）；02:10:12.732 **host `0x509E2`** 出现 `GTBox · 変態兎頭巾` **t+0.53s**；02:10:12.832 **结构嵌入完成 t+0.55s：host `0x509E2` 子窗 `0xB0030` pid=15100 rect=`480,281,960,540`**（原HWND/原PID，无新Game）。
- **浮层/按钮**：02:10:13.085 `GTBox 覆盖层`可见 rect `1514,194,64×44`；物理点开→`uia-overlay-open-attach-first.json`(5,389B)原始UIA可见名称含 **`对齐游戏分辨率`,`强制重排`,`脱离窗口`,`重新嵌入`**（面板全部按钮另含应用译文/还原/截图/结束游戏/关闭宿主/关闭×；本轮未点结束游戏）。原脚本即时二读UIA竞态曾记 `按钮=[]`（非产品；保存的open快照与后续真实点击均为证）。
- **几何/实际动作**（console原始事件行）：
  - `pre host=1280x860 area=1264x822 game=960x540`
  - 02:10:18.857 点击`对齐游戏分辨率` clicked=True actual='对齐游戏分辨率' → 02:10:21.473 `aligned host=976x578 area=960x540 game=960x540 inside=True centered=True samePx=True`（**1:1**；HostAreaDIP=960×540，Host总窗DIP976×578，边框差16×38）
  - 02:10:22.905 点击`强制重排` clicked=True → 02:10:26.810 重排后再对齐 clicked=True（完成，无异常）
  - 02:10:30.708 点击`脱离窗口` clicked=True → 02:10:32.447 **原Game alive=True pids=[15100] topWindows=1**（未被杀/脱嵌为独立顶层）
  - 02:10:33.889 点击`重新嵌入` clicked=True → 02:10:38.793 重嵌后对齐 clicked=True（成功）
- **关闭宿主**：02:10:41.731 对宿主 `0x509E2` WM_CLOSE sent=True → 02:10:42.765 **hostGoneMs=303、mainForegroundMs=303ms、Game alive=True pids=[15100]、顶层窗口=1、H主窗appAlive=True**。原游戏未被关闭宿主误杀；H主进程回到主窗；未新起第二Game。
- **脚本清理**：02:10:43.442 cleanup own H PID9916；预启动自有Game15100在cleanup静默关闭；最终GTBox=0/Game=0。
- **注（自动化证据）**：WOLF-r1真实动作/关闭结果已由console/UIA/hostlog证实，但脚本原finally在cleanup后序列化整份重record时卡住，未落原result/summary；已据已保存console原始行+UIA+hostlog重构 `WOLF-r1\reconstructed-summary.json`（明确 `reconstructed=true` 与来源说明，不伪造原始文件）；UTW-r1脚本修复后已原样落summary/events（见§3）。该卡顿为本代理自动化脚本问题，**不是产品问题**；修复版脚本后续供v2。

## 3. UTW库洛预启动 → 接管（H1.87.57，2026-12-24 02:14:50–02:15:41；原summary completed，6/6 checks True）

- **预启动**：02:14:50.315 直接启动真实 `UTW_Gothic-Win64-Shipping.exe`，**PID5444**；02:14:57.507 顶层 `UnrealWindow` **`0x110658`** title `UTW_Gothic  `，`rect=[0,0,1920,1080]` client=`1920×1080`（全屏初始；alive=True）。
- **H**：隔离H **PID6996** 主窗 `0xB094C`；02:15:05.719 UIA点击`注入运行`=True（当前UTW进程仅5444）；02:15:06.438 **host `0x7067E`** 出现 `GTBox · UTW Kuros Room 0.5.2 (Unreal Shipping)` **t+0.72s**；02:15:06.842 **接管嵌入完成 t+1.01s：child `0x110658` pid=5444 rect=`520,248,1536,864`**（同原PID/原HWND）。**pidSnapshots全程仅有5444，无新UTW进程**。
- **浮层/按钮**：02:15:07.248 浮层GT可见 rect `1514,194,64×44`；展开 UIA 四按钮全在 `[对齐游戏分辨率,强制重排,脱离窗口,重新嵌入]`（`overlay-gt-expand-buttons-visible=True`；完整names见UTW-r1 summary/`uia-overlay-open-attach-first.json`）。
- **几何/实际动作**（UTW-r1 summary/events原始）：
  - pre：host `1280×860`、area `1264×822`、game `1264×686`；
  - 02:15:15.118 点击`对齐游戏分辨率`→02:15:17.895 **aligned host=`1536×863`、HostArea=`1520×825`、game=`1520×825`，inside=True/centered=True/samePx=True**（1:1有效降级客户区；`align-1to1=True`；总窗−面板=16×38DIP）；
  - 强制重排 clicked=True→重排后再对齐 clicked=True；
  - 脱离窗口 clicked=True→**原Game alive=True pids=[5444] topWindows=1**；
  - 重新嵌入 clicked=True→重嵌后对齐 clicked=True（恢复内嵌）；
  - 关闭宿主 WM_CLOSE `0x7067E` sent=True → **hostGoneMs=301、mainForegroundMs=206ms、既有UTW PID5444 alive=True、恢复顶层 `0x110658` rect `[80,80,1520,825]`、appAlive=True**；`host-close-does-not-kill-existing-game=True`、`host-close-returns-main=True`。
  - 最后清理自有预启动PID5444与自有H PID6996，最终系统GTBox=0/UTW=0；无其它进程被误关。
- **UTW-r1 summary关键checks**：`no-second-game-process=True (pre[5444] current[5444] new[])`；`existing-game-embedded-same-pid=True (childPid5444)`；`overlay-gt-expand-buttons-visible=True`；`align-1to1=True (host1536x863 area1520x825 game1520x825)`；`host-close-does-not-kill-existing-game=True`；`host-close-returns-main=True`。**6/6 PASS，status=completed，无error**。

## 4. 对需求②基线/风险的意义

- 证实 H1.87.57 现有 **AdoptedExisting 接管路径对 WOLF2.23/UTW库洛真实有效**：先直接启动真实游戏即可被 GTBox 识别/接管/嵌入原PID原HWND，不新起第二个进程；宿主、浮层GT、对齐/重排/脱离/重嵌正常；**关闭宿主只卸下会话不杀既有游戏**（两引擎均验证原PID存活并恢复独立窗口）——可直接作为后续显式“打开后接管/附加”入口基础。
- **仍需下一版处理**：①目前入口仍是隐式「注入运行」；未做显式附加/仅接管/能力提示；②**「结束游戏」在AdoptedExisting路径的 Stop(true) 可能遗留孤儿隐藏子窗**——本代理未点击结束游戏，风险未验；按lead要求由下一版显式附加入口修复并另测，不在本基线当已验证；③接管后运行时翻译是否生效（WOLF/UTW generic vs专门引擎）、Electron/CDP运行中附加、MV/MZ外部NW等本基线未测；④未做多次重复接管/失败/取消/多游戏并发/关闭GTBox主窗(非宿主)对既有游戏的影响；⑤WOLF只跑1轮、UTW只跑1轮基线（重复多轮与v2持久化/自动对齐另测）。

## 5. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\open-then-attach-baseline-h18757-2026-12-24.md`；外部同副本 `...\r42-open-then-attach\open-then-attach-baseline-h18757-2026-12-24.md` |
| 轻量证据（repo 34文件/204,633B） | `tools\compat-resolution-align\evidence\open-then-attach-h18757\`：`WOLF-r1\{reconstructed-summary.json,run-wolf1-console.txt,uia-host-pre/aligned/after-relayout/post-relayout-align/reembedded/post-reembed-align.json,uia-overlay-open-attach-first.json,overlay before快照,hostlog-after-host-close…log}`；`UTW-r1\{summary.json,events.log,uia-overlay-open.json,uia-overlay-open-attach-first.json,uia-host-…json,hostlog-after-host-close…log}`；`run-utw1-console.txt` |
| 外部审计根（完整控制台/证据） | `H:\File\DeepSeek\gtbox-audit-20261224\r42-open-then-attach\{run-wolf1-console.txt, run-utw1-console.txt, summary-UTW.json, evidence\WOLF-r1, evidence\UTW-r1, run-open-attach-r42.ps1, make_baseline_evidence.py}`（无大截图/work；work轮末清） |
| 脚本（repo副本） | `tools\compat-resolution-align\run-open-attach-r42.ps1`（最终修复版：移除重rec序列化、overlay UIA轮询稳定；外部同版）；现有chona的`run-align.ps1`未动 |
| H版本 | FileVersion1.87.57.0；prod1.87.57+487246bb20968892170db5a5bccccdf30f904c7e；SHA256 A2002F70E9FA38FCFAC044C81B4C03DCD25D1137A33B423A683FFC97F762B7C1 |
