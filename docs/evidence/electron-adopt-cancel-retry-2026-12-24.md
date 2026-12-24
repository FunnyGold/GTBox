# Round67 发布版 H1.87.67 Electron显式附加确认框「取消」不杀/可再附加边界：RealClick取消→无overlay/无CDP注入/无成功日志/原树同PIDs alive→同H再次附加确定成功→断开保活→H退出仍活→残0

## 0. 结论（最终clean轮全部7项checks=True PASS，无产品异常；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏/存档/无Steam；隔离GTBox data/home+历史seed+APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP audit；Electron audit `--user-data-dir=<work\userdata-9444>`、去`ELECTRON_RUN_AS_NODE`；只操作/清理自有root树和H；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍`2026-12-22 20:25:36`未变。
- **最终clean轮（12:50:31–12:51:04）**：
  1. **预启动真实Sunmeadow**：root **PID9756**，args `--remote-debugging-port=9444 --user-data-dir="...userdata-9444"`；窗口 **0x430B9E** title`Sunmeadow Ranch` rect160,90,1600×900 visible=True；页面`app://game/game.html?campaign=sunmeadow-ranch` pageTitle`Sunmeadow Ranch`；自有进程树pidsBefore=`[9756,12824,23708,25596]`；H PID**24096**。
     - 附加前只读CDP：`hasGtbox=undefined, statsFn=undefined, enabled=null, installed=null, hits=null, dictSize=0, title=Sunmeadow Ranch`（初始无注入）。
  2. **H点`附加运行…`→确认框（ThemedDialog title GTBox）**：列出`1. PID 9756 · 端口 9444 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch · 启动于 12:50:36`，含`只连接本地调试端口注入运行时译文（可开关），不嵌入窗口、不重写游戏文件、不启动新进程；断开附加不会结束你已经打开的游戏`及格能力/页面固定等说明；`hasPID=True hasPort=True hasPage=True hasCapability=True`。
     - **真实RealClick`取消`**：ActivateWindow确认框+真实物理点击取消按钮，记录`RealClick 确认框取消=True at=226ms`；确认框关闭`dialogGone=True`（cancelGoneMs=548）。
  3. **取消后检查（等待约950ms+CDP重试）**：
     - **无overlay**：`overlayVisible=False`；**无host/加载窗**：`hostLoadingWins=[]`；
     - **无新Electron，不杀/不误杀原实例**：`pidsAfterCancel=[9756,12824,23708,25596]` 与before完全相同、new=[]、rootAlive=True、窗口visible=True；
     - **H alive/Responding/mainVisible**：`HAlive=True HResponding=True`（主窗可见）；无crash；
     - **无CDP注入**：取消后只读CDP探针实测`hasGtbox=undefined, statsFn=undefined, dictSize=0, title=Sunmeadow Ranch`（与取消前一致）；
     - **无成功附加/无失败日志**：H主日志只有列表提示行（`successAttachLogCount=0`、`warnAttachLogCount=0`；无`已显式附加/显式附加已运行 Electron：/附加失败`）；`hostlog-after-cancel.txt`保存。
  4. **同一H再次点`附加运行…`→确认框仍列PID9756/端口9444/app页面→确定True**：
     - overlay出现并等ready：`readyHit=True readyMs=2651ms`；动作原文=`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件） | 运行时翻译：开（点击关闭） | 运行时统计 | 断开附加 | 关闭工具栏`（含断开附加，不含结束游戏）；
     - CDP探针：`hasGtbox=object, statsFn=function, enabled=true, installed=true, hits=11, sentenceHits=2, uiHits=2, looked=422, dictSize=12, title=Sunmeadow Ranch`（installed+enabled、hits>0、dict12）；
     - H主日志成功行：`[12:50:53] INFO 显式附加已运行 Electron：Sunmeadow Ranch（PID 9756，端口 9444，页面 app://game/game.html?campaign=sunmeadow-ranch）；仅连接本地 CDP 注入运行时译文，不嵌入/不启动/不写回，断开附加不结束游戏。`（同root PID9756/端口9444，`sameLogPid=True`）；
     - pidsAfterRetry=`[9756,12824,23708,25596]` 同before/无新、rootAliveTrue/窗口visibleTrue、HAliveTrue/HRespondingTrue。
  5. **真实点overlay`断开附加`（RealClick）→标准MessageBox#32770`是(Y)/否(N)`**原文`只断开 CDP / 停止运行时翻译，不会结束你已经打开的游戏。确定断开附加吗？`→真实点`是(Y)`True→**overlayGoneMs=532ms、overlay消失**；原实例pidsAfterDisc=`[9756,12824,23708,25596]` 同before、rootAliveTrue、窗口visibleTrue、无新Electron；H AliveTrue/RespondingTrue/mainVisibleTrue。
  6. **H退出后原实例仍alive**：cleanup H PID24096后`pidsAfterHExit=[9756,12824,23708,25596]`同before、rootAliveTrue、窗口visibleTrue；随后仅对自有root9756 `/T /F`清理→`finalGtbox=[] / finalElectron=[]`；当前GTBox=0/Sunmeadow=0，无孤儿/残留。
- **未发现产品bug**：取消不杀/无overlay/无加载窗/无CDP注入/无成功日志；同一H取消后再次附加成功（同root PID/窗口/page、overlay ready/CDP hits11 dict12/H日志同PID）；断开只断CDP不杀原实例且overlay快关；H退出原实例仍活；清理残0。全部要求PASS。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe；预启动带port9444+audit user-data-dir；H隔离data/home+seed+APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP audit；去ELECTRON_RUN_AS_NODE；只清自有root树/H；真实OS数据/存档未写 |
| 脚本 | 外部`r67-electron-cancel\run-r67-cancel-retry.ps1`（短小txt输出，无大Save-Json收尾；预登记自有root并finally仅清该root `/T /F`+H；预启动root等待MainWindowHandle/Title轮询；真实RealClick取消；取消后CDP重试探针；同一H重试附加+等overlay ready；真实断开附加+是(Y)；H退出后验原树仍alive）；repo副本`tools\compat-open-attach\run-r67-cancel-retry.ps1` |
| 轻证据（repo，14文件/32,150B，无PNG/work） | `tools\compat-open-attach\evidence\library-r67\Sunmeadow-r67-cancel-retry\`：summary.txt、checks.txt、events.log、events-precleanup.txt、confirm-cancel.txt、confirm-retry.txt、cdp-before-attach.txt、cdp-after-cancel.txt、cdp-after-retry.txt、hostlog-after-cancel.txt、hostlog-after-retry.txt、overlay-open-retry.txt、disconnect-confirm.txt；根`run-r67-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r67-electron-cancel\`（脚本/console/evidence/work隔离data/home/seed/userdata；当前无进程） |

## 2. 过程脚本问题/未验（如实）

- 首轮脚本运行时漏定义`Wait-TopWindow`（脚本错误，已补定义重跑；产品当时已真实取消成功、无异常）；第二轮脚本after-cancel CDP单次仅900ms返回`CDP_ERR:no response`、且ready检测未先把compact overlay展开导致两项checks False（`after-cancel-no-CDP-injection...`/`retry...readyHit`）；**修正为取消后CDP探针最多5×1.1s重试、retry循环先展开compact overlay再读names**——最终clean轮afterCancelCDP实测`hasGtbox=undefined,dictSize=0`、readyHit=True/readyMs2651、7/7全True。两轮失败均为脚本探测/时序问题，非产品；报告/证据取最终clean轮。
- 未验：取消用真实RealClick按钮（非Esc）；未测取消后立即再附加无等待的极限race/多实例/其它Electron样本；未人工逐像素目视；H日志仅主日志，无overlay日志tab读取本轮（CDP/UI动作已客观证明）；无产品异常/无自有残留。
- 最终clean轮证据目录覆盖保留（同tag）；尝试轮纯脚本问题已如实记；当前0，真实OS AppData mtime仍2026-12-22 20:25:36。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-adopt-cancel-retry-2026-12-24.md`；外部audit同副本`...\r67-electron-cancel\electron-adopt-cancel-retry-2026-12-24.md` |
| 轻证据（repo，14文件/32,150B） | `tools\compat-open-attach\evidence\library-r67\Sunmeadow-r67-cancel-retry\`+根`run-r67-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r67-electron-cancel\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r67-cancel-retry.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`与历史`CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\electron-multi-instance-attach-2026-12-24.md`（R66双实例）；`docs\evidence\electron-attach-honesty-h18767-2026-12-24.md`（R63）；`docs\evidence\h18767-final-regression-2026-12-24.md`（R64）；`docs\evidence\open-then-attach-electron-h18766-failure-ux-2026-12-24.md`（R59） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
