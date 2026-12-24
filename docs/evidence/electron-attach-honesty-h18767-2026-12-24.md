# Round63 H1.87.67 Electron附加诚实性收口真机：失败首屏直显未连接CDP / unsafe地址具体安全拒绝Info / port=0动态端口具体Info / 成功adopt头图与关闭确认保持原样

## 0. 结论（A 7/7、B 5/5、C 5/5核心PASS；D可选成功adopt关键checks PASS；无产品异常；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121**，mtime 2026-12-24 10:48:40，SHA256 `71BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交；无副本/备份/未改存档/无Steam；各轮隔离GTBox data/home+seed与audit `--user-data-dir`，移除ELECTRON_RUN_AS_NODE；只清自有H/Electron树；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍`2026-12-22 20:25:36`未变。
- **A 确认前目标消失竞态失败首屏：completed 7/7 checks True（10:56:33–10:57:10）**
  - H PID**19520** main0x5F0A84；真实Sunmeadow带`--remote-debugging-port=9555 --user-data-dir=<audit>`；自有Electron根**PID10816**，窗口**0x650A3E** title`Sunmeadow Ranch` pids`[10816,17568,18000,19572]`。H点附加→确认框title`GTBox` `isConfirm=True hasPID=True hasPort=True page=True`（PID10816/9555/页面app://…）先不点。
  - 仅外部`PostMessage WM_CLOSE`到自有Electron主窗口0x650A3E posted=True→**electronGoneMs=243ms remaining=[]**；再点确认`确定=True`（clickMs=18ms）。
  - 观察**16,059ms**：**无新Electron newElectronPids=[]/currentOwnElectron=[]；不杀不误杀；H hAlive=True/hResponding=True/mainVisible=True/appExited=False不崩溃不卡死；overlay持续（overlayGoneAtMs=-1不自动消失）**。
  - **默认运行页UIA names头图已直显新文案（关键）**：`GTBOX · 运行覆盖层 | Sunmeadow Ranch | **显式附加失败：未连接 CDP（详见日志或关闭工具栏）** | 关闭 × | 运行 | 状态 | 修改 | 日志 | 运行时翻译：尚未就绪 | 运行时统计 | 截图 | 断开附加 | 关闭工具栏 | …`；**不再为原“显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件）”**；`overlayFailureTextSeen=True`。`运行时翻译：尚未就绪`仍如实不伪称成功。
  - 日志tab仍清晰：`[10:56:48] 显式附加已运行 Electron：PID 10816，端口 9555…` / **`[10:56:48] 附加失败：进程 PID 10816 已不存在，无法附加。`**；H主hostlog：`[10:56:48] WARN 显式附加已运行 Electron 失败：Sunmeadow Ranch（PID 10816，端口 9555）：进程 PID 10816 已不存在，无法附加。`
  - 真实点`关闭工具栏`→#32770确认完整原文仍新失败专用：**`是(Y) || 否(N) || 附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。\n\n确定关闭悬浮工具栏吗？`**→真实点`是(Y)`→**overlayGoneMs=137ms、overlayVisible=False；H仍Alive=True/Responding=True/mainVisible=True/mainForeground=True；Electron残0**；记录后清理自有H PID19520→`finalGtbox=[]/finalElectron=[]`当前0。A全部7项checks=True。
- **B `--remote-debugging-address=0.0.0.0`新具体Info：completed 5/5 checks True（10:57:33–10:57:58）**
  - 真实Sunmeadow args `--remote-debugging-port=9544 --remote-debugging-address=0.0.0.0 --user-data-dir=<audit>`；根**PID16248**，窗口**0xA50994** titleSunmeadow Ranch rect160,90,1600×900；H PID20636。实际Chromium监听`127.0.0.1:9544`（nonLoopback=False；json/list OK；按命令行H安全过滤）。
  - H点附加→**仅Info（title GTBox，isConfirm=False，infoHonest=True，按钮仅知道了）新具体原文**：
    > 检测到正在运行的同款 Electron 游戏带调试端口，但命令行使用了不受支持/非本机的调试地址（--remote-debugging-address），为安全已拒绝连接；仅允许本机回环 127.0.0.1。
    >
    > 请以 --remote-debugging-port=9222 --user-data-dir=… 启动（勿带不安全调试地址）后再点「附加运行…」。
    >
    > 本次未连接、未启动、未结束或改动任何游戏进程，也未改动游戏文件。
    （不再笼统“未检测到”；完整`uia-info.json`/summary `infoText`）。
  - 点知道了→**newElectronPids=[]；无连接/无overlay/无host-loading（hostOrLoadingWins=[]）；原root16248 alive/窗口Sunmeadow Ranch visible；H appAlive/mainVisible**；清理H/自有树→当前0；5/5 True。
- **C `--remote-debugging-port=0`新具体Info：completed 5/5 checks True（10:58:32–10:58:55）**
  - 真实Sunmeadow args `--remote-debugging-port=0 --user-data-dir=<audit>`；根**PID15020**，窗口**0xBC0674** titleSunmeadow Ranch；H PID7804；实际`DevToolsActivePort`内容`[55830 / /devtools/browser/6111b088-7621-4d3f-8400-b91ab3ce3af4]`（动态端口55830真实存在）。
  - H点附加→**仅Info（title GTBox，isConfirm=False，infoHonest=True，按钮仅知道了）新具体原文**：
    > 检测到正在运行的同款 Electron 游戏带 --remote-debugging-port，但端口为 0 或无效（0 表示动态端口，GTBox 不猜测、不自动扫描端口）；请用 1..65535 的固定端口（如 9222）重新启动后再点「附加运行…」。
    >
    > 本次未连接、未启动、未结束或改动任何游戏进程，也未改动游戏文件。
    （不再笼统“未带端口”；完整`uia-info.json`/summary）。
  - 点知道了→**newElectronPids=[]（pidsNow仍[5576,15020,19896,20576]）；不连接随机55830/无overlay/无host-loading；原root15020 alive/窗口Sunmeadow Ranch visible；H appAlive/mainVisible**；清理H/自有树→当前0；5/5 True。
- **D 可选成功adopt头图/关闭文案回归：completed；关键D checks True（10:59–11:00:25，脚本15项中13真，2项为旧附带统计/关翻译时序非D路径）**
  - 真实带port9444+audit启动→H PID4520附加确认成功→overlay独立可见**默认头图保持原成功文案**：`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件） | 关闭 × | 运行/状态/修改/日志 | 运行时翻译：开（点击关闭） | 运行时统计 | 截图 | 断开附加 | 关闭工具栏…`；CDP只读证实`hasGtbox=object,installed=true,enabled=true,hits=13,sentenceHits=8,uiHits=14,looked2446,dictSize=12,title=Sunmeadow Ranch`。
  - 真实点`关闭工具栏`→#32770确认**保持原通用文案**：`是(Y) || 否(N) || 关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`→真实点是(Y)→**overlayGoneMs=158ms、overlayGone=True**；原Electron仍全alive：根**PID20096**窗口**0xA80994**，pids`[2704,15940,18000,20096]`与关闭前完全一致（samePids=True）、windowVisible=True；H appAlive/mainVisible=True。记录后清理自有Electron树/H→`finalGtbox=[]/finalElectron=[]`当前0。确认R63诚实失败改动未误伤成功路径。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121 / SHA71BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103；mtime2026-12-24 10:48:40 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11/app.asar）；A/B/C/D外部`r63-h18767-honesty\work\Sunmeadow-r63-{A-Race,UnsafeAddress,PortZero,D-Success}\{data,home,userdata-ported}` fresh；settings echo/不联网；seed复制projects gid b07ed42e…；GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP隔离；Electron audit `--user-data-dir`；去ELECTRON_RUN_AS_NODE；只清自有H/Electron；真实OS AppData未写 |
| 脚本 | A：`r63-h18767-honesty\run-r63-a-race.ps1`（R58 clean竞态脚本改新目录/verifier；全小txt，无大Save-Json收尾）；B/C：`run-r63-bc-edge.ps1`（R57边界脚本改新目录，`-Mode UnsafeAddress|PortZero`；最终summary改纯文本写入避免旧Save-Json阻塞；只读监听/json/list/DevToolsActivePort）；D：`run-r63-d-success.ps1`（R59成功adopt回归脚本改新目录）；repo副本`tools\compat-open-attach\run-r63-a-race.ps1`、`run-r63-bc-edge.ps1`、`run-r63-d-success.ps1` |
| 轻证据（repo，27文件/70,714B，无PNG/work） | `tools\compat-open-attach\evidence\library-r63\`：`Sunmeadow-r63-A-Race\`（11文件：summary/checks/events/confirm/hostlog/overlay-observation/first/later/failure-names/log-tab/close-confirm）；`Sunmeadow-r63-UnsafeAddress\`（2：summary.txt/uia-info.json）；`Sunmeadow-r63-PortZero\`（2：summary.txt/uia-info.json）；`Sunmeadow-r63-D-Success\`（8：summary.json/checks/events/host.log/uia-confirm/uia-overlay-open/uia-close-confirm等）；根`run-r63-a-console.txt`、`run-r63-b-unsafe-console.txt`、`run-r63-c-portzero-console.txt`、`run-r63-d-success-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r63-h18767-honesty\`（脚本/console/evidence/work隔离data/home/seed/userdata；当前无进程） |

## 2. 未验/限制（如实）

- A失败overlay仍不会自动消失（持续16s直到用户关闭），但默认运行页头图已直显`显式附加失败：未连接 CDP（详见日志或关闭工具栏）`，日志tab/hostlog仍有PID不存在原因，关闭确认新诚实文案，已验证；未再测失败×关闭分支（用关闭工具栏按钮）。
- B实际Chromium仍loopback-only监听（命令行为不安全地址0.0.0.0，H按命令行过滤；未验证真实远程可达性）；老H笼统Info已由新具体安全拒绝Info替代，已实读完整原文。
- C动态端口真实55830存在；H明确不猜测/不扫描/要求1..65535固定端口；未尝试连接随机端口。
- D为可选回归；脚本旧附带统计/运行翻译切换时序两项false不影响D头图/关闭确认/保活关键checks（CDP注入真实成功、overlay头图原成功文案、关闭确认原通用、overlay消失原Electron同pids仍alive）；真实OS数据未写；未逐像素目视，UIA/进程/几何/日志为客观证据；无产品异常/无自有残留/最终0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-attach-honesty-h18767-2026-12-24.md`；外部audit同副本`...\r63-h18767-honesty\electron-attach-honesty-h18767-2026-12-24.md` |
| 轻证据（repo，27文件/70,714B） | `tools\compat-open-attach\evidence\library-r63\`：`Sunmeadow-r63-A-Race\`、`Sunmeadow-r63-UnsafeAddress\`、`Sunmeadow-r63-PortZero\`、`Sunmeadow-r63-D-Success\`、4份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r63-h18767-honesty\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r63-a-race.ps1`、`run-r63-bc-edge.ps1`、`run-r63-d-success.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`与历史`CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\electron-attach-race-2026-12-24.md`（R58旧失败头图/关闭文案caveat）；`docs\evidence\electron-attach-edge-2026-12-24.md`（R57 unsafe/port0旧笼统Info）；`docs\evidence\open-then-attach-electron-h18766-failure-ux-2026-12-24.md`（R59关闭新文案/成功adopt）；R54-R56 Electron报告 |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121；SHA25671BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103 |
