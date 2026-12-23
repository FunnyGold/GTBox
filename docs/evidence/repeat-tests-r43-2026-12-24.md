# Round43 多遍重复真实测试（H1.87.58，WOLF2.23 + UTW库洛）

## 0. 结论（批A全部完成；无产品功能P0/P1；UTW一个即时跟随几何已由lead/chona确认设计预期）

- **被测版本**：H安装版 **1.87.58.0**，ProductVersion **1.87.58+ff7a326b531bab0676cc899267e0634f788e7998**，mtime 2026-12-24 02:22:04，SHA256 `BB010B499E4DA6A205B43D3063AA872630D3302D38B1BAF2471B585B3F8F5CC5`（所有轮次启动时计算记录）。
- **多遍重复结果（全部真实安装H+真实游戏直接运行，无副本/无额外备份/不改存档/未写真实库/模板/真实H data/无Steam；独立data/home外部audit）**：
  1. **UTW库洛 R42闭环（fresh data/home，H1.87.58）—完成3会话**：手动对齐→**主日志Δ=1**→关闭；重启同data**无点击自动对齐，新日志Δ=1**；点`跟随宿主面板`→mode清键`{}`+follow主日志；重启同data→**默认follow 1280×860/area1264×822/game1264×686，无新增auto日志**。真实PASS（3关闭均appAliveTrue/回主窗/resid0）。点跟随的**即时几何保持1536×863/area1520×825/game1520×825**（未立刻缩回1280×860）经lead/chona确认为设计：当前宿主≥1280×860保留原尺寸，仅<1280×860时重置；mode已清+重启默认follow证明功能生效——脚本此项`utw-s2-follow...`原始checks[0]为预期不一致非产品失败，详见§2.3。
  2. **预启动接管基线额外轮（H1.87.58）**：**WOLF-r2**与**UTW-r2**各1轮全部成功：真实先打开→H注入运行接管原PID/原HWND，无新游戏进程；悬浮GT可见，展开按钮含`对齐游戏分辨率/强制重排/脱离窗口/重新嵌入`（面板另出现新`跟随宿主面板`）；对齐1:1；强制重排后再对齐；脱离后原游戏alive顶层；重新嵌入+再对齐；关闭宿主不杀原游戏、恢复独立顶层窗口、H主窗前台；两轮均**6/6 checks True/completed**。
  3. **WOLF R42新独立data第二遍完整链（fresh data/home）—s1–s5全PASS**：s1手动对齐976×578+主日志Δ=1+mode match→s2重启无点击自动976×578+新日志Δ=1→s3自动后点跟随恢复1280×860/mode清键`{}`+follow日志→s4重启保持follow 1280×860**新增autoΔ=0**→同会话再点对齐恢复976×578/mode match+新日志→s5重启无点击自动976×578+新日志Δ=1。**6项checks全部[1]（含s4无自动为真实按会话delta=0，上次误报已不存在）**；每步关闭appAliveTrue/回主窗/resid0。
- 证据：repo `tools\compat-resolution-align\evidence\repeat-r43\`（**117文件 / 562,081B**：UTW-v2-short 30文件、WOLF-v2-repeat2 47文件、open-attach WOLF-r2/UTW-r2 36文件、4份console；无work/大PNG）；外部audit `H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\`；当前GTBox=0/Game=0/UTW=0。

## 1. 环境与独立隔离

| 项 | 实际值 |
|---|---|
| H | 见§0版本/hash；真实UI（UIA/WinProbe/WinAspect/物理点击/真实WM_CLOSE）；未改产品/源/版本/其它代理文件 |
| 游戏 | WOLF：`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（2.23）；UTW：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`。均直接运行真实exe，无副本/无额外备份/未编辑存档；启动前无GTBox/同游戏占用，逐轮串行一次一个H |
| 独立data/home | 外部 `r43-repeat-tests\work\...`：UTW-v2-short（fresh）、WOLF-v2-repeat2（fresh）、open-attach\work\WOLF-r2、open-attach\work\UTW-r2（每轮fresh）；settings ProviderId=echo/不联网/AutoBackupBeforePatch=false；library单条真实exe（generic）；GTBOX_DATA_DIR/APPDATA/TEMP独立；各轮末work清理；settings/日志/states轻量拷贝到evidence |
| 脚本 | 外部/内部：`run-v2-utw-short.ps1`（UTW R42三会话短链，逐状态保存）、`run-v2-wolf-full.ps1`（WOLF R42 fresh第二遍完整五会话）、`run-open-attach-r42.ps1`（预启动接管；已修finally重序列化与overlay UIA竞态）、`v2-helpers.ps1`；repo副本 `tools\compat-resolution-align\run-v2-utw-short-r43.ps1`、`run-v2-wolf-full-r43.ps1`（原`run-v2-follow-persist-short.ps1`/`v2-helpers.ps1`已有） |
| 证据 | repo `tools\compat-resolution-align\evidence\repeat-r43\`：`UTW-v2-short\{checks.txt, settings-s1-after-match.json, settings-s2-auto.json, settings-s2-after-follow.json, state-*.json, hostlog-*.log, uia-host-*.json, ...}`；`WOLF-v2-repeat2\{checks.txt, settings-s1..s5, state-*, hostlog-*, uia-host-*, ...}`；`open-attach\WOLF-r2\`、`open-attach\UTW-r2\{summary.json,events.log,UIA/hostlog}`；根`run-v2-utw-short-console.txt`、`run-v2-wolf-repeat2-console.txt`、`run-wolf-r2-console.txt`、`run-utw-r2-console.txt`；外部audit保留完整输出，work已清 |

## 2. H1.87.58 UTW库洛 R42手动/自动/follow闭环（fresh data/home，02:51:23–02:52:40）

**隔离data** `r43-repeat-tests\work\UTW-v2-short\data`；UTW gameId `eb06fbc1376da470e1688b3abaf9dff7`。

### 2.1 s1 手动对齐（H PID18952 / UTW PID19012）
- 02:51:28 UIA点击注入运行=True；02:51:32 nativeRef全屏顶层`0xB081E` rect0,0,1920×1080 client1920×1080；02:51:36.556 嵌入完成t+8.42s host`0x190956` child`0xB081E` pid19012；pre host1280×860/area1264×822/game1264×686。
- 02:51:45 真实点`对齐游戏分辨率` clicked=True actual='对齐游戏分辨率' → **对齐后host1536×863（物理=DIP @DPI96）/HostArea1520×825/game1520×825，inside/centered/samePx=True；1:1（有效降级客户区）**。
- **主日志Δ=1**：`[02:51:45] INFO 已对齐游戏分辨率：游戏 1520×825 → 宿主窗口 1536×863 DIP，面板 1520×825 DIP（实际 1520×825px），1:1`。
- settings `EmbedResolutionModePerGame = {"eb06fbc1376da470e1688b3abaf9dff7":"match"}`（UTW gameId）；关闭宿主真实WM_CLOSE：**gameGone2690/hostGone2886/mainForeground2791ms，appAliveTrue/returnedTrue/resid[]**。

### 2.2 s2 重启同data无点击自动（H PID3160 / UTW PID3720）
- 02:51:56 UIA注入=True；嵌入完成t+7.67s host`0xC08E0` child`0x808C8` pid3720；**pre即host1536×863/area1520×825/game1520×825 inside/centered/samePx=True（无任何对齐/悬浮点击）**。
- **新增主日志Δ=1**：`[02:52:05] INFO 已对齐游戏分辨率：游戏 1520×825 → 宿主窗口 1536×863 DIP，面板 1520×825 DIP（实际 1520×825px），1:1`（前有s1 02:51:45；累计2条对应两次操作/自动各1）；settings仍`match`。**自动对齐PASS**。关闭**gameGone2750/hostGone2845/mainForeground2845ms，appAliveTrue/returnedTrue/resid[]**。

### 2.3 s2 点`跟随宿主面板`（H3160会话内）与设计确认
- 02:52:12 真实点`跟随宿主面板` clicked=True actual='跟随宿主面板'；**settings该UTW键清空 `{}`**；follow主日志：`[02:52:12] INFO 已切回跟随宿主面板：宿主窗口 1536×863 DIP，游戏等比跟随面板。`
- **即时几何观察**：点击后仍 `host1536×863 / HostArea1520×825 / game1520×825`，未立刻缩回1280×860；脚本原check `utw-s2-follow-restores-1280x860-and-clears-mode` 按1280×860预期判[0]。
- **lead/chona已确认非产品bug**：`RestoreFollowHostPanel`只在当前宿主窗口<1280×860时重置1280×860；当前≥1280×860保留当前尺寸（UTW 1536×863≥→保留），仅恢复min并ResizeSessionToHost；mode清键成功、follow日志正确；重启后s3默认1280×860/1264×686无自动实证follow生效。报告作为**即时几何设计说明/体验观察**记录，不计失败；原始checks.txt保留[0]以示透明，另见`UTW-v2-short\checks-corrected.txt`。关闭同宿主**gameGone2750/hostGone2845/mainForeground2845ms，appAliveTrue/resid[]**。

### 2.4 s3 再重启同data→默认follow无自动（H PID20372 / UTW PID14104）
- 02:52:24 UIA注入=True；嵌入完成t+7.11s host`0x13095E` child`0x1208CE` pid14104；**pre host1280×860 / area1264×822 / game1264×686（默认follow）**。
- **无新增自动align**：累计alignCount=2，最后一条仍02:52:05；s3 base→after Δ=0；mode `{}`无新增自动；**PASS**。关闭**gameGone2773/hostGone2957/mainForeground2866ms，appAliveTrue/returnedTrue/resid[]**。
- UTW三项有效测试：手动对齐PASS、重启自动PASS、重启follow默认无自动PASS；即时follow几何按设计说明记录。

## 3. H1.87.58 预启动接管基线额外轮（真实先打开→H注入接管）

| 轮次/时间 | 预启动真实游戏（直接exe） | H/接管 | 悬浮按钮/对齐 | 脱离/重嵌 | 关闭宿主不杀/残0 | checks |
|---|---|---|---|---|---|---|
| **WOLF-r2** 02:53:43–02:54:21 | **Game PID20424** hwnd`0x24094C` rect464,219,976×579 client960×540；pidSnapshots全程仅20424 | H**2448**主窗`0x16036C`；UIA注入True时仅20424；host`0xB08A6`出现t+0.49s；**嵌入t+0.63s同PID20424/同hwnd`0x24094C` child rect480,281,960×540**，无新Game | 悬浮GT可见rect1514,194,64×44；展开四按钮`对齐游戏分辨率,强制重排,脱离窗口,重新嵌入`（另见跟随）；点对齐→**host976×578/area960×540/game960×540** inside/centered/samePxTrue；强制重排+再对齐True | 脱离后Game20424 alive=True topWindows1；重新嵌入+再对齐True | **hostGoneMs380/mainForeground380ms**，原Game20424 alive=True，顶层恢复`0x24094C` rect**80,80,960,540**；appAliveTrue；cleanup后0 | **6/6 True completed** |
| **UTW-r2** 02:54:23–02:55:08 | **UTW PID15872** hwnd`0x809FA` rect0,0,1920×1080 client1920×1080；pidSnapshots全程仅15872 | H**7140**主窗`0xF087E`；UIA注入True时仅15872；host`0xB099A`出现t+0.65s；**嵌入t+0.8s同PID15872/同hwnd`0x809FA` child rect520,248,1536,864**，无新UTW | 悬浮GT可见rect1514,194,64×44；展开四按钮同；点对齐→**host1536×863/area1520×825/game1520×825** inside/centered/samePxTrue；强制重排+再对齐True | 脱离后Game15872 alive=True topWindows1；重嵌+再对齐True | **hostGoneMs302/mainForeground211ms**，原UTW15872 alive=True，顶层恢复`0x809FA` title`UTW_Gothic  ` rect**80,80,1520,825**；appAliveTrue；cleanup后0 | **6/6 True completed** |

- 两轮均为H1.87.58安装版+独立data/home（外部`r43-repeat-tests\open-attach\work\<Engine>-r2`）；不点「结束游戏」（adopted Stop(true)孤儿隐藏窗风险仍留待显式附加入口修复后另测）；预启动原游戏在关闭宿主后均保持alive并恢复独立顶层，未被误杀；全部最终残0。
- 这两轮与Round42基线（H1.87.57 WOLF-r1/UTW-r1）合计：WOLF预启动接管已2轮不同版本各PASS；UTW同样2轮各PASS；H1.87.58两轮均原样落盘summary/events/UIA/hostlog（非重构）。

## 4. H1.87.58 WOLF R42新独立data第二遍完整链（fresh data/home，02:56:13–02:57:43）

**隔离data** `r43-repeat-tests\work\WOLF-v2-repeat2\data`；WOLF gameId `f4fb2f3f77c06f7ac88dbc9969d388e2`；所有s1–s5新H/新Game进程、同data/home。**checks.txt 6项全[1]**。

| 步骤/时间 | H PID / Game PID / 嵌入 | 启动或点击后关键结果 | 日志Δ/设置/关闭 |
|---|---|---|---|
| **s1手动** 02:56:13–02:56:32 | H**19636**/Game**12972**，nativeRef`0xC08AC` rect464,219,976×579 client960×540；嵌入t+1.23s host`0x14099C` child`0xC08AC` | pre host1280×860/area1264×822/game960×540；点`对齐游戏分辨率` actualName正确→**host976×578/area960×540/game960×540** 1:1，inside/centered/samePxTrue | **主日志Δ=1** `[02:56:27] INFO 已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`；mode `{"f4fb2f3f77c06f7ac88dbc9969d388e2":"match"}`；关闭**gameGone770/hostGone954/mainForeground956ms，appAliveTrue/resid[]** |
| **s2重启自动** 02:56:32–02:56:47 | H**11064**/Game**13592**；嵌入t+3.8s host`0x2508B2` child`0xC0944` | **无点击**；pre即host976×578/area960×540/game960×540 | **新日志Δ=1** `[02:56:41] …1:1`；mode仍match；关闭**577/764/676ms，appAliveTrue/resid[]** |
| **s3自动→跟随** 02:56:47–02:57:07 | H**11548**/Game**6996**；嵌入t+1.02s host`0xF02D6` child`0xF097A` | 启动pre自动host976×578；点`跟随宿主面板` actualName正确→**host1280×860/area1264×822/game960×540 inside/centered True samePxFalse** | 自动新日志Δ=1；follow日志`[02:57:01] INFO 已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。`；**mode清键`{}`**；关闭**678/770/770ms，appAliveTrue/resid[]** |
| **s4 follow重启+再match** 02:57:06–02:57:28 | H**4588**/Game**20148**；嵌入t+3.94s host`0x1C087C` child`0xF08AC` | pre **host1280×860/area1264×822/game960×540（follow，无自动）**；同会话再点对齐→**host976×578/area960×540/game960×540** | **s4 follow重启新增autoΔ=0**（按`base4`前后增量，真实PASS；上次s4[0]误报不再）；mode `{}`；再点后新日志`[02:57:23] …1:1`，mode重新`match`；关闭**653/765/765ms，appAliveTrue/resid[]** |
| **s5 match重启自动** 02:57:28–02:57:43 | H**15660**/Game**17756**；嵌入t+3.91s host`0x1708E4` child`0xF0892` | **无点击**；pre即host976×578/area960×540/game960×540 | **新日志Δ=1** `[02:57:37] …1:1`；mode match；关闭**564/754/659ms，appAliveTrue/resid[]** |

- WOLF新data第二遍与上一遍`library-r42`（旧data）独立，全部核心链重复PASS；主日志每操作/自动各新增1条、无失败/重复；每步关闭返回主窗/清自有进程，最终0。

## 5. 未验/限制（如实）

- **UTW R42只做1个fresh data闭环**（手动+重启自动+清键+follow重启默认）；未做UTW新data第二遍或UTW s4再点对齐match再重启自动（WOLF两种都覆盖重复）；UTW即时follow几何按设计保留1536×863并已记说明，未做当前宿主<1280×860时UTW点跟随缩回1280×860的专门样本（WOLF符合该分支已证）。
- **sOther同settings另一未设置游戏默认follow**仍未真机跑（上一轮长链卡住，本轮时间优先UTW R42/WOLF二遍/预启动额外轮）；仅验证settings按真实gameId键控（UTW id `eb06…`、WOLF id `f4fb…`分别save/clear）与各自默认重启行为；跨游戏同一settings隔离留待后续。
- **动态重建窗口自动对齐**、非100% DPI、多显示器、冷启动、真实鼠标拖拽、回主窗同会话再注入、同一会话多次match/follow切换未测；WOLF/UTW均warm；无人工目视（几何/日志/settings/states为主）。
- **预启动接管**额外两轮未点`结束游戏`（adopted Stop(true)孤儿隐藏窗口风险由下一版显式附加入口修复后另测）；未测取消/失败接管/多游戏并发/关闭GTBox主窗（非宿主）对既有游戏影响；翻译注入是否生效/Electron/CDP/MV外部NW不在本任务。
- 自动化说明：UTW follow即时几何原始check [0]为脚本预期1280×860与设计条件不一致，已由lead/chona确认非产品bug，报告§2.3如实记录并按设计说明；无其它失败脚本被计为产品bug；本代理未改产品/源，除最终轻证据/报告/新外部脚本副本外未动repo其它文件。

## 6. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\repeat-tests-r43-2026-12-24.md`；外部audit同副本 `...\r43-repeat-tests\repeat-tests-r43-2026-12-24.md` |
| 轻量证据（repo，117文件/562,081B） | `tools\compat-resolution-align\evidence\repeat-r43\`：`UTW-v2-short\`（30文件，含states/settings/checks/原日志/UIA/console来源）；`WOLF-v2-repeat2\`（47文件，s1–s5 states/settings/checks/original hostlogs/UIA）；`open-attach\WOLF-r2\`、`open-attach\UTW-r2\`（各含summary/events/UIA/hostlog）；根4份console。**无work/大PNG** |
| 外部审计根 | `H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\{evidence\UTW-v2-short, evidence\WOLF-v2-repeat2, open-attach\evidence\WOLF-r2, open-attach\evidence\UTW-r2, run-v2-utw-short-console.txt, run-v2-wolf-repeat2-console.txt, open-attach\run-*.txt}`；work已清 |
| 脚本（repo副本） | `tools\compat-resolution-align\run-v2-utw-short-r43.ps1`、`run-v2-wolf-full-r43.ps1`（均外部同版；依赖已有`v2-helpers.ps1`）、`run-open-attach-r42.ps1`（已修版）；外部 `r42-follow-persist\run-v2-utw-short.ps1`、`run-v2-wolf-full.ps1` |
| 既有相关报告 | `docs\evidence\resolution-align-follow-persist-library-2026-12-24.md`（WOLF H1.87.58第一遍完整链）；`docs\evidence\open-then-attach-baseline-h18757-2026-12-24.md`（H1.87.57预启动基线WOLF/UTW）；`docs\evidence\resolution-align-library-h18757-2026-12-24.md`（H1.87.57 WOLF×3/UTW×2对齐基线） |
| H版本 | FileVersion1.87.58.0；ProductVersion1.87.58+ff7a326b531bab0676cc899267e0634f788e7998；SHA256 BB010B499E4DA6A205B43D3063AA872630D3302D38B1BAF2471B585B3F8F5CC5 |
