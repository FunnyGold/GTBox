# 真实库新样本 Triage Round18（task-184，H 1.87.41，2026-12-23）

## 0. 结论摘要

- **环境/规则**：工作根 `H:\File\DeepSeek\GTBox`（HEAD `97395f0d`）；安装版 `H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.41.0`，ProductVersion `1.87.41+45fb4a2c19190a30cc8d0c4374544a58d4708340`，SHA256 `839AE64686AB26DF890FE1A9174F84CB72A4E636636FDF643DEA4D6719CD87B3`。用户规则：**直接运行 `E:\Other\Game` 真实游戏 exe，不复制隔离副本、不额外备份、不编辑游戏**。未改产品/版本/未 commit/push/不联网；H 独立 data/home/evidence 在 audit `H:\File\DeepSeek\gtbox-audit-20261223\`；未启动任何 Debug GTBox，未触碰其它代理数据。全部测试轮无残留进程（见§4）。
- **被测 2 个真实未覆盖备用样本（均本地单机、非Arrival/Corrupting/Bastion/EroDungeons/Maze/COC2）**：
  1. **Magical Monstergirls Academy（GameMaker，真实目录0.182GB）—— H1.87.41 正常嵌入并渲染稳定；通过到首屏（OCR仅标题，边界）**。真实 `E:\Other\Game\SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe`（12,321,792B，FileDesc/Product=Magical Monstergirls Academy，Ver1.1.0.0，`GameMaker`字符串，`data.win`76.98MB+audiogroup*.dat）；H PID24824，t+4.88s起真实游戏PID1232，t+6.48s嵌入 `YYGameMakerYY` 子窗 title `Magical Monstergirls Academy ` **rect328,208,1264×686 client1264×686 winAspect1.8426**；t8~t60全 `foreignGtbox=[]`、fg=t8本游戏#1232/t16~60本H；H/游戏 Responding=True（游戏CPU2.41→12.50s、WS644→922.9MB/私893MB）；子窗恒 **luma77.35/std61.45/dark0.0187/white0.0024/colors405**（非黑/非白，稳定有内容）；host整窗OCR仅标题 `Magical Monstergirls Academy`（t8 74zh/57en，t16~60约53zh/28en），**子窗OCR空**，无可读菜单项；关闭 **927/927/927ms** 回原 ownPid=True、残留0、finally只杀H。
  2. **変態兎頭巾（WOLF RPG Editor ver2.23，真实目录0.090GB）—— 新 P1 候选：H1.87.41 能嵌入但子窗位置错位到宿主外，仅部分可见；两轮可复现；裸启同exe正常显示**。真实 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（6,365,184B，ProductName `WOLF RPG Editor` Ver2.23，Data/Config.exe/GuruguruSMF4.dll）。H宿主rect320,110,1280×860、内部Static容器rect328,140,1264×822；H嵌入子窗（cls/title为Shift-JIS乱码`怴婯僎乕儉 … F4:Change Display / F8:Change Info`）**rect=984,475,960×540 client960×540 winAspect1.7778，relL/T/R/B=664/365/-344/-45**——超出宿主右边344px、下边45px，大部分落在宿主外被裁切；H宿主截图 **luma180.65/std95.63/dark0.1252/colors431**，整窗OCR仅H自身标题/状态+从子窗露出部分读到 `目的地ä`；子窗整960×540裁切包含宿主外桌面，**子窗像素luma40.5~41.0/std55.2~56.0/dark≈0.292/colors687~698及OCR大量无关桌面文本被他方窗口污染，不能作WOLF画面证据，且未入仓库证据**。t8~t60全部 `foreignGtbox=[]`、fg=t8本游戏#18968/t16~60本H#10888；H Responding=True CPU6.42→6.53 WS253.8→250.7MB；游戏Responding=True但CPU自t8的10.39s至t60不再增加、WS≈228.3~229.6MB、线程62→46。关闭 **882/882/882ms** 回原 ownPid=True、残留0、finally只杀H。**WOLF r2复测**（H PID17532，click09:22:46）：游戏PID10920 t+0.71s起、t+0.71s嵌入子窗hwnd0x7F0812 **同一错误rect984,475,960×540**；t8~t32全foreign0/own fg；子窗luma41.03/41.02/41.04/41.03、std55.96~55.98、colors687~693；host OCR同只有H UI+`目的地ä`；关闭 **918/918/918ms** 回原 ownPid=True、残留0。→ **可复现H内子窗错位/被宿主裁切、仅部分游戏可见（非打不开/非H崩溃）；建议列WOLF/非Unity原生窗口布局新P1候选（根因未定位，无H错误日志）**。标题乱码在**裸启同样存在**，属WOLF/本机locale呈现，非H独有造成；不将乱码/样本自带文本当H翻译。
- **WOLF 裸启同真实exe对照**（独立 `bare-actual-generic17.ps1`，不经GTBox，隔离env audit home，仅清理自身PID23656）：t+0.58s出现原生窗口 `hwnd0x700814` 同乱码cls，title从`怴婯僎乕儉 System Start-up...`→t+2.39s `Starting up, initializing system`→t+4.84s `怴婯僎乕儉 F4:Change Display / F8:Change Info`；**窗口正常位于 rect464,219,976×579 client960×540**；t8~t44截图 **luma49.36→51.54→53.53→53.95→53.89→53.83等、std68.75~71.85、dark≈0.40、colors1001→916/915**，OCR可读 `F4:Change Display / F8:Change Info` 及游戏角色界面文字（en含 `STEALTH CHARM/NEGOTIAT/…/SAWATARI OKINA/136cm/1000/…`；zh有对应乱码噪声）；→原生960×540窗口在464,219正常显示游戏内容；H嵌入后却把它放到984,475且只部分落在宿主，佐证H布局异常而非样本损坏/全黑。
- **新P0/P1**：未发现打不开/黑屏/冻结/关闭残留类P0；**WOLF错位/裁切P1候选已即时消息lead（两轮复现）**；GameMaker样本无P0/P1。无死机/无残留；两真实游戏目录运行后新改文件数：Magical Monstergirls **0**；変態兎頭巾 **1（`Game.ini` 156B mtime 09:23:23，由游戏自身退出时写入，按用户规则不备份/不回滚）**。无游戏复制/备份。

## 1. 样本静态/安全检查

| 样本 | 真实exe/引擎/体积 | 本地安全确认 | 结果 |
|---|---|---|---|
| Magical Monstergirls Academy | `E:\Other\Game\SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe` 12.32MB；`data.win`76.98MB+`audiogroup1/2.dat`+ogg；GameMaker（exe含`GameMaker`）；目录0.182GB | 本地单机、无需网络/激活/登录；无repack未知loader；直接运行 | **H1.87.41干净轮通过首屏（OCR仅标题，未点/未验翻译）** |
| 変態兎頭巾 | `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe` 6.37MB，Product=WOLF RPG Editor Ver2.23；Config.exe299KB+Data/+GuruguruSMF4.dll；目录0.090GB | 本地单机、无需网络/激活；直接运行 | **H1.87.41两轮嵌入错位/裁切；裸启正常；P1候选** |

（上一轮COC2 Electron runner模型不匹配的更正见仓库HEAD `97395f0d`/lead报告；本轮专用runner只做非Electron native窗口，不把COC2旧结论带进来。SiNiSistar2因repack含未知baselib/Mod/占位文件仍按安全规则不测；本轮未跑其它样本。）

## 2. 方法/工具（独立文件，不改 run-actual-host.ps1）

- **未修改 `run-actual-host.ps1`**（electron-sunmeadow-dev同轮在改它）；本轮复制为独立 `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic17.ps1`：原旧triage runner体系，`$runnerRoot`=audit、标签改 `h18741`、`absExe` 直指真实E盘exe（`monstergirls`/`hentaiusagi`，engine entry generic/自定义）；H启动带 `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261223\data\<key>-h18741[-r2]`，临时 library.json 1条指向真实exe；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE→audit home；原UIA点击主窗「注入运行」、等待零GTBox（WaitFreeSec12；三H轮preexisting=[]/waited0）、多时点整窗/子窗copy pixels+OCR+procStats+foreground+foreignGtbox、关闭后finally只清本轮H+同目录真实游戏进程（无游戏副本）。
- 另复制 `bare-actual-generic17.ps1`（由bare-launch复制）：仅Key=hentaiusagi映射真实Game.exe，env home audit，真实窗口枚举/截图/OCR/自行结束自身PID23656；不经过H。未触及原 `bare-launch.ps1`。
- 辅助小工具（`run-actual-generic17.ps1`/`bare-actual-generic17.ps1`）均为新文件；`run-actual-host.ps1`保持原样。证据/截图只在audit；仓库只留小文本（无PNG/缓存/游戏副本/桌面OCR文本）。
- 无人工目视（模型不支持图像输入、modlens无provider）；结论来自窗口枚举/像素/OCR/几何/进程/日志。三个H轮均 `foreignGtbox=[]` 全时点、preexisting=[]无并发；无作废轮。WOLF子窗整rect裁切越界造成其OCR/像素含宿主机外桌面，该越界采样不作WOLF画面证据并已脱敏，仅用H宿主画面可见的`目的地ä`/几何/裸启对照作结论。

## 3. 实测细节

### 3.1 Magical Monstergirls Academy（GameMaker）— H1.87.41 干净轮
- 命令：`powershell -File H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic17.ps1 -Key monstergirls -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 12`
- 外部证据：`H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-host-monstergirls.log`、`...\evidence\monstergirls-h18741\`；仓库轻量：`evidence\round18\summary-round18.json`、`monstergirls-key-lines.log`、`monstergirls-t8/16/60.zh/en.ocr.txt`、`monstergirls-t16/60.child.zh.ocr.txt`（空）。
- 09:10:30.948验收H1.87.41；H PID24824；UIA点击09:10:38.079=True；t+4.88s（09:10:43.265）游戏`Magical Monstergirls Academy.exe` PID1232出现；t+6.48s（09:10:45.228）嵌入子窗 hwnd0x120DB6 `YYGameMakerYY` title`Magical Monstergirls Academy ` rect328,208,1264×686 client1264×686 winAspect1.8426 relL/T/R/B=8/98/8/76；H日志09:10:44 `嵌入宽高比：客户区1.842，窗口1.778，启动1.778 → 按原生比例等比`。

| 时点 | atSec | 子窗 luma/std/dark/白/色数 | host整窗OCR（zh/en摘要） | 子窗OCR | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | ~11.6? 见JSON | 77.35/61.45/0.0187/0.0024/405 | `MagicaI MonstergirIs Academy cal Monstergirls…`（74zh/57en，标题+噪声） | 空 | True/2.41s/644.2MB/616.2MB/49 | 游戏#1232 / [] |
| t16 | 16.x | 77.35/61.45/0.0187/0.0024/405 | 仅`Magical Monstergirls Academy`（53zh/28en）+噪声 | 空 | True/6.38s/922.4MB/892.9MB/34 | 本H#24824 / [] |
| t24 | 24.x | 77.35/61.45/0.0187/0.0024/405 | 同上 | 空 | True/7.34s/922.9MB/893.4MB/32 | 本H / [] |
| t32 | 32.x | 77.35/61.45/0.0187/0.0024/405 | 同上 | 空 | True/8.50s/922.9MB/893.4MB/32 | 本H / [] |
| t45 | 45.x | 77.35/61.45/0.0187/0.0024/405 | 同上 | 空 | True/10.53s/922.9MB/893.4MB/32 | 本H / [] |
| t60 | 60.x | 77.35/61.45/0.0187/0.0024/405 | 同上 | 空 | True/12.50s/922.9MB/893.4MB/32 | 本H / [] |

- H Responding=True CPU6.06→6.91s WS250.7→253.2MB；游戏Responding=True全程、CPU持续增长、WS/私有上升后稳定，未冻结。子窗画面6帧像素完全相同（luma77.35、std61.45、405色、非黑/白，0.24%白点），有实际渲染内容；host整窗OCR只读到标题（无菜单可读文本），子窗OCR空；无error串。未见Player.log/Output_log等（GameMaker样本无落盘日志于证据目录）。
- 关闭：gameGone=hostGone=mainForeground **927ms**、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#24824）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=24824。真实游戏目录新修改文件 **0**。
- **判定：通过到游戏首屏（嵌入正常、稳定非黑有内容、可关闭回原无残留）；OCR边界仅标题，未点任何菜单/未验翻译/存档/缩放。无P0/P1。**

### 3.2 変態兎頭巾（WOLF RPG Editor ver2.23）— H两轮错位/裁切P1候选 + 裸启正常对照
- 外部证据：`...\logs\r18-host-hentaiusagi.log`、`r18-host-hentaiusagi-r2.log`、`r18-bare-hentaiusagi.log`；`...\evidence\hentaiusagi-h18741\`、`hentaiusagi-h18741-r2\`、`bare-hentaiusagi-h18741-r1\`；仓库轻量：`evidence\round18\summary-round18.json`、`hentaiusagi-key-lines.log`/`hentaiusagi-r2-key-lines.log`（已去桌面污染行/脱敏）、`wolf-r1/r2-t*.zh/en.ocr.txt`（仅host OCR）、`wolf-bare-shot001/004/007.en/zh.ocr.txt`、`wolf-bare-timeline.txt`。
- **H r1**（H PID10888，09:12:31.185 UIA点击；H Responding=True CPU6.42→6.53 WS253.8→250.7）：游戏`Game.exe` PID18968 t+1.29s（09:12:32.798）；t+6.11s（09:12:37.849）检出并嵌入子窗 `hwnd0x860B92` cls=`怴婯僎乕儉  System Start-up. This process could take a few moments.` title=`怴婯僎乕儉          F4:Change Display / F8:Change Info` **rect984,475,960×540 client960×540 winAspect1.7778 relL/T/R/B=664/365/-344/-45**；H日志09:12:33 `嵌入宽高比：客户区1.778，窗口1.686，启动1.778 → 按设计比例等比处理`。宿主主窗口rect320,110,1280×860、内部Static rect328,140,1264×822。宿主整窗截图6帧恒 **luma180.65/std95.63/dark0.1252/colors431**，host OCR zh仅 `変態兎頭巾 已… 目的地ä`（`目的地ä` x678,y583 对应子窗rel14,218，说明只露出子窗左上局部），en空/无菜单可读。子窗整rect越界包含桌面，像素≈40.5/55.2/695、OCR为无关桌面文本，**污染不作WOLF画面证据且未入仓库**。游戏Responding=True但CPU10.39s自t8至t60不变、WS229.6→228.3MB、线程62→47→49→46（H内空闲/停滞观感，不能排除等待输入；非Responding=False）。t8~t60 foreignGtbox=[]；fg t8本游戏#18968、t16~60本H#10888。关闭：**882/882/882ms**、returnedToMain=True、ownPid=True（本H#10888）、残留0、finally仅杀H10888。
- **H r2**（H PID17532，09:22:46.704点击；游戏PID10920 t+0.71s、嵌入t+0.71s hwnd0x7F0812同cls/title **同rect984,475,960×540**）：t8~t32全foreignGtbox=[]、preexisting=[]、fg t8本游戏#10920/t24首次own H；子窗像素 luma41.03/41.02/41.04/41.03、std55.96~55.98、dark0.2927/287?、colors687~693（越界桌面混入，仅示采样污染）；host OCR同仅`変態兎頭巾…目的地ä`/噪声；关闭**918/918/918ms**、returnedToMain=True、ownPid=True（本H#17532）、残留0、finally仅杀H。两轮独立复现同一错误rect984,475。
- **裸启对照**（09:20:24.846 PID23656；`bare-actual-generic17.ps1 -Key hentaiusagi -WaitSec 46 -ShotTimes '6,12,18,24,30,38,44'`）：原生窗口 `hwnd0x700814` cls同乱码，**rect464,219,976×579 client960×540**；t+0.58 title`怴婯僎乕儉 System Start-up...`→t+2.39 `Starting up, initializing system`→t+4.84 `F4:Change Display / F8:Change Info`；截图t≈8/14/20/26/32/38/43s：**luma49.36/51.54/53.53/53.95/53.89/53.9附近/std68.75~71.85/dark≈0.40/colors1001,981,922,916,915…**；OCR en `F4:Change Display / F8:Change Info … STEALTH CHARM … NEGOTIAT … SAWATARI OKINA 136cm … STR NGER ZER …`，zh对应角色界面文本(有乱码)；**裸启正常显示游戏角色界面**。脚本END后只杀自身PID23656；未改原件/无H参与。标题乱码在裸启同样存在。
- **副作用**：真实游戏目录 mtime≥09:06 新改文件 **1**：`Game.ini` 156B mtime09:23:23（r2退出时WOLF自身写入；符合用户直接真实变更规则，未备份/未回滚/未编辑）；无其它文件变化。
- **判定/归类**：H1.87.41能嵌入WOLF的960×540原生窗口且H/游戏Responding=True、关闭回原/残留0（非P0黑屏/卡死/残留）；但子窗绝对rect984,475相对宿主rect320,110,1280×860严重错位（向左宿主内只到x1600、实际子窗到x1944；下表到y1015>宿主y970），**大部分窗口越界被裁切/仅右下部分露在宿主内**，H宿主整窗OCR仅能见H自己的UI与`目的地ä`，子窗整rect采到桌面。两轮复现，裸启同exe在464,219正常显示游戏界面→**建议列WOLF/非Unity原生窗口在H内布局的新P1候选（根因未定位；无H错误日志；不是样本损坏，不是runner丢overlay的旧COC2问题模式；本样本子窗确实在宿主Static下但位置/适配错误）**。未点任何游戏按钮/未验翻译；H/游戏日志无error；无人工目视。

## 4. 进程/副作用/边界

- 无游戏复制/无备份；未修改游戏exe或data.win/Data；未编辑任何游戏文件；只直接运行真实exe。真实目录新改文件：Magical Monstergirls 0；変態兎頭巾 Game.ini 156B（游戏自身，09:23:23）。其余H/Electron用户数据在audit隔离home/data，无真实用户LocalLow改动记录。
- 三个H轮均preexistingGtbox=[]、waitedForFreeSec=0、所有采样时点foreignGtbox=[]；未启动Debug GTBox，无污染轮作废（WOLF子窗越界采到桌面不属于foreignGtbox；该部分采样已剔除/脱敏）。bare轮先检查无GTBox才启动。
- 收尾（09:27-09:45）系统无本轮GTBox/Game/Magical等残留；两H样本关闭时ownPid=True/residual=[]/finally killedGamePids=[]；bare只杀自身PID23656。未动其它代理进程/数据。
- 未验：两样本均未点菜单/未进正文/未验翻译/存档/缩放/输入法/长稳；Magical Monstergirls只到首屏且OCR仅标题（无菜单文本）；WOLF游戏内容在H内仅部分可见、根因未定位、H内游戏CPU在t8后不再增加（是否游戏等待输入/初始化未验）；裸启截图OCR含游戏成人角色文字（仅用于对照证明正常显示，不作内容翻译）；无人工目视。

## 5. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage18-2026-12-23.md` |
| 工具（新增独立文件，未改run-actual-host.ps1） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic17.ps1`、`bare-actual-generic17.ps1` |
| 仓库轻量证据（104,907B纯文本/28文件） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round18\{summary-round18.json, monstergirls-key-lines.log, monstergirls-t*.ocr.txt, hentaiusagi-key-lines.log, hentaiusagi-r2-key-lines.log, wolf-r1/r2 host OCR, wolf-bare-shot001/004/007 OCR, wolf-bare-timeline.txt}`（WOLF子窗桌面污染OCR已移除、summary相应脱敏；无PNG/缓存/副本） |
| 外部完整证据/日志 | `H:\File\DeepSeek\gtbox-audit-20261223\logs\{r18-host-monstergirls.log, r18-host-hentaiusagi.log, r18-host-hentaiusagi-r2.log, r18-bare-hentaiusagi.log}`；`...\evidence\{monstergirls-h18741, hentaiusagi-h18741, hentaiusagi-h18741-r2, bare-hentaiusagi-h18741-r1}\`；隔离data/home `...\{data,home}\...` |
| 真实exe | `E:\Other\Game\SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe`；`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（原样运行；WOLF仅自身写Game.ini） |
| 前轮 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage16/17-2026-12-23.md`；Round17 COC2更正在仓库HEAD 97395f0d/相关报告 |
