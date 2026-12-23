# 真实库新样本 Triage Round19（task-188，H 1.87.43，2026-12-23）

## 0. 结论摘要

- **环境/规则**：工作根 `H:\File\DeepSeek\GTBox`（HEAD `2cc2c559`）；安装版 `H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.43.0`，ProductVersion `1.87.43+7973c1b302b7b965369bd6bdfe5f60c9c6df0938`，SHA256 `6BBAAD139F354D560F67CE9E0870421BACF43704F9FB9199CB5B65017D609A91`。用户规则：**直接对 `E:\Other\Game` 真实游戏运行，不复制隔离副本、不额外备份、不编辑游戏**；H用独立 `GTBOX_DATA_DIR`/home/evidence 于 `H:\File\DeepSeek\gtbox-audit-20261223\`。未改产品/版本/未 commit/push/不联网；未启动任何 Debug GTBox；未触碰 generic 代理正在测的 WOLF/其它代理数据。
- **本轮实测 2 个真实未覆盖新引擎样本（均直接真实 exe，无副本），H1.87.43真实UI「注入运行」均成功嵌入并显示内容；无新P0/P1**：
  1. **IsekaiNTRInn（PyInstaller/Python 3.11 + pygame/SDL2，真实目录3.788GB）—— 干净有效轮；通过到游戏标题/开始屏（OCR可读“按任意键继续”/版本；有重型内存观察）**。真实 `E:\Other\Game\SLG\[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～\IsekaiNTRInn.exe`（13,796,745B，含PyInstaller/python311；`_internal` 有 python311.dll/SDL2/pygame等；`settings.json`本地语言/分辨率设置，未见网络/激活要求；未运行同目录`IsekaiNTRInnPatcher.exe`/未解压`patch_latest.patch`）。H PID21332，t+3.05s真实游戏PID23232出现，t+8.04s嵌入`pygame`窗口title`IsekaiNTRInn`；**初始检出rect320,109,1936×1119 client1936×1119（超出宿主，尚未relayout的短暂帧；t8子窗整rect采样混入宿主外桌面文本，已作废/脱敏）**；随后 **t16/t24/t32 子窗已归一为 rect328,195,1264×711 client1264×711 winAspect1.7778 relL/T/R/B=8/85/8/64**（H宿主内部Static rect328,140,1264×822），H日志`客户区1.778，窗口1.730，启动1.778 → 按设计比例等比处理`。**t24为完整干净帧**：`foreignGtbox=[]`、fg=本H#21332；t16/t32 `foreignGtbox=[]` 且像素/OCR与t24一致，但采样瞬间前台为桌面其它应用（PowerToys.MouseWithoutBordersHelper / DeepSeek Harness，非外来GTBox；仅注记不全算own fg）；t8 initial oversized帧child OCR不作证据。
     - 画面（归一后）：子窗 t16/t24/t32 **luma145.72/147.04/145.82、std72.09/70.37/71.75、dark0.0179/0.0039/0.0130、white≈0.07、colors1476/1472/1496**（明亮彩色标题画面）；host整窗 luma159.44/159.47/159.86、std≈74、dark≈0.003~0.008、colors1392/1386/1381。整窗+子窗OCR（t16/t24/t32）读到标题`[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～`、`按任意键继续`及版本`v1.1.14`（OCR对中日文字有噪声；t8 host OCR为`NOW Loading.`）。无error/异常串。
     - 进程：H Responding=True CPU7.22→7.77→7.91→7.95s WS252.9→251.8MB、线程22→15；游戏 `IsekaiNTRInn.exe` Responding=True、CPU2.38→54.17→85.39→89.42s、**WS 206.7→3128.4→5672.3→5670.7MB、私有1141→4092→6686MB**（3.788GB资源加载，内存占用很大但Responding=True且CPU持续工作，未冻结；H自身内存正常）。未取得Player.log（PyInstaller无日志落盘于证据目录）；libpng sRGB warning为游戏图标警告非H异常。
     - 关闭：**gameGone=hostGone=mainForeground=1502ms**、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#21332）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=21332。真实游戏目录新改文件数 **0**。
     - **判定：通过到标题/开始屏（按H原生比例等比归一1264×711、彩色有内容、OCR可读中文提示、关闭回原无残留）；仅首屏，未按任意键进入正文/未点Patcher/未验翻译/存档/缩放；无P0/P1。P2观察：加载期私有/WS峰值约6.7GB/5.67GB、首帧一度1936×1119超出宿主后被归一（短暂，不作布局缺陷）。**
  2. **ERAGame era-ntr-master（Emuera.NET 1.824，Windows Forms .NET 文本游戏引擎，真实目录0.066GB）—— 干净有效轮；通过到Emuera游戏文本开始屏**。真实 `E:\Other\Game\合集\ERAGame\Other\era-ntr-master\Emuera.NET 1824+v22+EMv18+EEv53.exe`（3,010,070B，ProductName Emuera，FileVersion1.824.0.0；同目录仅Emuera配置文件/CSV/ERB/sav等文本资源，无网络/激活要求；本地单机）。H PID21860，t+2.90s游戏PID14440出现；**t+15.57s嵌入 `WindowsForms10.Window.8.app.0.39490e2_r3_ad1` title`Emuera` rect328,246,1264×610 client1264×610 winAspect2.0721 relL/T/R/B=8/136/8/114**（H宿主内部Static rect328,140,1264×822；H日志`客户区2.074，窗口2.006，启动1.778 → 按原生比例等比处理`）。t8 H占位页（host luma234.46/61色），t16/24/32/42全foreignGtbox=[]、fg=t16本游戏#14440/t24~42本H#21860（完全自身）。H Responding=True CPU5.72→6.61→6.64→6.66s WS252.1→253MB；游戏 Responding=True CPU56.77→59.98→60.47→60.92s、WS1100.5(初始)→247.8→240.0→240.2MB、私有1400→186→178MB（加载完成后回落正常）。
     - 画面/OCR：t16 初次加载/警告屏 **luma26.81/std69.60/dark0.8435/white0.0236/colors65**（OCR显示Emuera引擎/脚本警告：`警告Lv1 ... 外衣1.csv 第240行 加载指定的文件失败 外衣1.webp ... Replace.csv`等游戏资源缺失警告，但进程继续）；**t24/32/42稳定文本屏 luma17.9/std60.38/dark0.8995/white0.0236/colors87~88**（host整窗luma77.83/std109.47/dark0.6321/colors154—H容器周边较亮+子窗深色文本区；**深色文字画面但非黑屏：OCR可读大量文字**）；子窗OCR（t24~42约484~486字）及host整窗OCR（约556~558字）可读繁体中文游戏欢迎/发布说明：`淫妖蟲 / 本作品尚無遊戲性，遊戲進度只到初始選擇角色設定那…`、`劇情開始、載入遊戲、作者…`及Telegram/Discord文字链接（**仅游戏画面自带文字；本轮未点击/未联网/未打开链接**）；t24窗口title变为`era淫妖蟲NTR (開發中)`。OCR t16的webp警告为样本自身资源问题、不是H崩溃/错误，不判H故障；t24起稳定文本屏正常显示。无H error日志。
     - 关闭：**gameGoneMs=322 hostGoneMs=324 mainForegroundMs=324**、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#21860）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=21860。真实游戏目录新改文件 **1：`profile` 51,532B mtime11:20:58**（Emuera自身写入的游戏profile；按用户直接真实变更规则未备份/未回滚/未编辑）；无其它文件变化。
     - **判定：通过到Emuera文本开始屏（原生2.0721宽窗按H等比嵌入居中1264×610、文本可读、Responding=True、关闭回原无残留）；仅首屏，未点“劇情開始/載入遊戲”等进正文、未验翻译/存档/缩放。无P0/P1；P2/样本自身观察：Emuera log显示若干游戏资源缺失警告(外衣1.webp/Replace.csv等)但继续到开始屏；window深色文本界面（colors87/88、dark0.8995）由OCR大量文字证明非黑屏。**
- **Skips（静态安全否决，未运行，不凑数）**：
  - **OkazuMaker（`合集\New\[SLG.汉化] 3D定制配菜制作器…\GameCore\3D Custom Okazu Maker.exe`，Unity+MelonLoader 3.47GB）**：根`玩前先看.txt`明确写“游戏采用DLL注入模式，可能会被杀毒软件误杀”；`GameCore`含隐藏属性 **`version.dll` 10,810,880B** + `MelonLoader` + `Mods\SuciTrans_MonoPlugin.dll`/`SuciTrans_Cache.txt`/`COM_logo_251018.png`/`sucifont.bundle`，另有外层`开始游戏(中文版).exe` 11.2MB launcher；属未知DLL注入/二次汉化加载器、有可疑保护/示例文件，**按任务安全规则跳过未执行**（未运行launcher/main/任何组件）。
  - **八星帝汉化 HSP（`SLG\八星帝\汉化版\…\rai8.exe` 2.994MB+winmm.dll/hsp*/overlay等，3.371GB）**：`游玩前说明.txt`自述“系统被破解修改”“winmm.dll容易被杀毒软件报病毒…不敢保证二次传播是否有人加入真病毒”；来源/二次传播不可保证，**安全跳过未执行**。
  - 未选SiNiSistar2（上轮已因baselib/repack跳过）、未测试Arrival/Corrupting/Bastion/EroDungeons/Maze/COC2/Sunmeadow/Magical Monstergirls/WOLF（本轮避开WOLF，generic代理同轮在测）；其它候选（UTW等）未选。

## 1. 静态核查/安全

| 样本 | 真实路径/大小/引擎线索 | 本地单机/安全判断 | 结果 |
|---|---|---|---|
| IsekaiNTRInn | `E:\Other\Game\SLG\[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～\IsekaiNTRInn.exe` 13.8MB；`_internal` python311.dll 5.76MB+SDL2.dll/SDL2_mixer/pygame等；目录3.788GB（含patch_latest.patch128MB/Patcher exe未用）；`settings.json`为本地语言zh_CN/分辨率/音量，无网络凭据 | PyInstaller one-folder本地pygame游戏，无需网络/登录/激活；未选Patcher/未解压rar | **H1.87.43直接注入通过到开始屏** |
| ERAGame era-ntr-master | `E:\Other\Game\合集\ERAGame\Other\era-ntr-master\Emuera.NET 1824+v22+EMv18+EEv53.exe` 3.01MB；Product Emuera1.824；CSV/ERB/resources/sav；目录0.066GB | 开源Emuera引擎本地文本游戏，无需网络/激活（游戏文字含Telegram/Discord仅为介绍链接，未点/未联网） | **H1.87.43直接注入通过到文本开始屏** |
| OkazuMaker | 见§0 Skips | 明确DLL注入警告+隐藏version.dll/MelonLoader/SuciTrans | **跳过未运行** |
| 八星帝HSP | 见§0 Skips | 破解修改+winmm.dll杀软报毒不确定 | **跳过未运行** |

## 2. 方法/工具（未改产品与host脚本）

- **未修改 `run-actual-host.ps1`/`run-actual-host-debug.ps1`**；本轮复制独立 `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic18.ps1`（基于本代理Round18的 `run-actual-generic17.ps1`；未改它）：`$runnerRoot`=audit、标签 `h18743`、新增 `isekai`/`eraemu` 两条 `absExe` 直指真实E盘exe（engine entry generic/自定义，isolated data library 1条指向真实exe）；环境APPDATA/LOCALAPPDATA/TEMP/USERPROFILE→audit home；H启动带`GTBOX_DATA_DIR=...\data\<key>-h18743`；原UIA点击H真实主窗「注入运行」、等待零GTBox（WaitFreeSec12；两轮preexisting=[]/waited0）、多时点截图/像素/OCR/procStats/foreground/foreignGtbox、UIA关闭验证、finally只清本轮H+同目录真实游戏进程；无任何游戏复制/备份/编辑。
- 真机前确认GTBox=0、目标游戏进程=0；未启动debug GTBox；两H轮foreignGtbox全时点为[]；Isekai t16/t32采样瞬间 foreground=外部桌面应用（PowerToys/DeepSeek Harness，非GTBox/非外来游戏），仅作注记；t24为own H完整干净帧；Isekai t8初始超宽rect的子窗crop混入桌面文本已移除仓库证据/脱敏，不作游戏画面证据；Emuera全程own fg/game。
- 无人工目视（模型不支持图像输入、modlens无provider）；结论来自窗口枚举/像素/OCR/几何/进程/日志。外部日志 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r19-host-{isekai,eraemu}.log`；完整证据audit `evidence\{isekai-h18743,eraemu-h18743}`；仓库轻量 `tools\compat-library-triage5\evidence\round19\`（纯文本）。

## 3. 逐样本明细

### 3.1 IsekaiNTRInn（PyInstaller/pygame，3.788GB）
- 命令：`powershell -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic18.ps1 -Key isekai -SampleOffsets '8,16,24,32,45,60,80,100' -WaitSec 110 -WaitFreeSec 12`
- 验收/H启动11:17:32.188（H PID21332）；UIA点击11:17:39.312；11:17:42.662 t+3.05s游戏`IsekaiNTRInn.exe` PID23232（parent21332）真实路径；11:17:47.887 t+8.04s嵌入子窗 hwnd0x2D07A8 cls`pygame` title`IsekaiNTRInn` **初始rect320,109,1936×1119 client1936×1119**；H日志11:17:47 `嵌入宽高比：客户区1.778，窗口1.730，启动1.778 → 按设计比例等比处理`。注意t8标签实际因首次OCR对1936×1119大图耗时~69s，在11:18:48才落盘，t16标签atSec=70.27s/t24=104.93/t32=109.21（详见JSON elapsed）：
  - t8（11:18:49子窗截图）：host luma38.45/std86.02/dark0.8088/54色，host OCR含`[SLG.官中] 異世界NTR旅館 … NOW Loading.`；**子窗rect仍1936×1119超出宿主320,110,1280×860，child整rect采样包含宿主外桌面文字，作废/已脱敏**；游戏Responding=True CPU2.38s WS206.7MB/私有1141.3MB。
  - **t16（11:19:24）**：子窗已归一 **rect328,195,1264×711 client1264×711 aspect1.7778 rel8/85/8/64**（hostDescendant Static328,140,1264×822+pygame328,195,1264×711）；子窗 **luma145.72/std72.09/dark0.0179/white0.0734/colors1476**；host整窗 luma159.44/std74.03/dark0.0079/colors1392；host OCR `[SLG.官中] 異世界NTR旅館 … 的邑女未加知、間0奪b机℃、〈一濱任意鍵继绘思妩L14`（噪声；含“任意键继续”/版本v1.1.14）；子窗OCR 41字中文同标题/继续提示；游戏CPU54.17s WS3128.4MB/私有4092.8MB；fg=`PowerToys.MouseWithoutBordersHelper#17376`（外部桌面应用瞬时，foreign0）。
  - **t24（11:19:25-28）**：子窗同rect1264×711；子窗 **luma147.04/std70.37/dark0.0039/white0.0744/colors1472**；host luma159.47/std74.07/dark0.0079/colors1386；host/子窗OCR含标题+`按任意键继续`+`v1.1.14`（子窗67字、host65字；中文OCR有噪声）；游戏CPU85.39s WS5672.3MB/私有6686.1MB；**fg=GTBox#21332 own H，foreign=[]（完整干净帧）**。
  - **t32（11:19:29-32）**：子窗同rect；**luma145.82/std71.75/dark0.013/white0.0742/colors1496**；host luma159.86/std73.43/dark0.0029/colors1381；OCR含`任意鍵繼續`/`按任意键继续`+`v1.1.14`；游戏CPU89.42s WS5670.7MB/私有6680.9MB；fg=`DeepSeek Harness#2892`（本机桌面应用瞬时，foreign0）。
  - 其余t45~t100因WaitSec110与长OCR耗时未及采样即关闭（不捏造数据）。H全程Responding=True CPU7.22→7.77→7.91→7.95s WS252.9→248.9→251.7→251.8MB 线程22→14~15。
  - 关闭11:19:37.868：`gameGoneMs=1502 hostGoneMs=1502 mainForegroundMs=1502`、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#21332）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=21332。真实游戏目录新改文件 **0**。
  - **结论：H1.87.43能正常嵌入PyInstaller/pygame真实exe；加载后自动归一1264×711/1.7778，标题/开始屏彩色可读（OCR“按任意键继续”），关闭151?实1502ms回原无残留。P2观察：私有约6.7GB/WS约5.67GB加载峰值很大但回应正常；最初短暂1936×1119超宿主后归一，不是持续错位；无新P0/P1。** 未按键/未点Patcher/未验正文翻译。

### 3.2 ERAGame era-ntr-master（Emuera.NET 1.824，WinForms）
- 命令：`...\run-actual-generic18.ps1 -Key eraemu -SampleOffsets '8,16,24,32,42' -WaitSec 50 -WaitFreeSec 12`
- H验收11:20:27.929（H PID21860）；点击11:20:34.960；11:20:38.157 t+2.90s游戏PID14440（真实路径`era-ntr-master\Emuera.NET 1824+v22+EMv18+EEv53.exe`）；11:20:51.056 **t+15.57s嵌入子窗 hwnd0xB0D98 cls`WindowsForms10.Window.8.app.0.39490e2_r3_ad1` title`Emuera` rect328,246,1264×610 client1264×610 winAspect2.0721 relL/T/R/B=8/136/8/114**；H日志11:20:50 `嵌入宽高比：客户区2.074，窗口2.006，启动1.778 → 按原生比例等比处理`。
  - t8（elapsed9.01s）：H占位页 host luma234.46/std29.92/dark0/61色；无子窗；fg own H#21860；游戏Responding=True CPU0.06s WS19.3MB。
  - **t16（elapsed20.20s）**：子窗1264×610；**luma26.81/std69.60/dark0.8435/white0.0236/colors65**；host整窗luma79.05/std110.21/dark0.638/colors143；OCR显示Emuera引擎加载/警告屏：`警告Lv1 ... 外衣1.csv 第240行 加载指定的文件失败 外衣1.webp ... Replace.csv ...`（游戏资源缺失警告）并显示`Emuera.NET 1.824+v22+EMv18+EEv53`；子窗OCR1183字、host OCR572字；游戏CPU56.77s WS1100.5MB/私有1400.2MB；fg=本游戏#14440，foreign0。
  - **t24/t32/t42（elapsed25.02/32.96/42.88s）**：子窗稳定 **luma17.9/std60.38/dark0.8995/white0.0236/colors87→88→88**；host整窗luma77.83/std109.47/dark0.6321/colors154（稳定）；标题变为`era淫妖蟲NTR (開發中)`；子窗OCR484~486字/host OCR556~558字，可读游戏欢迎文字：`淫妖蟲 / 本作品尚無遊戲性、遊戲進度只到初始選擇角色設定那…`、`劇情開始、載入遊戲、作者…`及Telegram/Discord链接文字（仅显示；未点击未联网）；游戏CPU59.98→60.47→60.92s WS247.8→240.0→240.2MB/私有186→177MB、线程33→34→21；fg=本H#21860，foreign0；游戏Responding=True、H Responding=True（CPU6.61→6.64→6.66s WS253→253MB）。
  - 关闭11:21:24.237：`gameGoneMs=322 hostGoneMs=324 mainForegroundMs=324`、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#21860）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=21860。真实游戏目录新改文件 **1：`profile` 51,532B mtime11:20:58**（Emuera自身写profile；用户规则允许直接真实变更，未备份/未回滚/未编辑）。其它文件0。
  - **结论：H1.87.43能正确嵌入Emuera.NET WindowsForms窗口，按原生2.0721比例等比1264×610居中（relL/T/R/B8/136/8/114）；游戏文本开始屏可读（繁体中文欢迎/剧情开始/载入游戏），深色主题但非黑屏；t16资源webp警告为样本自身内容、不阻止到开始屏；关闭322~324ms回原无残留；无P0/P1。**

## 4. 副作用/边界与未验

- 无游戏复制/备份/编辑；直接运行真实exe。两个真实游戏目录运行后新改文件：IsekaiNTRInn **0**；era-ntr-master **1（profile 51,532B由Emuera自身写）**。其它真实目录未动；H独立data/home均在audit；其它代理数据未触；未联网（游戏文字内链接未访问）。两H轮preexisting=[]/waited0，所有时点foreignGtbox=[]，未启动Debug GTBox；无污染轮作废；Isekai t8超宽子窗crop桌面混入已剔除/脱敏，t16/t32外部桌面前台仅注记；t24完整干净帧；Emuera全程own。收尾系统无本轮GTBox/目标游戏残留。
- 未验：两样本均未点菜单/按键进入正文（Isekai仅`NOW Loading`→标题/`按任意键继续`；Emuera仅欢迎/开始屏未点`劇情開始`等）；未验翻译/存档/缩放/输入法/长稳；Isekai未运行Patcher/未验证其补丁；未取得Player.log；Isekai内存峰值大但未测长时间稳定性；Emuera引擎警告webp缺失原因未查（样本自身资源/版本，不是H）；无人工目视，OCR对中日文有噪声，不把游戏自带中文/版本文字当H翻译；Skips OkazuMaker/Hachisei未运行仅静态安全否决；无新P0/P1/P2升级（Isekai内存与短暂超宽、Emuera深色/警告作观察记录）。

## 5. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage19-2026-12-23.md` |
| 工具（新增独立，未改host脚本） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-generic18.ps1`（h18743，isekai/eraemu absExe；未改run-actual-host.ps1/run-actual-host-debug.ps1） |
| 仓库轻量证据（81,533B纯文本/28文件） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round19\{summary-round19.json(43.7KB), isekai-key-lines.log, eraemu-key-lines.log, isekai-t8/16/24/32.zh/en.ocr.txt, isekai-t16/24/32.child.zh.ocr.txt, eraemu-t8/16/24/32/42.zh/en.ocr.txt, eraemu-t16/24/32/42.child.zh.ocr.txt}`（Isekai t8受污染child OCR未归档、summary脱敏；无PNG/缓存/副本） |
| 外部完整证据/日志 | `H:\File\DeepSeek\gtbox-audit-20261223\logs\r19-host-isekai.log`、`r19-host-eraemu.log`；`...\evidence\{isekai-h18743,eraemu-h18743}\`；隔离data/home `...\{data,home}\...` |
| 真实exe | `E:\Other\Game\SLG\[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～\IsekaiNTRInn.exe`；`E:\Other\Game\合集\ERAGame\Other\era-ntr-master\Emuera.NET 1824+v22+EMv18+EEv53.exe`（原样运行；Emuera仅自身写profile） |
| 前轮/参考 | `docs\evidence\library-actual-triage16/17/18-2026-12-23.md`；Round17 COC2更正在HEAD等报告 |
