# 真实库未直接实测新样本 Triage Round21（task-192，H 1.87.45，2026-12-23）

## 0. 结论摘要

- **环境/规则**：工作根 `H:\File\DeepSeek\GTBox`（HEAD `f84434d5`）；安装版 `H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.45.0`，ProductVersion `1.87.45+588ddd58ab22559f26fb389a14abd800b3ebcb84`，SHA256 `471885407BB05E19D3DCE6DF9F0A6668495DBE6663253533293F6BCFD1B9C61D`。用户规则：**直接运行 `E:\Other\Game` 真实游戏 exe，不复制隔离副本、不额外备份、不编辑游戏/不改存档**；H独立 data/home/evidence 仅在 audit `H:\File\DeepSeek\gtbox-audit-20261223\`；未改产品/版本、**本轮无push授权、未commit/push/Release/签名/不联网**；未启动任何Debug GTBox。未改已有 `run-actual-host*.ps1`/`generic18`/`generic19` 等脚本；只新增独立 `run-actual-generic20.ps1`。真机前均查无GTBox/UTW/目标Game；两成功轮 `preexistingGtbox=[]`/`waited0`、全部时点 `foreignGtbox=[]`，无并发污染（未与chona UTW冷关闭/generic WOLF并发）。
- **本轮从H旧库覆盖但**未在此前真实triage直接实测**的游戏中，选2个不同引擎、安全本地单机真实游戏直接实测，均干净通过，无可判定新P0/P1**：
  1. **FromWifetoWench-Ch.9.2-pc（Ren'Py 8.x/SDL_app + py3-windows-x86_64运行时，真实目录0.902GB）—— 干净通过到游戏标题/制作信息画面（Ren'Py启动小窗自动切换为主窗并重新嵌入，最终1264×711/1.7778稳定）**。真实 `E:\Other\Game\F95Zon\VN\[VN] FromWifetoWench-Ch.9.2-pc\FromWifetoWench.exe`（104,448B标准Ren'Py launcher，`FromWifetoWench.py`8.9KB，`renpy/`运行时、`lib/py3-windows-x86_64`、`game\{audio,scripts,images}.rpa`、`game/cache`；本地单机，无网络/激活/未知DLL注入；未编辑任何游戏文件）。
     - H PID3788；UIA点击后游戏 `FromWifetoWench.exe` PID9420 t+0.78s出现；**t+7.47s（13:37:11）先嵌入Ren'Py启动/加载小窗** `SDL_app hwnd0x61094C title='E:\Other\Game\F95Zon\VN\[VN] FromWifetoWench-Ch.9.2-pc\FromWifetoWench.py' rect328,393,1264×316 client1000×250 winAspect4 relL/T/R/B=8/283/8/261`（H日志13:37:05 `客户区4.000，窗口4.000，启动1.778 → 按原生比例等比`）；t8/t16此小窗 luma170.82/172.16、std75.72/73.37、dark≈0.0001、colors399/558，host OCR仅H标题标签、子窗OCR空（加载画面）。
     - **约t24（13:37:30）窗口切换**：H日志13:37:25 `嵌入宽高比：客户区1.778，窗口1.726，启动1.778 → 按设计比例等比处理`；13:37:26 `游戏窗口句柄失效：已重找 HWND=0x17A0806 并重新嵌入 → 已嵌入游戏窗口`；新子窗 `SDL_app title='From Wife to Wench' rect328,195,1264×711 client1264×711 winAspect1.7778 relL/T/R/B=8/85/8/64`；**t24/32/45/60最终主窗稳定**：host整窗 luma126.09/129.33/126.09/127.79、std65.46/67.39/65.46/66.85、dark≈0.0001~0.0002、colors2368/2472/2368/2481；子窗 **luma108.53/107.55/118.10/109.88、std46.14/47.74/53.55/52.06、dark0.0001、colors2751/2733/2742/2716**（明亮彩色标题/制作信息画面，非黑非白）；host+子窗OCR（t45/t60子窗OCR约102/104字，整窗OCR zh160/144/…/126字、en119/118/…/87字）稳定读到标题/制作信息：`FromWifetoWench-Ch.9.2-pc / Support Quality Netorase At: ... PATREON patreon.com/FromWifeToWench ... Chapter 9.2`（Patreon URL为游戏画面自带文字，未打开/未联网）；OCR未可靠读到Start/Load/Options等按钮，仅确认到标题/制作信息画面（不夸大为主菜单已验证）。无error/异常串。
     - 进程：H Responding=True CPU6.19→6.25→6.41→6.44→6.44→6.45s WS254.4→251.3MB；游戏 Responding=True CPU2.55→7.31→13.42→14.00→14.14→14.31s、WS163.5→334.1→818.9→845.1→738.2→737.3MB、私有136→307→615→642→535MB、线程15→25→24→21；t8 fg本游戏#9420、t16本H#3788、t24本游戏#9420、t32~60本H#3788；全程foreignGtbox=[]。
     - 关闭13:38:14：**gameGoneMs=3212 hostGoneMs=3212 mainForegroundMs=3212**、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#3788）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=3788。
     - **真实游戏目录新改文件148个（Ren'Py自身运行时生成/更新，未由本代理编辑、未备份/未回滚）**：`renpy\...\__pycache__\*.pyc` **145个**（启动时自动生成的Python字节码缓存）、`log.txt`1,767B（13:37:27）、`game\cache\screens.rpyb`252,883B（13:37:23）、`game\saves\persistent`1,859B（13:38:08）；未产生新进度存档，未修改游戏exe/rpa/脚本；真实src文件mtime变化仅这些运行时产物。
     - **判定：通过到游戏标题/制作信息画面（Ren'Py启动小窗→主窗句柄切换时H自动重找HWND重新嵌入，最终1264×711/1.7778稳定；游戏Responding=True、关闭3212ms回原ownPid/残留0）；无P0/P1。未点任何菜单进正文、未验翻译/存档/缩放。**
  2. **HeNTeRia Chronicles Chap.1（RPG Maker VXAce / RGSS3 Player，真实目录0.256GB）—— 干净通过到Title/主菜单（Continue等可读）**。真实 `E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1\Game.exe`（140,800B，Desc=RGSS3 Player，Prod=Ruby Scripting System，版本3.0.0.1；`Game.ini` RTP=RPGVXAce/Library=System\RGSS301.dll/Title=`HeNTeRia Chronicles (update 6 20$+ ver.)`；`Game.rgss3a`26,989,119B；Audio/System/资源；本地单机无网络/激活/未知DLL）。
     - H PID9420；游戏 `Game.exe` PID22940 t+0.78s出现；初始顶层 `RGSS Player hwnd0x9F0CA2 title='HeNTeRia Chronicles (update 6 20$+ ver.)' rect685,317,550×445 client544×416`；**t+6.77s（13:39:00.496）已嵌入宿主内** `rect422,140,1075,822 client1075×822 winAspect1.3078 relL/T/R/B=102/30/103/8`（host内部Static rect328,140,1264×822，H按原生4:3左右留边左右102/103、vertical fit）；H日志13:39:00 `嵌入宽高比：客户区1.308，窗口1.236，启动1.778 → 按原生比例等比`。
     - **t8/16/24/32/45/60六时点全 `foreignGtbox=[]`，fg=t8本游戏#22940/t16~60本H#9420**；H Responding=True CPU6.48→6.50→6.50→6.50→6.50→6.50s WS253.8→248.8MB；游戏 Responding=True CPU1.83→1.98→2.39→2.62→2.98→3.27s WS49.1→49.3MB/私有38.3→38.7MB、线程18→20→17（轻量、稳定变化）。
     - 画面/OCR：host整窗恒 luma183.35/183.49/183.31/183.72/183.69/183.58、std75.7~76.0、dark≈0.0096~0.0098、colors200/201/201/202/202/204；子窗恒 **luma177.65/177.72/177.89/177.72/177.82/177.65、std76.69~76.87、dark0.0109、white0.3354、colors192/192/191/192/193/192**（明亮彩色标题画面）；host OCR(zh≈162~165/en≈159~166字)及子窗OCR(zh≈115~118字)读到 `HeNTeRia Chronicles Chap.1`、`Want to support me/learn about upcoming projects? patreon.com/N_taii`、`Game Continue Henteria Chronicles Chapter 1 / the baller...`（**可见Continue标题菜单项**；Patreon链接为游戏自带文字，仅画面显示未打开/未联网）；无error串。
     - 关闭13:40:01：**gameGoneMs=391 hostGoneMs=392 mainForegroundMs=392**、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#9420）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=9420。真实游戏目录新改文件 **1：`Game.ini` 255B mtime13:38:55**（RGSS自身设置写入；未由本代理编辑、未备份/未回滚），无其他文件变化。
     - **判定：通过到Title/主菜单（Continue可读；RGSS Player原生4:3居中1264×822内容区/1.3078，无拉伸；Responding正常、关闭391~392ms回原ownPid/残留0）；无P0/P1。仅首屏未点Continue/Start等进正文、未验翻译/存档/缩放。**
- **选样/排除说明**：本轮按要求从真实库H旧覆盖但未直接实测的游戏中选Ren'Py + VXAce两种此前真实triage未测引擎；已避开已知已测列表（Arrival/Corrupting/Bastion/EroDungeons/Maze/COC2/Sunmeadow/Magical Monstergirls/IsekaiNTRInn/ERAGame/UnisonCode/UTW/WOLF等）、已安全跳过（SiNiSistar2/OkazuMaker/八星帝HSP/对魔忍官中/AnimationDL）、以及UTW/WOLF（由chona/generic同轮处理）。未选Bernard?等其他候选；无新排除样本需报告。

## 1. 选样/静态安全确认

| 样本 | 真实exe/引擎/体积 | 安全确认 | 结果 |
|---|---|---|---|
| FromWifetoWench-Ch.9.2-pc | `E:\Other\Game\F95Zon\VN\[VN] FromWifetoWench-Ch.9.2-pc\FromWifetoWench.exe`104KB；`FromWifetoWench.py`、`renpy/`、`lib/py3-windows-x86_64`、`game/{audio,scripts,images}.rpa`、`game/cache`；目录0.902GB/2328文件；标准Ren'Py发行结构 | 本地单机；无激活/联网说明；无未知注入/loader/DRM；运行时仅自写cache/log/persistent | **H1.87.45直接注入通过到标题/制作信息画面** |
| HeNTeRia Chronicles Chap.1 | `E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1\Game.exe`140.8KB；RGSS3 Player v3.0.0.1、Game.rgss3a26.99MB、System/RGSS301.dll（RTP RPGVXAce）、Game.ini Title=`HeNTeRia Chronicles (update 6 20$+ ver.)`；目录0.256GB/292文件 | 本地单机VXAce；无未知DLL/网络/激活；`11000010713a9c4_lunarea's resources`为额外资源子目录非运行exe；未运行子目录Game.exe | **H1.87.45直接注入通过到Title/Continue主菜单** |

（未选择其它候选/跳过原因见§0；本轮无待测可疑样本新增。）

## 2. 方法/工具（未改已有脚本/未改产品）

- **新增独立 `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic20.ps1`**（基于本代理Round20 generic19复制修改，仅改此新文件；**未修改run-actual-host.ps1/debug/generic17/18/19等已有文件**）：`$runnerRoot`=audit；标签→`h18745`；新增absExe条目 `fromwench`（engine renpy/RenPy）、`hentchap1`（engine vxace/RPG Maker VXAce）；H启动带 `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261223\data\<key>-h18745`（临时library.json 1条指向真实exe；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE→audit home）；UIA点H真实主窗「注入运行」；等待零GTBox（success轮preexisting=[]/waited0）；多时点整窗/子窗截图/像素/OCR/procStats/foreground/foreignGtbox；UIA关闭验证；finally只清本轮H+同目录真实游戏进程；无游戏复制/备份/编辑、无裸启（H均自行显示）。
- 真机前查无GTBox/UTW/WOLF/目标Game进程；未启动Debug GTBox；两轮所有时点foreignGtbox=[]、foreground自身（FromWifetoWench t8 game/t16 own H/t24 game/t32~60 own H；Hentchap1 t8 game/t16~60 own H）；无污染轮。
- 无人工目视（模型不支持图像输入、modlens无provider）；OCR对日文/中文偶有噪声；不把游戏自带Patreon/Chapter标题等当H翻译；结论来自窗口枚举/像素/OCR/几何/进程/H日志。外部日志 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r21-host-{fromwench,hentchap1}.log`；完整证据 `...\evidence\{fromwench-h18745,hentchap1-h18745}\`；仓库轻量 `tools\compat-library-triage5\evidence\round21\`（纯文本无图/缓存/副本）。

## 3. 逐样本细节

### 3.1 FromWifetoWench-Ch.9.2-pc（Ren'Py）——启动小窗→主窗重嵌入，通过到标题/制作信息
- 命令：`powershell -File H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic20.ps1 -Key fromwench -SampleOffsets '8,16,24,32,45,60' -WaitSec 78 -WaitFreeSec 12`
- 外部：`...\logs\r21-host-fromwench.log`、`...\evidence\fromwench-h18745\`；仓库轻量：`evidence\round21\summary-round21.json`、`fromwench-key-lines.log`、`fromwench-t8/16/24/45/60.zh/en.ocr.txt`、`fromwench-t45/60.child.zh.ocr.txt`。
- H PID3788；游戏 `FromWifetoWench.exe` PID9420 t+0.78s；**t8/t16启动小窗阶段**：`SDL_app` hwnd0x61094C rect328,393,1264×316/client1000×250/winAspect4；host luma209.8/210.5、std61.74/59.99、dark≈0.0001、colors308/381；child luma170.82/172.16、std75.72/73.37、dark≈0.0001、colors399/558；host OCR仅H标题标签（`FromWifetoWench-Ch.9.2-pc …`），子窗OCR空；H日志13:37:05 `客户区4.000，窗口4.000，启动1.778 → 按原生比例等比`；游戏 Responding=True CPU2.55→7.31s WS163.5→334.1MB。
- **t24~t60最终主窗**：新 `SDL_app` hwnd0x17A0806 title`From Wife to Wench` rect328,195,1264×711/client1264×711/1.7778 rel8/85/8/64；H日志13:37:25 `客户区1.778，窗口1.726，启动1.778 → 按设计比例等比处理`；13:37:26 `[游戏窗口句柄失效：已重找 HWND=0x17A0806 并重新嵌入 → 已嵌入游戏窗口]`；t24/32/45/60 host luma126.09/129.33/126.09/127.79、std65.46/67.39/65.46/66.85、dark0.0001~0.0002、colors2368/2472/2368/2481；child luma108.53/107.55/118.10/109.88、std46.14/47.74/53.55/52.06、dark0.0001、colors2751/2733/2742/2716；host/子窗OCR读到 `FromWifetoWench-Ch.9.2-pc / Support Quality Netorase At: ... PATREON patreon.com/FromWifeToWench ... Chapter 9.2`（t60子窗OCR含上述；无error串）。游戏Responding=True CPU13.42→14.00→14.14→14.31s WS818.9→845.1→738.2→737.3MB私有615→642→535MB；H Responding=True CPU6.41→6.45s WS251.5→251.3MB。
- 关闭13:38:14：**3212/3212/3212ms**、returnedToMain=True、ownPid=True、残留0、finally only H3788。
- **真实目录新改文件148**：145个`renpy\...\__pycache__\*.pyc`（mtime13:37:04~13:37:08，启动字节码缓存）、log.txt1767B（13:37:27）、game\cache\screens.rpyb252883B（13:37:23）、game\saves\persistent1859B（13:38:08）。均为Ren'Py运行自身生成/更新，未由本代理编辑/备份/回滚；无游戏进度存档新增。
- 判定：**通过到标题/制作信息画面（最终1264×711/1.7778稳定，Ren'Py小窗→主窗切换由H自动重找HWND重嵌成功；关闭回原ownPid残0）；启动小窗短暂aspect4为Ren'Py splash正常过渡，不是持续错位；无P0/P1/P2升级。未点任何菜单/未验正文翻译。**

### 3.2 HeNTeRia Chronicles Chap.1（RPG Maker VXAce）——通过到Title/Continue主菜单
- 命令：`...\run-actual-generic20.ps1 -Key hentchap1 -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 12`
- 外部：`...\logs\r21-host-hentchap1.log`、`...\evidence\hentchap1-h18745\`；仓库轻量 `summary-round21.json`、`hentchap1-key-lines.log`、`hentchap1-t8/16/60.zh/en.ocr.txt`、`hentchap1-t8/t60.child.zh.ocr.txt`。
- H PID9420；游戏`Game.exe` PID22940 t+0.78s；顶层初始 `RGSS Player hwnd0x9F0CA2 title='HeNTeRia Chronicles (update 6 20$+ ver.)' rect685,317,550×445 client544×416`；**t+6.77s已嵌入宿主内** `rect422,140,1075,822 client1075×822 winAspect1.3078 relL/T/R/B=102/30/103/8`（host内部Static328,140,1264×822）；H日志13:39:00 `嵌入宽高比：客户区1.308，窗口1.236，启动1.778 → 按原生比例等比`。
- 六时点 t8/16/24/32/45/60：全foreign0；fg t8游戏#22940、t16~60 own H#9420；host luma183.35/183.49/183.31/183.72/183.69/183.58、std75.98/75.86/76.02/75.72/75.73/75.79、dark0.0096~0.0098、colors200/201/201/202/202/204；子窗 **luma177.65/177.72/177.89/177.72/177.82/177.65、std76.87/76.81/76.69/76.81/76.74/76.87、dark0.0109、white0.3354、colors192/192/191/192/193/192**；host整窗OCR zh≈162~165/en≈159~166字、子窗OCR zh≈115~118字，读到 `HeNTeRia Chronicles Chap.1`、`Want to support me/learn about upcoming projects? patreon.com/N_taii`、`Game Continue Henteria Chronicles Chapter 1`等（**Continue可读**；Patreon文字仅画面未打开/未联网）；无error串。游戏Responding=True CPU1.83→1.98→2.39→2.62→2.98→3.27s WS49.1→49.3MB/私有38.3→38.7MB；H Responding=True CPU6.48→6.50s WS253.8→248.8MB。
- 关闭13:40:01：**gameGoneMs=391 hostGoneMs=392 mainForegroundMs=392**、returnedToMain=True、ownPid=True（本H#9420）、残留0、finally only H9420。新改文件 **1：Game.ini 255B mtime13:38:55**（RGSS自身写，未编辑/未备份/未回滚）。
- 判定：**通过到Title/Continue主菜单（RGSS Player按原生4:3/1.3078居中缩放为1075×822内容区，左右留边102/103、上下30/8；画面明亮彩色、Continue可读、Responding正常、关闭391~392ms回原ownPid残0）；无P0/P1。未点Continue/NewGame等进正文/未验翻译存档缩放。**

## 4. 副作用/边界与未验

- 无游戏复制/无额外备份/无游戏文件编辑；直接真实exe运行；H独立data/home在audit。运行后目标目录新改文件已如实：FromWifetoWench **148**（145 pyc运行时缓存+log.txt+screens.rpyb+persistent，均Ren'Py自身运行时生成/更新）；HenteriaChap1 **1**（Game.ini 255B由RGSS自身写）；未备份/未回滚（用户规则）；未新增游戏进度存档；未改exe/rpa/rgss3a/脚本。其它真实目录未动；未触其它代理/游戏/用户数据；未联网（画面Patreon URL未访问）；两成功H轮preexisting=[]/waited0、所有时点foreign=[]；未启动debug GTBox；收尾无本轮H/目标游戏残留。
- 未验：两样本只到首屏（FromWifetoWench标题/制作信息Patreon/Chapter9.2，按钮文字未可靠OCR；Henteria Chap.1 Title/Continue可读但未点击），未进正文/未验翻译/存档/缩放/输入法/长稳；FromWifetoWench只验证了启动小窗→主窗切换，未判断主菜单各按钮/存档内容；Henteria Chap.1 Patreon文字/首页banner为非任务内容，不把游戏自带文字当H翻译；无人工目视，结论来自窗口枚举/像素/OCR/几何/进程/日志。未选UTW/WOLF/已测/可疑样本；WOLF由generic同轮。

## 5. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage21-2026-12-23.md` |
| 工具（新独立文件；未改已有） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic20.ps1`（h18745；fromwench/hentchap1 absExe；未改host/debug/generic18/19） |
| 仓库轻量证据（60,703B纯文本/23文件） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round21\{summary-round21.json(37KB含新改文件分类), fromwench-key-lines.log, hentchap1-key-lines.log, fromwench-t*.zh/en.ocr.txt + t45/60.child.zh.ocr.txt, hentchap1-t*.zh/en.ocr.txt + t8/t60.child.zh.ocr.txt}`（无PNG/缓存/副本） |
| 外部完整证据/日志 | `H:\File\DeepSeek\gtbox-audit-20261223\logs\r21-host-fromwench.log`、`r21-host-hentchap1.log`；`...\evidence\{fromwench-h18745, hentchap1-h18745}\`；隔离data/home `...\{data,home}\...` |
| 真实exe | `E:\Other\Game\F95Zon\VN\[VN] FromWifetoWench-Ch.9.2-pc\FromWifetoWench.exe`；`E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1\Game.exe`（原样运行；未复制） |
| 前轮 | `docs\evidence\library-actual-triage16…20-2026-12-23.md`；H1.87.45发布收尾见HEAD f84434d5（lea完成，非本代理push） |
