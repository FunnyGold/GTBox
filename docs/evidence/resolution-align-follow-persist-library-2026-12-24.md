# Round42 独立复测：H1.87.58「对齐游戏分辨率」每游戏持久化/自动对齐/跟随宿主恢复（WOLF2.23）

## 0. 最终结论（WOLF核心链全部真实通过；UTW H1.87.58未由本代理跑）

- **WOLF2.23 変態兎頭巾，H1.87.58安装版，独立隔离data/home，5个真实H会话(s1–s5)全部验证通过**：
  1. **s1 手动对齐**：点悬浮`对齐游戏分辨率` → host **976×578** / HostArea **960×540** / game **960×540** 1:1；**持久主日志恰好新增1条** `已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`；`settings.json.EmbedResolutionModePerGame = {"f4fb2f3f77c06f7ac88dbc9969d388e2":"match"}`（该WOLF真实游戏Id）→**保存成功**。
  2. **s2 重启同data同游戏（不点击任何对齐/悬浮按钮）**：自动对齐已生效，启动pre即 **host976×578/area960×540/game960×540**；新日志 `[02:35:28] INFO 已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`（本次重启新增，非旧行）；settings仍`match`。关闭宿主gameGone585/hostGone675/mainFg676ms、appAliveTrue/回主窗/resid0。
  3. **s3 重启自动后再点悬浮`跟随宿主面板`**：点击actualName确认为`跟随宿主面板`；**恢复 host1280×860 / area1264×822 / game960×540（inside/centered True，本机WOLF固定960×540等比居中跟随）**；日志 `[02:35:52] INFO 已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。`；**settings该WOLF键被清除（`EmbedResolutionModePerGame={}`）**；关闭gameGone570/hostGone772/mainFg665ms/appAliveTrue/resid0。
  4. **s4 跟随状态重启同data同游戏**：**保持follow默认 host1280×860/area1264×822/game960×540，无自动对齐**；持久日志无本次重启新增align行（历史行末为02:35:45；下一次新行02:36:15是本步手动点击后才产生）；settings保持`{}`。
     随后同会话点`对齐游戏分辨率`重新恢复match：host976×578/area960×540/game960×540；新增日志 `[02:36:15] …1:1`；settings重新写回`{"f4fb…":"match"}`；关闭gameGone664/hostGone751/mainFg664ms/appAliveTrue/resid0。
  5. **s5 再次重启同data同游戏（不点击）**：自动对齐再次生效 host976×578/area960×540/game960×540；新日志 `[02:36:29] …1:1`；settings`match`。关闭gameGone586/hostGone680/mainFg680ms/appAliveTrue/回主窗/resid0。
- **产品功能无P0/P1**；全核心链真实运行时间02:27:32–02:36:35。**UTW H1.87.58（手动+重启自动）、另一游戏未设置默认follow（sOther）、动态重建窗口自动对齐、持久化跨重启外部查询/清除其它游戏均未由本代理在最终短测中完成**（详见§4）；UTW H1.87.57基线已另行通过（`open-then-attach-baseline-h18757-2026-12-24.md`）。
- 自动化注：s4“无自动”判断脚本标[0]是脚本把当日历史align行一并计数所致误报；**state证据s4重启pre host1280×860/area1264×822/game960×540 + 历史日志时间顺序（无02:36:0x auto行，首条新行02:36:15在点击后）+ settings已清空键**证明实际为follow无自动，非产品bug。s1后长链脚本曾在自动化flow-progress JSON序列化处卡住（已由lead清理自有进程），证据文件先写已保存；短脚本从s1同一data继续，真实产品设置持久生效；卡顿属本代理脚本，不是H。

## 1. 环境与方式

| 项 | 实际值 |
|---|---|
| H安装版 | `H:\Game\Other\GTBox\GTBox.exe`：FileVersion **1.87.58.0**，ProductVersion **1.87.58+ff7a326b531bab0676cc899267e0634f788e7998**，mtime 2026-12-24 02:22:04，SHA256 `BB010B499E4DA6A205B43D3063AA872630D3302D38B1BAF2471B585B3F8F5CC5` |
| 游戏 | 真实 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（WOLF2.23）直接由H启动，warm；无副本/无额外备份/未改存档/未写真实库/模板/真实H data |
| 隔离数据 | 外部 `r42-follow-persist\work\WOLF-v2\{data,home}` 同data/home贯穿s1–s5重启；H环境GTBOX_DATA_DIR/APPDATA/TEMP等独立；ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；library单条指向真实WOLF exe（generic）；settings文件持久化在隔离data；最终轮末work已清理，仅保留轻量证据 |
| 真实UI/测量 | 主窗真实UIA `注入运行`；WinAspect/WinProbe原生窗口物理rect/client、GetDpiForWindow(DIP)、HostArea(Win32 Static)物理rect、游戏子窗GetWindowRect/client/inside/centered/samePx；悬浮栏物理点GT展开→真实RealClick按钮UIA名称中心（Open快照保存`uia-overlay-open-*.json`）；主日志读取隔离`data\logs\gtbox-20261224.log`原文；每会话关闭宿主真实WM_CLOSE并记录gameGoneMs/hostGoneMs/mainForegroundMs/appAlive/residual；final GTBox=0/Game=0 |
| 脚本/证据 | 外部 `H:\File\DeepSeek\gtbox-audit-20261224\r42-follow-persist\`：`run-v2-short.ps1`（实际跑通核心链，含s1共用data续跑）、`run-v2-follow-persist.ps1`（长链，因自动化flow-progress JSON序列化卡住，未用于最终完整结果）、`v2-helpers.ps1`、`run-v2-wolf-console.txt`、`run-v2-short-console.txt`、`evidence\WOLF-v2\`（s1状态/settings/hostlog/UIA）、`evidence\WOLF-v2-short\`（s2–s5 states/settings/checks.txt/hostlogs）。**repo轻证据** `tools\compat-resolution-align\evidence\library-r42\`（45文件/198,130B：WOLF-v2 10文件 + WOLF-v2-short 34文件 + run-v2-short-console.txt；无work/大图）；repo脚本 `tools\compat-resolution-align\run-v2-follow-persist-short.ps1`、`v2-helpers.ps1`（`run-v2-follow-persist.ps1`长链仅外部保留） |

## 2. 真实会话数据（每步独立H/Game进程，同隔离data/home）

| 步骤/时间 | H PID / Game PID / 嵌入 | 启动或点击后几何/行为 | 日志/设置/关闭 |
|---|---|---|---|
| **s1** 02:27:32–(证据写至02:27:51；长链脚本随后卡住，lead于02:33清自有PID) | H**9228** / Game**3012**；nativeRef`0x50902` rect464,219,976×579 client960×540；嵌入t+1.27s host`0x402D6` child`0x50902` rect480,281,960×540 | pre host1280×860/area1264×822/game960×540；**真实点击`对齐游戏分辨率` clicked=True actual='对齐游戏分辨率'**→**host976×578/area960×540/game960×540**，inside/centered/samePx=True | 新增主日志恰1条 `[02:27:47] INFO 已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`；settings `{"f4fb2f3f77c06f7ac88dbc9969d388e2":"match"}`；未完成正常关闭（脚本卡后lead清理） |
| **s2** 02:35:17–02:35:35 | H**2256** / Game**16896**；嵌入t+4.97s host`0x150930` child`0xE036C` | **无任何点击**；启动pre即 **host976×578/area960×540/game960×540**（自动对齐成功） | 新日志 `[02:35:28] INFO 已对齐游戏分辨率…960×540 → 976×578 DIP…1:1`；settings仍match；关闭 host WM_CLOSE sent=True：**gameGone585/hostGone675/mainFg676ms，appAliveTrue/returnedTrue/resid[]** |
| **s3** 02:35:35–02:35:57 | H**19412** / Game**1908**；嵌入t+3.7s host`0x110948` child`0x1D013E` | 启动pre host976×578（自动match）→**点`跟随宿主面板` clicked=True actual='跟随宿主面板'**→**host1280×860/area1264×822/game960×540**，inside/centered True，samePx=False | 新日志 `[02:35:45] …已对齐…1:1`(auto)，`[02:35:52] INFO 已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。`；**settings键清空为`{}`**；关闭：**gameGone570/hostGone772/mainFg665ms，appAliveTrue/returnedTrue/resid[]** |
| **s4** 02:35:57–02:36:19 | H**10968** / Game**19676**；嵌入t+3.8s host`0x70888` child`0x70A68` | 启动pre **host1280×860/area1264×822/game960×540**（**follow重启默认，无自动**，samePx=False）；随后同会话真实点`对齐游戏分辨率`→**host976×578/area960×540/game960×540** | 重启阶段无新align行（历史最后02:35:45；下一条新行是02:36:15点击后）；点击后新日志 `[02:36:15] …1:1`，settings重新写回`{"f4fb…":"match"}`；关闭：**gameGone664/hostGone751/mainFg664ms，appAliveTrue/returnedTrue/resid[]** |
| **s5** 02:36:19–02:36:35 | H**2168** / Game**16680**；嵌入t+3.81s host`0x150992` child`0x80A12` | **无任何点击**；启动pre即 **host976×578/area960×540/game960×540**（第二次match重启自动对齐） | 新日志 `[02:36:29] INFO 已对齐游戏分辨率…960×540 → 976×578 DIP…1:1`；settings`match`；关闭：**gameGone586/hostGone680/mainFg680ms，appAliveTrue/returnedTrue/resid[]** |

- 五步共采集持久align主日志5条（每条对应一次真实操作/自动对齐；手动s1/s4各1，自动s2/s3/s5各1；无失败Warn/重复同操作多条）；全部格式含`已对齐游戏分辨率`、`960×540 → 976×578 DIP`、`面板960×540 DIP`、`1:1`。follow一条 `已切回跟随宿主面板`。
- 设置快照：s1 `EmbedResolutionModePerGame={"f4fb2f3f77c06f7ac88dbc9969d388e2":"match"}`；s2 match；s3 `{}`；s4-after-match-again match；s5 match。键为WOLF条目Id（`Get-GameId`真实exe路径MD5小写）；持久化写入隔离`settings.json`在真实重启后生效。
- 自动对齐发生在注入后嵌入/初始布局完成即生效：s2/s3/s5 在Start-Session settle读到pre即已976×578；s4 follow下pre维持1280×860。真实关闭观察均在同一H PID存活、回主窗、Game自行退出residual0（s2 585ms/s3 570/s4 664/s5 586ms gameGone）。
- 脚本`checks.txt`中s2/s3/s4-realign/s5为[1] PASS；`s4-restart-remains-follow-1280x860-no-auto`为[0]是脚本日志计数误报（把当日历史align行都计入）；原始state/settings/时序证明实际PASS（见§0）。

## 3. 主日志原文（隔离data\logs\gtbox-20261224.log；完整拷贝在evidence各hostlog-*.log）

```
[02:27:47] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1
[02:35:28] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1
[02:35:45] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1
[02:35:52] INFO  已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。
[02:36:15] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1
[02:36:29] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1
```

（其中02:27:47=s1手动；02:35:28=s2自动；02:35:45=s3自动；02:36:15=s4点击恢复match；02:36:29=s5自动；无其它对齐/失败行；H1.87.57时期缺失的主日志缺口在1.87.58 WOLF链已修复且每条操作/自动恰1条。）

## 4. 未验/限制（如实）

- **UTW H1.87.58**：本代理最终短测**未跑**（已向lead说明，若chona另有独立UTW结果由lead合并）；仅此前的 H1.87.57 UTW对齐基线通过（`resolution-align-library-h18757`/`open-then-attach-baseline...`），不把旧版结果当v2 UTW持久化/自动对齐验证。
- **另一游戏未设置默认follow（sOther）**：长链脚本在s1后自动化卡住，sOther未执行；本轮只验证同WOLF gameId match/follow键持久化/清除/重启行为；**跨游戏隔离键值（同settings保留WOLF match时UTW默认follow）未由本代理真机验证**；代码/设置结构为每游戏keyed，但需以后补测（sOther脚本已备外部长链，未成功完成）。
- **动态重建窗口后自动对齐**（`_hwndWatch.TryRecover`路径）未构造真机样本；未测冷启动、100%以外DPI、多显示器、真实鼠标拖拽、回主窗后同会话再次注入、同一会话反复切换match/follow多次（本轮s3一次follow、s4一次再match）；仅WOLF2.23 warm一个引擎；未人工目视截图，无像素判据（NoPixels=true；几何/日志/settings/状态JSON为准）。
- 自动对齐时机在嵌入完成/自动重排后（Start-Session settle内读到最终态）；未测量自动对齐事件相对嵌入完成的精确毫秒；未测启动时对齐失败/异常恢复（无失败样本）。
- 自动化脚本问题（非产品）：长链 `run-v2-follow-persist.ps1` 在s1后保存flow-progress JSON时卡住（同类PowerShell重对象序列化问题），lead清理了自有H/Game；改为短脚本从已落盘data继续完成s2–s5并逐状态保存；s4日志计数误报[0]已据原始证据更正；**均不在产品功能上记失败**。最终系统GTBox=0/Game=0；隔离work已清理，仅外部及repo轻证据保留。

## 5. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-follow-persist-library-2026-12-24.md`；外部副本 `...\r42-follow-persist\resolution-align-follow-persist-library-2026-12-24.md` |
| 轻量证据（repo，45文件/198,130B） | `tools\compat-resolution-align\evidence\library-r42\`：`WOLF-v2\{state-s1-pre/match.json,settings-s1-after-match.json,hostlog-s1-after-align-gtbox-20261224.log,uia-overlay-open-s1-align.json,flow-begin.json,hostlog-before-click}`；`WOLF-v2-short\{state-s2-pre/auto,state-s3-auto/follow,state-s4-follow-restart/match-again,state-s5-auto,settings-s2..s5,hostlog-s2..s5,checks.txt,...}`；`run-v2-short-console.txt`（全事件/数字/关闭观察）；无work/大图 |
| 外部审计根 | `H:\File\DeepSeek\gtbox-audit-20261224\r42-follow-persist\{run-v2-short.ps1,run-v2-short-console.txt,run-v2-follow-persist.ps1,run-v2-wolf-console.txt,v2-helpers.ps1,evidence\WOLF-v2,evidence\WOLF-v2-short}`（work已清） |
| Repo脚本 | `tools\compat-resolution-align\run-v2-follow-persist-short.ps1`（实际跑s2–s5；需同目录v2-helpers.ps1）、`tools\compat-resolution-align\v2-helpers.ps1`；长链脚本仅外部保留（未在最终结果使用） |
| 前序证据 | `docs\evidence\resolution-align-library-h18757-2026-12-24.md`（H1.87.57 WOLF×3/UTW×2对齐基线，无持久化/自动/主日志）；`docs\evidence\open-then-attach-baseline-h18757-2026-12-24.md`（需求②预启动接管基线）；`docs\evidence\resolution-align-follow-persist-2026-12-24.md`（chona实现/selftest/Debug，非本代理） |
| H版本 | FileVersion1.87.58.0；prod1.87.58+ff7a326b531bab0676cc899267e0634f788e7998；SHA256 BB010B499E4DA6A205B43D3063AA872630D3302D38B1BAF2471B585B3F8F5CC5 |

## 6. 后续轻摘要更正（02:41，lead确认）

原始脚本 WOLF-v2-short\checks.txt 保留原样（其中 s4 行为脚本累计日志误报）；已另加 checks-corrected.txt（同处 repo evidence\library-r42 与外部 audit）：按s4启动时间02:36:00及日志时间戳/前后增量，s4重启无新增自动对齐（历史行仅02:27:47 s1/02:35:28 s2/02:35:45 s3；首条新行02:36:15是手动再点对齐后产生），settings重启前为{}、geometry1280×860/1264×822/960×540；**s1/s2/s3/s4/s5实际全部PASS**（轻摘要更正，不改原始证据）。
