# Round59 H1.87.66 Electron失败态诚实文案真机验证：确认前目标消失→点关闭工具栏确认已改为失败专用文案；成功adopt仍保留通用文案

## 0. 结论（A核心PASS 7/7；B可选成功adopt回归关键checks PASS；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **H1.87.66**：FileVersion **1.87.66.0**，ProductVersion **1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088**，mtime 2026-12-24 10:02:18，SHA256 `30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交；无副本/备份/未改存档/无Steam；每轮隔离GTBox data/home+seed与audit `--user-data-dir`，移除`ELECTRON_RUN_AS_NODE`；只清自有H/Electron树；真实OS AppData未写。
- **A `Sunmeadow-r59-race`（H1.87.66，10:09:15–10:10:21）：completed，7/7 checks True**
  - H **PID4252**（main hwnd`0xC109B8`）；真实Sunmeadow args `--remote-debugging-port=9555 --user-data-dir="...work\Sunmeadow-r59-race\userdata-ported"`（去ELECTRON_RUN_AS_NODE）；自有Electron根 **PID14220**，窗口 **0x590B12** title`Sunmeadow Ranch` rect160,90,1600×900；进程集`[1788,14220,20524,21112]`。
  - H点`附加运行…`→确认框title`GTBox`，`isConfirm=True hasPID=True hasPort=True page=True`（含PID14220/端口9555/页面app://…）先不点确定；**仅外部PostMessage WM_CLOSE 0x0010到自有Electron主窗口hwnd0x590B12 posted=True→electronGoneMs=254ms remaining=[]**；**再点确认`确定=True`（clickMs=16ms）**，H尝试连接已不存在PID/port9555。
  - 观察 **16,216ms**：**无新Electron `newElectronPids=[] / currentOwnElectron=[]`；不杀不误杀；H `hAlive=True / hResponding=True / mainVisible=True / appExited=False`，不崩溃不卡死**；overlay出现并保持（`overlayFirstMs=0 / overlayGoneAtMs=-1`，不自动消失）；默认运行页内容同R58：`GTBOX · 运行覆盖层 | Sunmeadow Ranch | 显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件） | 关闭 × | 运行/状态/修改/日志 | 运行时翻译：尚未就绪 | 运行时统计 | 截图 | 断开附加 | 关闭工具栏…`。
  - **日志tab失败原文**：`[10:09:58] 显式附加已运行 Electron：PID 14220，端口 9555（只连接本地调试端口注入；不嵌入、不启动、不写回）` / **`[10:09:58] 附加失败：进程 PID 14220 已不存在，无法附加。`**（`overlay-log-tab.txt`）；**H主hostlog WARN**：`[10:09:58] WARN  显式附加已运行 Electron 失败：Sunmeadow Ranch（PID 14220，端口 9555）：进程 PID 14220 已不存在，无法附加。`（`hostlog.txt`）。
  - **真实点`关闭工具栏`→标准MessageBox #32770，原文已改为新诚实文案（完整）**：
    ```
    是(Y) || 否(N) || 附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。

    确定关闭悬浮工具栏吗？
    ```
    （`overlay-close-confirm.txt`原文：`是(Y) || 否(N) || 附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。\n\n确定关闭悬浮工具栏吗？`；**不含“游戏会继续运行”/“仅断开 CDP 连接”**）。
  - 真实点是(Y)成功→**overlayGoneMs=147ms、overlayVisible=False**；H `Alive=True / Responding=True / mainVisible=True / mainForeground=True`；Electron残0（`ownElectronResidual=[]`）；无新进程/无误杀。记录后清理自有H PID4252，最终`finalGtbox=[] / finalElectron=[]`；当前GTBox=0/Sunmeadow=0。
  - 说明：失败overlay默认运行页仍以通用“已运行”标题+`运行时翻译：尚未就绪`显示、不自动消失（R58已记录UX caveat；R59只修关闭确认文案，H1.87.66原文已如实核实）；功能安全/可关均PASS。
- **B 可选成功adopt关闭工具栏回归 `Sunmeadow-r59-B-Success`（10:11:23–10:12:11）：completed；关键B checks全True**
  - 预启动真实Sunmeadow带`--remote-debugging-port=9444 --user-data-dir=<audit>`；H **PID19392**点附加确认成功→overlay独立可见；CDP只读探针：`hasGtbox=object, statsFn=function, installed=true, enabled=true, hits=13, sentenceHits=8, subHits=0, uiHits=14, looked=2446, enNodes=168, enHits=11, dictSize=12, title=Sunmeadow Ranch`（成功adopt正常注入，`运行时翻译：开（点击关闭）|运行时统计`）。
  - 真实点overlay`关闭工具栏`→MessageBox `#32770` 原文：`是(Y) || 否(N) || 关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`（`uia-close-confirm.json`/summary `closeConfirmText`；**保持原通用文案，含“游戏会继续运行/仅断开 CDP 连接”，未误改为失败文案**）→真实点是(Y)成功→**overlayGoneMs=344ms、overlayGone=True**；原Electron **仍全alive**：自有根PID**18964**（窗口**0x540A86**），pidsAfter=`[11844,17984,18760,18964]` 与关闭前`pidsBeforeAttach`完全一致（`samePidsBefore=True`）、rootAlive=True、顶层窗口visible=True；H appAlive=True、mainVisible=True。证明H1.87.66新helper未误伤成功adopt路径。
  - 记录后按测试只清理自有Electron树root18964/H→`finalGtbox=[] / finalElectron=[]`；当前0。B脚本15项中14项True，唯一False为旧的`stats-action-clickable-and-cdp-stats-present`（本轮附带统计点击的时序观测，非B关闭文案/保活路径；CDP注入与关闭工具栏结果真实通过；非产品异常）。B `closeToolbarSuccess={"confirmShown":true,"confirmAck":true,"overlayGoneMs":344,"overlayGone":true,"pidsAfter":[11844,17984,18760,18964],"rootAlive":true,"samePidsBefore":true,"windowVisible":true,"appAlive":true,"mainVisible":true}`。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.66.0 / prod1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088 / SHA30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277；mtime2026-12-24 10:02:18 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11）；A `r59-electron-fail-ux-h18766\work\Sunmeadow-r59-race\{data,home,userdata-ported}`；B `work\Sunmeadow-r59-B-Success\...`；settings echo/不联网；seed复制projects gid；GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP隔离；Electron `--user-data-dir` audit；去ELECTRON_RUN_AS_NODE；只清自有H/Electron树；真实OS AppData未写 |
| 脚本 | A：外部`r59-electron-fail-ux-h18766\run-r59-race.ps1`（复用R58已clean竞态脚本，仅改H安装版/OutRoot/目录/verifier；全部小txt输出，无大Save-Json）；B：`run-r59-b-success-closetoolbar.ps1`（复用R54安装版脚本改成功adopt→真实点关闭工具栏→确认原文/是→overlay消失原Electron保活）；repo副本`tools\compat-open-attach\run-r59-race.ps1`、`run-r59-b-success-closetoolbar.ps1` |
| 轻证据（repo，21文件/52,807B，无PNG/work） | `tools\compat-open-attach\evidence\library-r59\`：`Sunmeadow-r59-race\`（11文件：summary.txt/checks.txt/events.log/confirm.txt/hostlog.txt/overlay-observation.txt/overlay-first-names.txt/overlay-later-names.txt/overlay-failure-names.txt/overlay-log-tab.txt/overlay-close-confirm.txt）；`Sunmeadow-r59-B-Success\`（8文件：summary.json/checks.txt/events.log/host.log/uia-confirm.json/uia-overlay-open.json/uia-close-confirm.json等）；根`run-r59-a-race-console.txt`、`run-r59-b-success-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r59-electron-fail-ux-h18766\`（脚本/console/evidence/work隔离data/home/seed/userdata；当前无进程） |

## 2. 未验/限制（如实）

- R59核心目标为失败态新确认文案；**默认失败overlay首屏仍为通用“显式附加已运行 Electron·CDP注入”标题+`运行时翻译：尚未就绪`、不自动消失**（日志tab/hostlog才直显“附加失败：进程PID…已不存在”），R59只修复关闭确认文案；该体验caveat继续如实保留，是否进一步改首屏/标题由lead/chona定。
- B为可选成功adopt路径回归（真实跑通并验证原通用确认文案未误改）；未再跑失败态自动消失/×关闭分支（本轮用关闭工具栏按钮；R58已证实可关）；未测其它Electron样本/人工逐像素；B旧脚本附带统计点击check False为观测时序，不影响B两项关键checks；无产品异常/无自有残留/最终0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\open-then-attach-electron-h18766-failure-ux-2026-12-24.md`；外部audit同副本`...\r59-electron-fail-ux-h18766\open-then-attach-electron-h18766-failure-ux-2026-12-24.md` |
| 轻证据（repo，21文件/52,807B） | `tools\compat-open-attach\evidence\library-r59\`：`Sunmeadow-r59-race\`、`Sunmeadow-r59-B-Success\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r59-electron-fail-ux-h18766\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r59-race.ps1`、`run-r59-b-success-closetoolbar.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`及历史`tools\compat-electron-sunmeadow\CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\electron-attach-race-2026-12-24.md`（R58 H1.87.65旧关闭文案UX caveat）；`docs\evidence\electron-attach-edge-2026-12-24.md`（R57）；R54/55/56 Electron报告 |
| H版本 | FileVersion1.87.66.0；ProductVersion1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088；SHA25630849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277 |
