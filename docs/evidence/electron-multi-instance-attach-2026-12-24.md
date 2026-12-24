# Round66 发布版 H1.87.67 Electron 双实例显式附加边界：两独立实例(9444/9445)确认列两候选、只注入第一个、第二个同PID未注入仍alive、断开两树均alive、H退出两树仍活、清理残0

## 0. 结论（最终修正轮全部7项checks=True PASS；无产品异常；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；隔离GTBox data/home+历史seed+APPDATA/HOME/TEMP audit；两Electron各独立audit user-data-dir，去ELECTRON_RUN_AS_NODE；只操作/清理自有两实例树和H；真实OS AppData未写。
- **最终修正轮（12:40:07–12:40:41）**：
  - **两独立实例均真实带固定端口启动并出主窗口/app页面**：
    - **实例1**：root PID**8296**，`--remote-debugging-port=9444 --user-data-dir=<audit userdata-9444>`，窗口**0x20CD6** title`Sunmeadow Ranch` rect160,90,1600×900 visible=True，页面`app://game/game.html?campaign=sunmeadow-ranch`，pageTitle`Sunmeadow Ranch`；
    - **实例2**：root PID**20688**，`--remote-debugging-port=9445 --user-data-dir=<audit userdata-9445>`，窗口**0xBE099E** title`Sunmeadow Ranch` rect160,90,1600×900 visible=True，页面同`app://game/game.html?campaign=sunmeadow-ranch`，pageTitle`Sunmeadow Ranch`；两实例串行启动（等第一实例真正窗口后1.3s再启第二）。
    - 两实例树pidsBefore=`[6140,8296,10404,20688,24444,25336,25400,25424]`（含两root及子进程）；H PID**19592** main0x260BB2。
  - **H点`附加运行…`→确认框（title GTBox）列出两候选并声明只附第一个其余保持运行**：
    - 原文节选：`检测到正在运行且带调试端口的 Electron 游戏（将附加第一个候选，其余保持运行）：`
    - **`1. PID 8296 · 端口 9444 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch · 启动于 12:40:12`**
    - **`2. PID 20688 · 端口 9445 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch · 启动于 12:40:14`**
    - 并含只连接本地调试端口注入/不嵌入/不重写/不启动新进程/断开不结束等安全说明；`mentionsKeep=True hasBothPids=True hasBothPorts=True confirmOk=True`。解析第一候选=PID8296/端口9444/页面app://…。
  - **点确定只附第一候选**：`确定=True`（解析 first PID8296 port9444）；overlay经等待`运行时翻译：开（点击关闭）`（ready-wait ms=384 readyHit=True；ready actions=`运行时翻译：开（点击关闭） | 运行时统计 | 断开附加 | 关闭工具栏`）；overlay names头图=`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件）`，含`断开附加`/`关闭工具栏`，**不含结束游戏**。
    - **firstCDP（9444，实例1）**：`hasGtbox=object, statsFn=function, enabled=true, installed=true, hits=12, sentenceHits=1, uiHits=1, looked=213, dictType=object, dictSize=12, title=Sunmeadow Ranch`（只第一实例注入成功，enabled/installed/hits>0/dict12）。
    - **secondCDP（9445，实例2）**：`hasGtbox=undefined, statsFn=undefined, enabled=null, installed=null, hits=null, dictSize=0, type=object(empty), title=Sunmeadow Ranch` → **第二实例未被注入**（未出现`__gtbox`）。
    - H主host.log唯一attach行：`[12:40:27] INFO 显式附加已运行 Electron：Sunmeadow Ranch（PID 8296，端口 9444，页面 app://game/game.html?campaign=sunmeadow-ranch）；仅连接本地 CDP 注入运行时译文，不嵌入/不启动/不写回，断开附加不结束游戏。`→只连接第一PID/端口。
    - **第二实例保持原PID20688/其窗口visible=True/其root与进程树alive**；pidsAfterAttach=`[6140,8296,10404,20688,24444,25336,25400,25424]` 与before完全一致、**无新Electron**；两root/window均alive/visible；H alive/Responding。
  - **真实点overlay`断开附加`→确认是(Y)**：脚本Invoke不可用后RealClick成功（attempt=1 viaRealClick=True）；确认标准MessageBox（mbYes=True）原文`是(Y) || 否(N) || 只断开 CDP / 停止运行时翻译，不会结束你已经打开的游戏。确定断开附加吗？`→点`是(Y)`成功→**overlayGoneMs=533ms、overlay已消失；H alive/Responding/mainVisible**；**两实例进程树均仍alive：pidsAfterDisc=与before完全相同`[6140,8296,10404,20688,24444,25336,25400,25424]`，root1 8296/root2 20688均alive，两窗口visible=True，无新Electron**。
  - **H退出后两实例仍alive**：cleanup H PID19592后`afterHExitPids=与before完全相同`、root1/root2均alive/两窗口visible=True。
  - **仅清理自有两树+H**：taskkill root20688/root8296 `/T /F`→`finalGtbox=[] / finalElectron=[]`；当前GTBox=0/Sunmeadow=0，无孤儿/残留。全部7项checks=True。
- **尝试过程/脚本问题如实记录（非产品异常）**：
  - **Attempt1**（12:32:07–12:33:24）：脚本复用了会阻塞较久的WinAspect AllOfPid等待，第一实例9444初始化极慢/窗口晚到（userdata-9444实际12:33:33后才写、DevTools后到），脚本40s等待报错；当时root变量未赋值导致finally未清到自有Electron root（残留由lead清理）；当前0。**非产品双实例互斥/崩溃证据（第二实例尚未启动）**；evidence保存`R66-Attempt1-Failed`。
  - **Attempt2**（12:37:21–12:38:08）：两实例已成功独立出窗口（root22264@9444/root23376@9445，两窗两页）；确认列两候选并只附第一；firstCDP成功hits12。但**secondCDP探针只等420ms返回`CDP_ERR:no response`（脚本探测超时，非注入异常）**；脚本当时没等overlay ready就在`运行时翻译：尚未就绪`时点断开附加，日志`mbYes=False/overlayGone=False`。事后修正：第二探针重试3×1.1s、先等overlay动作`运行时翻译：开`/日志注入后再断开、断开点击Invoke/RealClick回退+扫描H窗口；**最终修正轮secondCDP实际返回hasGtbox=undefined（未注入），等待ready后断开正常533ms。** Attempt2的`mbFalse`未能单独复现归因为产品按钮bug（脚本探测超时/未ready/点击时序问题共同导致；未直接再测“未ready瞬间”），不报chona bug；如实保留`R66-Attempt2-AnomalyProbe`供查。最终结论以修正轮为准。
- **未发现产品bug**：确认列两候选且只附第一；第二未被注入、未被结束；断开后两实例均alive同PID窗口可见；H退出两树仍活；清理残0。产品要求全部满足。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe；两个自有实例各自audit user-data-dir（userdata-9444/9445）+独立固定port9444/9445；H隔离data/home+seed+APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP audit；去ELECTRON_RUN_AS_NODE；仅自有H/两树清理；未改真实OS数据/存档 |
| 脚本 | 外部`r66-electron-multi\run-r66-multi.ps1`（小txt输出无大Save-Json收尾；串行启动两实例、轮询MainWindowHandle/Title最长75s、登记自有root保证finally清理、H确认解析两候选、CDP只读探针第一/第二、等待overlay ready、真实断开+确认、H退出后验两树、清理）；repo副本`tools\compat-open-attach\run-r66-multi.ps1` |
| 轻证据（repo，24文件/38,596B，无PNG/work） | `tools\compat-open-attach\evidence\library-r66\`：`R66-Success\`（10文件：summary.txt/checks.txt/events.log/confirm.txt/overlay-open.txt/overlay-ready-names.txt/cdp-first.txt/hostlog-attach.txt/disconnect-confirm.txt/host.log）；`R66-Attempt1-Failed\`（3）；`R66-Attempt2-AnomalyProbe\`（9）；根`run-r66-console.txt`、`run-r66-attempt1-console.txt`、`run-r66-attempt2-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r66-electron-multi\`（script/console/evidence含attempt1/attempt2/final/work隔离data/home/两个userdata；当前无进程） |

## 2. 未验/限制（如实）

- Attempt2“尚未就绪时点断开附加无确认”现象未单独分离复测；最终证据是等待`运行时翻译：开`后断开正常533ms。结合第二探针原始超时/点击fallback，不足以断言产品按钮在not-ready瞬间失效；作为脚本/时序问题如实记录，不宣称产品bug（亦未修改产品）。
- 第二实例未注入由本轮第二次CDP探针实际返回`hasGtbox=undefined,dictSize=0`证实（探针重试3×1.1s）；未做更长时间/更多实例（>2）；两实例各自固定端口不同、独立user-data；未测同port多进程/Steam场景；未人工逐像素目视；无产品异常/无自有残留。
- 清理：Attempt1残留由lead/本代理job_kill后确认0；Attempt2清理后当前0；最终轮finally清自有两root /T /F并确认final空。所有证据小txt/console；无PNG。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-multi-instance-attach-2026-12-24.md`；外部audit同副本`...\r66-electron-multi\electron-multi-instance-attach-2026-12-24.md` |
| 轻证据（repo，24文件/38,596B） | `tools\compat-open-attach\evidence\library-r66\`：`R66-Success\`、`R66-Attempt1-Failed\`、`R66-Attempt2-AnomalyProbe\`、3份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r66-electron-multi\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r66-multi.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`与历史`CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\electron-attach-honesty-h18767-2026-12-24.md`（R63）；`docs\evidence\h18767-final-regression-2026-12-24.md`（R64）；`docs\evidence\resolution-align-oversized-2026-12-24.md`（R65）；R54/R59 Electron adopt |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
