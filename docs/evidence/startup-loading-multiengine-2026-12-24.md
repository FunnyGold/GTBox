# Round46 多引擎实测：H1.87.60/H1.87.61 加载窗口（Unity / Ren'Py / VX Ace / NTRMAN Unity门控 + WOLF边界）

## 0. 结论（H1.87.60三引擎成功路径全PASS；H1.87.61重点回归+门控Chona全PASS；未发现产品P0/P1）

- **H1.87.60 任务A三引擎各1轮（全部completed 7/7 checks PASS，共21/21）**：
  - **Unity** `Adelaide_Inn_v1.0`（真实H库条目，warm，Unity Mono+Naninovel，H1.87.31既有coverage已证warm；真实exe直接运行无副本）：加载窗`GTBox · 启动加载`480×248 rect720,416，firstLoading ms1049 stage启动游戏并等待主窗口@30，**loadingIsForeground=True/foregroundIsMain=False**；加载期hostOnScreenDuringLoading=False/无可视host/overlay不出现；阶段1049ms启动并等待主窗口@30→5648ms等待游戏画面稳定@80；**host上屏/loadingClosed 7621ms**；host`GTBox · Adelaide_Inn_v1.0` rect320,110,1280×860；overlay含结束游戏/对齐等；默认follow几何 host1280×860 / area1264×822 / game1264×711 inside=True centered=True gamePid13272（自有同PID；未点对齐/未改设置）；关闭gameGone2241/hostGone1847/mainFg1847ms，appAliveTrue/resid0；无超时降级(logTimeoutHit=False)。
  - **Ren'Py** `TheHeroine-0.1.6.5-pc`（H库真实条目，warm，既有多轮验证；直接真实exe无副本）：加载窗same rect，firstLoading ms1060 stage启动游戏并等待主窗口@30，**loadingIsForeground=True**；加载期host不在屏/overlay不出现；阶段1060ms启动并等待主窗口@30→15837ms嵌入游戏窗口@65→16678ms等待游戏启动就绪@80→18123ms等待游戏画面稳定@80；**host上屏/loadingClosed 19725ms**；host`GTBox · TheHeroine-0.1.6.5-pc`；overlay含结束游戏；默认follow host1280×860/area1264×822/game1264×711 inside/centered gamePid13160；关闭766/766/766ms appAliveTrue/resid0；无超时降级。
  - **VX Ace** `sayoko`（H库真实条目，warm，game-compat-triage既有覆盖；直接真实exe无副本）：加载窗same rect，firstLoading ms1177 stage启动游戏并等待主窗口@30，**loadingIsForeground=True**；加载期host不在屏/overlay不出现；阶段1177ms启动并等待主窗口@30→8544ms等待游戏启动就绪@80→10082ms等待游戏画面稳定@80；**host上屏/loadingClosed 12142ms**；host`GTBox · sayoko`；overlay显示`原生嵌入 · RPG Maker VX Ace`含结束游戏；默认follow host1280×860/area1264×822/game422,140,1075×822 inside/centered gamePid20668；关闭493/493/493ms appAliveTrue/resid0；无超时降级。
  - 三引擎**无Unity门控遮挡加载窗/不可取消的复现**：firstLoading均 foreground/loading窗真实前台（已存各轮 `S-desktop-loading-*.png` 桌面实截与 `S-loading-*.png` 外部audit；模型无图像输入未逐像素目视，文件保留供lead查看）；加载窗口可见阶段/进度/取消按钮`取消启动|enabled=True`。
- **H1.87.61 重点回归（成功路径 WOLF1+Unity1+RenPy1，各7/7 PASS；Esc/×取消各3/3 PASS）**：WOLF-r1默认warm成功（loader1163→host8467ms，无12s超时降级，logTimeoutHit=False，隐藏+上屏正常，1:1对齐976×578/960×540/960×540，close836/836/836ms/resid0）；Unity-r2 Adelaide 7/7（loader1062→host5891ms）；RenPy-r2 TheHeroine 7/7（loader981→host9212ms）；Esc取消与×取消均host未上屏/自有Game清/loading关/主窗活残0。
- **H1.87.61 NTRMAN Unity门控高价值样本Chona：完成1轮成功 7/7 PASS**（观察上限延长65s）：
  - firstLoading **ms991** `GTBox · 启动加载` rect720,416，stage启动游戏并等待主窗口@30，取消`取消启动|enabled=True`，**loadingIsForeground=True / foregroundIsMain=False / foregroundHwnd=0xA0AE4**；
  - Unity门控期间H持续等待且host保持离屏：阶段991ms启动并等待主窗口@30→**16893ms嵌入游戏窗口@65**→17727ms等待游戏启动就绪@80→18654ms等待游戏画面稳定@80；**hostOnScreenFirstMs/loadingClosedMs=20457ms**（无超时降级，logTimeoutHit=False）；
  - host`GTBox · Chona` rect320,110,1280×860；overlay含结束游戏/对齐等；默认follow host1280×860/area1264×822/game328,195,1264×711（client1264×711）inside=True centered=True gamePid18488（自有同PID；未点对齐/未改设置）；关闭gameGone713/hostGone713/mainFg713ms、appAliveTrue、residual=[]、cleanup own/other全空；外部audit保留每~1.5s桌面截图14张（t2695…参考名`S-desktop-loading-Success-CHONA-r2-t*ms-*.png`）+`S-loading`/`S-ready`供目视门控期间加载窗在最前。
  - 首轮Chona-r1观察上限仅22s（实际采样到23992ms）时host仍屏外`-32000,-32000`/loading仍开/loadingIsForeground=True，3/4 checks；**经lead确认是脚本观察窗太短非产品失败**；延长到65s的同版本Chona-r2完整成功（上述），报告保留r1 partial证据并明确不计失败。
- **失败路径（已确认错误态/关闭提示/无空宿主/残0；失败后同H重试未由本代理完成）**：H1.87.60/H1.87.61各跑FailRetry脚本：console均真实输出前4项checks PASS（H1.87.60 kill自启Game PID17604 stage嵌入@65→错误态`启动失败：嵌入游戏窗口失败。`/`关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`、hostOnScreenBefore/After=False、residual[]/mainAlive=True/killPidAlive=False；H1.87.61 lead亦确认4checks PASS）；随后自动化脚本在错误态关闭→同H重试交互块卡住（非产品进程；lead/本代理只终止自有powershell；H/Game最终0，无残留）；**失败后点关闭→同一H再次注入成功这一步本代理未完成验证**，如实列未验，不计产品bug。`evidence\FailRetry-WOLF-r1\console-H18760.txt/console-H18761.txt`保留。
- **未跑/未验**：可选Godot暖样本未跑；可选另引擎显式附加R44未跑；Chona门控期间仅做正常成功未单独做门控中点取消/全局Esc（H1.87.61 Esc取消另在WOLF加载阶段验证；chona task225 Debug有焦点/DPI专项）；未做真实冷启动；H1.87.60 Esc/×曾预跑PASS但证据被H1.87.61同名目录覆写，最终引用H1.87.61的Esc/×。

## 1. 版本/环境/证据

| 项 | 实际值 |
|---|---|
| H1.87.60 | FileVersion1.87.60.0 / prod1.87.60+7f68684f16f009e114524986ce636aefafd691ed / mtime2026-12-24 04:49:00 / SHA256 `3EE436F9FA146DAF0E0F38B2031AEB89C15B7BDF4D800593A48B8B272FC5D119`（Task A三引擎） |
| H1.87.61 | FileVersion1.87.61.0 / prod1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695 / mtime2026-12-24 05:40:32 / SHA256 `E671D70953614E8428266B060E5C98411FC175419B98AE5FF7DDAB0C286597EA`（回归/Esc×/Chona） |
| 样本（来自真实`H:\Game\Other\GTBox\data\library.json`只读，隔离副本仅library单条，不写真实库/存档） | Unity `Adelaide_Inn_v1.0` Id d6eeb31e… exe `...\Adelaide_Inn_v1.0\Adelaide Inn.exe`；Ren'Py `TheHeroine-0.1.6.5-pc` Id fc8e0f13… exe `...\TheHeroine.exe`；VX Ace `sayoko` Id 5a40c9f2… exe `...\sayoko\Game.exe`；NTRMAN Unity `Chona` Id 0e2d6e63… exe `...\Chona.exe`；WOLF Game.exe既有warm。均真实exe直接运行，无副本/无额外备份/未编辑存档/无Steam |
| 隔离/方法 | 每轮fresh外部`r46-multiengine\work\<tag>\{data,home}`；settings ProviderId=echo/不联网/UpdateAutoCheck=false；library单条真实H库条目（Unity/RenPy/VXAce/Chona）或WOLF generic条目；真实H点`注入运行`；~65ms采样仅可见顶层窗口/rect/workArea/UIA；记录`loadingIsForeground/foregroundIsMain/foregroundHwnd`与桌面周期截图（Save-DesktopShot外部PNG，不入repo）；work轮末清；最终GTBox=0/All games=0 |
| 脚本 | 外部`r46-multiengine\run-multiengine-r46.ps1`（最终版PS解析0错；repo副本`tools\compat-loading\run-multiengine-r46.ps1`）；由R45脚本改造：引擎配置/真实库entry复制/全根目录Game进程枚举/默认follow几何检测/焦点字段/桌面截图/取消via Esc/X/FailRetry（FailRetry自动化卡点见§4） |
| 轻证据（repo） | `tools\compat-loading\evidence\library-r46\`（**88文件/559,804B**；Success-UNITY-r1、Success-RENPY-r1、Success-VXACE-r1（H1.87.60）；Success-WOLF-r1、Success-UNITY-r2、Success-RENPY-r2、Cancel-WOLF-early-esc-r1、Cancel-WOLF-early-x-r1、Success-CHONA-r1/r2（H1.87.61）；FailRetry-WOLF-r1 consoles；各summary/events/hostlog/UIA/state及console；**无大PNG**）；外部`H:\File\DeepSeek\gtbox-audit-20261224\r46-multiengine\`保留所有桌面/加载/就绪PNG及完整console |

## 2. 任务A：H1.87.60 三引擎成功路径（各7/7 PASS；未超时降级）

| 引擎/样本（warm） | 加载窗首见/焦点 | 阶段首个ms/进度 | host上屏=loadingClosed ms | 默认follow几何（未点对齐） | 关闭 gameGone/hostGone/mainFg ms |
|---|---|---|---|---|---|
| Unity `Adelaide_Inn_v1.0` | ms1049；rect720,416；loadingIsForeground=True；stage启动并等待主窗口@30 | 1049 启动并等待主窗口@30 → 5648 等待游戏画面稳定@80 | **7621** / **7621** | host320,110,1280×860；area328,140,1264×822；game328,195,1264×711 inside/centered；gamePid13272 | 2241 / 1847 / 1847；appAliveTrue/resid0 |
| Ren'Py `TheHeroine-0.1.6.5-pc` | ms1060；loadingIsForeground=True；@30 | 1060 启动并等待主窗口@30 → 15837 嵌入游戏窗口@65 → 16678 等待游戏启动就绪@80 → 18123 等待游戏画面稳定@80 | **19725** / **19725** | host320,110,1280×860；area328,140,1264×822；game328,195,1264×711 inside/centered；gamePid13160 | 766 / 766 / 766；appAliveTrue/resid0 |
| VX Ace `sayoko` | ms1177；loadingIsForeground=True；@30 | 1177 启动并等待主窗口@30 → 8544 等待游戏启动就绪@80 → 10082 等待游戏画面稳定@80 | **12142** / **12142** | host320,110,1280×860；area328,140,1264×822；game422,140,1075×822 inside/centered；gamePid20668 | 493 / 493 / 493；appAliveTrue/resid0 |

- 共同：加载窗`GTBox · 启动加载`480×248：UIA `LoadingStageText`/`LoadingProgress`/`LoadingCancelButton`（`取消启动|enabled=True`），进度30→65→80/100；加载期`hostOnScreenDuringLoading=False`、firstLoading.hostWindows=[]、host不在屏幕工作区、overlayVisible=False；就绪后overlay真实可见且names含`结束游戏`/`对齐游戏分辨率`/`关闭宿主`等；关闭由WM_CLOSE结束自有Game并回主窗appAliveTrue/resid0；三引擎`logTimeoutHit=False`，无默认12s超时降级日志（RenPy从点击到host19.7s但就绪等待在嵌入后仅约3s，未超时）。
- VX Ace `sayoko`/RenPy `TheHeroine`均为既有coverage已测warm样本；Unity `Adelaide_Inn`为H1.87.31真实注入已测warm样本；不把旧版结果当本轮，本轮真实H1.87.60重新运行。

## 3. H1.87.61 成功路径回归（WOLF/Unity/RenPy各1轮，7/7 PASS）

| 引擎/轮次 | 加载窗首见/焦点 | 阶段 ms:stage@progress | host上屏=loadingClosed | 几何/overlay | 关闭 |
|---|---|---|---|---|---|
| WOLF-r1（R46新轮；H1.87.61） | first ms1163；rect720,416；stage启动并等待主窗口@30；`loadingIsForeground=False`（首采样前台为另窗，之后Topmost/全局Esc加固由chona与Esc轮覆盖；未见异常） | 1163 启动并等待主窗口@30 → 6646 等待游戏画面稳定@80 | **8467** / **8467** | host320,110,1280×860；对齐后host472,251,976×578/area480,281,960×540/game960×540，inside/centered/samePx True；overlay含结束游戏 | 836/836/836ms；appAliveTrue/resid0 |
| Unity-r2 `Adelaide_Inn_v1.0` | first ms1062；loadingIsForeground=True；@30 | 1062 启动并等待主窗口@30 → 3419 等待游戏启动就绪@80 → 4932 等待游戏画面稳定@80 | **5891** / **5891** | host1280×860/area1264×822/game1264×711 inside/centered；gamePid20544；overlay含结束游戏 | 2057/2057/1613ms；resid0 |
| Ren'Py-r2 `TheHeroine-0.1.6.5-pc` | first ms981；loadingIsForeground=True；@30 | 981 启动并等待主窗口@30 → 5687 等待游戏启动就绪@80 → 7577 等待游戏画面稳定@80 | **9212** / **9212** | host1280×860/area1264×822/game1264×711 inside/centered；gamePid13088；overlay含结束游戏 | 841/841/841ms；resid0 |

- 三轮均加载期hostOnScreenDuringLoading=False/overlay不出现；logTimeoutHit=False；加载窗关闭后host上屏；overlay含结束游戏；无异常。
- **任务C WOLF就绪耗时观测**：H1.87.61 warm WOLF-r1：加载窗首见1163ms→等待画面稳定@80 6646ms→宿主首上屏8467ms（从点击约8.5s）；**未触发默认12s就绪超时降级，logTimeoutHit=False**（主日志无“就绪等待超时”）；关闭836ms残0。此轮为warm，不推断cold。

## 4. 任务B：H1.87.61 取消/失败边界

### 4.1 WOLF Esc取消（H1.87.61，completed 3/3 PASS）
- 加载窗首见ms1175 stage启动游戏并等待主窗口@30 Game PID20220；`method=Esc-sendkeys(fg=True)`（真实激活加载窗后发送Esc；加载窗为前台）；取消后**loaderGoneMs2072 / gameGoneMs2072**，hostOnScreenEver=False、loading已关、residual=[]、mainAliveTrue、mainFgTrue、hostVisible=False、overlayVisible=False；`events`/`summary`/`console`存证。H1.87.60曾先跑同等Esc PASS，最终证据为H1.87.61。
### 4.2 WOLF ×关闭按钮取消（H1.87.61，completed 3/3 PASS）
- 加载窗首见ms1520 stage嵌入游戏窗口@65 Game PID8252；`method=uia-x:关闭加载窗口|aid=`（真实点击加载窗×关闭按钮，Name`关闭加载窗口`）；取消后**loaderGoneMs3203 / gameGoneMs3203**，hostOnScreenEver=False、residual=[]、mainAliveTrue/mainFgTrue、hostVisible=False/overlayFalse。
### 4.3 失败错误态+失败后同H重试（未完成验证；错误态4 checks PASS）
- H1.87.60 FailRetry：加载中ms1435 stage嵌入游戏窗口@65 自启Game PID17604被脚本仅杀本次自有进程→加载窗保留错误态：`启动失败：嵌入游戏窗口失败。` / `关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`按钮`关闭`；hostOnScreenBefore/After=False；residual[]/mainAliveTrue/killPidAlive=False → **console 4项checks真实PASS**；随后自动化脚本在错误态关闭→同H重试交互块卡死（H进程已退，仅自有powershell；lead/本代理终止），未写原summary（console保存在`evidence\FailRetry-WOLF-r1\console-H18760.txt`）。
- H1.87.61 FailRetry同样由lead观察console前4项checks PASS后脚本卡住；console`console-H18761.txt`保留；**失败后点「关闭」→同一H再次点注入成功这一完整重试本代理未验**（自动化脚本问题，非产品错误证据）；建议后续用短脚本/chona已验证的失败重试路径补；终态无自有残留。

## 5. NTRMAN Unity门控 Chona（H1.87.61，任务延伸高价值）

- **Chona-r2（成功，观察上限65s）：completed 7/7 PASS**。真实H库条目Chona，warm；H1.87.61。
  - firstLoading ms991：`GTBox · 启动加载` rect720,416，stage启动游戏并等待主窗口@30，进度30，取消`取消启动|enabled=True`，**loadingIsForeground=True / foregroundIsMain=False / foregroundHwnd=0xA0AE4**；
  - 阶段timeline：991ms启动并等待主窗口@30 → **16893ms嵌入游戏窗口@65** → 17727ms等待游戏启动就绪@80 → 18654ms等待游戏画面稳定@80；全程加载期**hostOnScreenDuringLoading=False**（host离屏rect -32000,-32000直到就绪），overlay不在加载期创建；
  - **hostOnScreenFirstMs=20457 / loadingClosedMs=20457**；host`GTBox · Chona` rect320,110,1280×860；overlay names含结束游戏/对齐等；默认follow host1280×860/area1264×822/game328,195,1264×711 inside/centered gamePid18488（自有同PID；未点对齐/未改设置）；关闭gameGone713/hostGone713/mainFg713ms、appAliveTrue、residual=[]；cleanup own/other全空；logTimeoutHit=False。
  - 外部audit有加载期间周期桌面截图14张（每~1.5s，t≈2695…21403ms等）与S-loading/S-ready，供核实Topmost加载窗门控期间在最前（本模型无图像输入未逐像素目视；首采样焦点True与时间线/几何为客观证据）。
- **Chona-r1（partial，观察窗22s太短）**：first loading ms987 stage启动@30 loadingIsForeground=True；至21403ms进入等待游戏启动就绪@80时host仍屏外-32000、loading未关，22s脚本停止→check4 False（3/4 checks）；经lead确认是脚本观察窗太短非产品失败；延长65s的r2在同版本完整PASS。r1证据保留`Success-CHONA-r1`（external），不计失败。

## 6. 未验/限制（如实）

- 可选Godot暖样本1轮未跑；可选显式附加R44在另Native引擎（Unity/RenPy）未跑；NTRMAN门控期间未单独做鼠标取消/全局Esc取消（只正常成功r2；Esc取消在WOLF加载阶段验证）；未做真实cold启动；未做H1.87.61 VX Ace额外轮（H1.87.60 VX Ace 7/7已过；H1.87.61改动仅loading焦点/Topmost/DPI，WOLF/Unity/RenPy回归+Chona通过）。
- FailRetry同H重试未完成（脚本挂起，错误态4 checks PASS；console保留；不计产品bug）；chona task225 Debug焦点/全局Esc/DPI专项结果见其报告，不混入本报告。
- 图像证据：模型无图像输入未逐像素目视；已保存外部桌面/加载/就绪PNG、UIA、几何、焦点字段；如需目视请lead查看`r46-multiengine\evidence\Success-UNITY-r1\S-desktop-loading-...png`等与Chona周期截图。
- 观测中VXACE/Cancel-X结束清理瞬间发现另一个GTBox（lead门禁短暂运行）非本脚本所有，本脚本只结束自有H/Game，最终GTBox=0/Game=0/UTW=0；脚本结果checks均基于自有窗口/游戏；无其它污染迹象。

## 7. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\startup-loading-multiengine-2026-12-24.md`；外部audit同副本`...\r46-multiengine\startup-loading-multiengine-2026-12-24.md` |
| 轻证据（repo，88文件/559,804B） | `tools\compat-loading\evidence\library-r46\`：`Success-UNITY-r1`、`Success-RENPY-r1`、`Success-VXACE-r1`（H1.87.60）；`Success-WOLF-r1`、`Success-UNITY-r2`、`Success-RENPY-r2`、`Cancel-WOLF-early-esc-r1`、`Cancel-WOLF-early-x-r1`、`Success-CHONA-r1`、`Success-CHONA-r2`（H1.87.61）；`FailRetry-WOLF-r1\console-H18760.txt/console-H18761.txt`；根各`run-*-console.txt`；各summary/events/hostlog/UIA/state（无PNG） |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r46-multiengine\`：脚本/证据全部PNG（各引擎加载/桌面/就绪、Chona周期桌面14张）/完整console/work已清 |
| 脚本（repo副本） | `tools\compat-loading\run-multiengine-r46.ps1`（外部同版；依赖外部`r42-follow-persist\v2-helpers.ps1`） |
| 相关报告 | `docs\evidence\startup-loading-h18760-2026-12-24.md`（R45 WOLF/UTW边界与加载窗首版）；`docs\evidence\startup-loading-focus-dpi-2026-12-24.md`（chona task225 H1.87.61焦点/Topmost/DPI加固）；`docs\evidence\startup-loading-cancel-2026-12-24.md`（chona初版） |
| H版本 | H1.87.60 SHA3EE436F9…D119（Task A）；H1.87.61 prod1.87.61+b2f961c7b2b8c92b0047bae6ac92bb0c16b24695 SHAE671D709…97EA（回归/Esc/X/Chona） |
