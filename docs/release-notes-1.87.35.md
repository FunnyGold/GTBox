# GTBox 1.87.35 更新说明（新导入游戏兼容性第 15 轮 / Round 19，ponytail）

本版完成 Round 19：**GodotRunCopy 旁置副本加安全上限/保守跳过纯日志崩溃截图目录**（ponytail-review 最后一项 P2，四真实Godot桶回归通过）；Godot原生桥M12实验把map容量 **8→64槽**（真实Mobhent 58条applied/OCR 10+中文标签、Justan 47条applied/OCR五中文菜单、热重载通过）；Electron真机**到达Claire菜单→真实点Chat完成对话**并修正ask前提：`.lu-dialog__ask-text`属StoryRunner故事选择提示，不在Claire Chat路径（无产品改动）；H库覆盖 **69已测/9部分/2未测**，RH2通过，Arrival H/裸启均暗屏待定非H独有P0。仍为本地版本，未push/Release/签名。

## 1. P2最后一项：GodotRunCopy旁置复制安全上限/跳过非运行目录
报告 `docs\evidence\godot-runcopy-guard-2026-12-22.md`；产品改动 `GodotRunCopy.cs`(+134/-14)、新增`SelfTest.GodotRunCopyGuard.cs`6断言+`SelfTest.cs`1行调用，未改其它引擎。
- **旧风险**：递归复制exe同目录全部非reparse文件/目录仅排除`.pck/.lnk/.tmp/gtbox_overlay*/.git/gtbox-run*`，screenshots/logs/saves/mods亦复制且每次Build先删旧run-copy，无大小/数量上限。
- **最小实现**：
  - 上限 `MaxCompanionBytes=2GiB`、`MaxCompanionFiles=20,000`（只计待复制旁置，不含exe/pck；`Build`追加可选上限参数仅供单测小上限复现）。
  - 保守跳过：顶层`screenshots/screenshot/logs/log/crashes/crashdumps/crash_dumps/crash/temp/tmp/cache/.cache/.godot`及`Monosnap*`目录；任意层`*.log/*.dmp/*.mdmp/Monosnap*`文件。**Mods/Wallpapers/Licenses/saves不按名猜删**（计入上限）；保留原排除与reparse不跟随。
  - 不静默：跳过项进度告警并写`meta.SkippedCompanions`；meta新增`CompanionFiles/CompanionBytes`。
  - 超限：删除旧副本前只读预扫描，超限直接失败并列数量/字节/上限与最大5个待复制文件，**原目录与旧副本均保留**；复制期实际字节再超限抛错并`CleanupFailedDir()`清半成品，不半复制后启动。
- **真实样本只读统计**：pone/Mobhent/BDCC无旁置；GoingFlat旁置10文件/131,810B（licenses+说明文档，极小保留）；Byte旁置**195文件/83,426,849B**，其中必需`geqo…dll`1,044,688B + `data_DesktopPets_windows_x86_64`187文件/82,353,915B，Mods仅616B README、Wallpapers9,190B、Licenses18,440B。五原件均无顶层screenshots/logs/saves大目录。
- **单测**：6条PASS——Byte式必需DLL/data/Mods/Wallpapers/Licenses字节一致保留；约2.3MB合成screenshots/logs/crashdumps/temp/*.log/*.dmp/Monosnap*被跳过并在进度+meta明示；junction不跟随；字节超限(1.5MB>1MB)与文件数超限(5>3)均在删旧副本前失败且旧sentinel保留；默认上限充足。**Debug selftest 1490/1490 PASS**（基线1484+6；selftest-20261222-203517.log）。
- **真实回归（4桶，隔离data/原件只读）**：Mobhent新守卫run-copy exit0 26.3s写7987/46旁置0/0→标题Mobhent自然exit0；BDCC exit0 9.4s写210/1→标题BDCC(DEBUG)自然exit0；**Byte** exit0 36.8s写4，旁置195/83,426,849 data187+geqo DLL+Mods/Wallpapers/Licenses全保留无跳过→标题DesktopPets自然exit0无DLL缺失；**GoingFlat** exit0 37.0s写21920/3，旁置10/131,810 licenses+文档保留→标题Going Flat OCR成人确认页自然exit0。pone本轮只读统计未重建启动；GoingFlat/Byte仅启动到标题/自然退出，未重复语言切换/EULA验收。
- **风险/未修**：同名顶层目录（如screenshots/logs）若某游戏放了运行必需数据会被跳过；复制中途TOCTOU超限路径已实现但未做竞争单测；Mods/saves等超大会显式失败（旧副本保留）而非自动跳过；未做用户可选复制配置UI/未优化InspectI18nRuntime重复扫描。工具`tools\compat-godot-native\scan_runcopy_sidecars.py`只读统计。

## 2. Godot原生桥M12（experimental）：map容量8→64槽，真实多标签中文/热重载
报告 `docs\evidence\godot-native-bridge-m12-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m12\`；仅experimental，不改主产品/版本。
- **容量链路评估/最小改动**：原`bridge`的`g_pinned_data/hash`已按`GTBOX_MAP_MAX`参数化；injector两处map限额/边界统一宏；共享头4096仅容8×400B → 同步升版`version2→3`、`header4096→32768`、**`GTBOX_MAP_MAX→64`**、slots越界static_assert；1MiB总映射扣32768+589824仍余约425KB。热路径`capture_prepare`栈上`maps_copy[64]`约25.6KB去掉无谓零初始化只拷count条；`g_retired_data`原64扩为`MAP_MAX*16=1024`防满64槽多次热替换溢出。`project_to_map.py`硬编码8/统计键改从`shm_ring.h`单一真值读取，统计键改`omitted_due_to_bridge_cap`；测试/README同步。重编DLL/Injector/host_stub。
- **测试**：25tests OK（含64满/65超/70 observed排序只取64/127与255字节边界/Excluded/Failed等）；真实injector65条文件 **exit64且不启动**；四桶verify exit0。
- **真实Mobhent + 20条合成地图**（来自真实观察标签，2条原文>127B跳过）经`run_project`：83捕获/61非空/22空，**applied58/58**、distinct目标18(map_index0..17)、drop0/bad0/write0、pinned alloc18/reuses40/release18、clean；新截图OCR识别 `[M12]聊天/画廊/动态/章节/存档/社区/商城/系统/游戏/关系` + 时钟上午等10+中文标签，未映射英文保留。
- **真实JustanNPC + 35条合成地图**：100捕获、**applied47/47=全部非空事件**、unique35全中(map_index到34)、drop0/bad0/clean、QPC均值10.1µs；OCR主菜单 `[M12]开始/读取/画廊/设置/退出` 五项全部中文。
- **真实热重载Mobhent 20条**：旧译文11次→原子改20条新译→新译文10次、generation2/attempts1/success1/errors0、map_index0..17、drop0/bad0、alloc18/release18/left_engine18、clean。
- **边界**：仍experimental/仅Label raw精确/长译文Label宽度截断/单次原文字节≤127B&译文≤255B/不自动重试瞬时失败；容量从8提升到64后实测覆盖明显改善，但**不宣称整项目完整汉化/通用Godot支持**；四桶精确布局/Justan early注入/M8强杀风险等边界同前；未接产品默认/真实Provider。最终DLL/injector哈希见M12报告与README。

## 3. Electron Round19：真实到达Claire菜单→点击Chat完成对话；修正ask前提（无产品改动）
报告 `docs\evidence\electron-typerwriter5-2026-12-22.md`；**src零改动、未合并ask overlay、未跑selftest（无产品改动）**；全部我方进程已关。
- 旧save为农场新旅程(flags[]/pos22.5,35.2)；按真实玩法重走：Continue→开局选择(继续游戏 Sunmeadow Ranch·0:00:44)→Space→intro7句（overlay中文正常）→真实WASD经东楼梯→(9.97,9.56)`Space 进入`→Your House→自动首见Claire对话完成（真实点选第一个choice）→游戏保存flags=["intro","met-claire"] pos(11,10.7)；harness round19-meet PASS(gameGone595/overlayGone1126/mainFg1126/residual[])，round19-load PASS(1144ms residual[])。
- attach屋内HUD(flags intro,met-claire,helped:1)：只读tileMap.isWalkable(5点半径0.28)网格89×53/BFS35格/8waypoints真实WASD绕家具到 **(8.94,6.03)**，距Claire1.33，`_target={kind:"npc",npc:"claire"}`；真实Space开Claire菜单：DOM speaker=`【测试】克莱尔`、title=`【GT测试】你的妻子`、text=`Taking a break, love?`、choices=`【GT测试】聊天|【GT测试】送个礼物|【GT测试】算了`；zh OCR读到 `聊天/送个礼/算了`。真实鼠标点 `【GT测试】聊天`(869.5,574)→Claire新对话 `Tell me something about the city. Something you never told me on the phone.`→`Anything.`→choices `[The coffee was terrible.|I was lonely every night.]`（seed未映射故英文）→真实点第一个(816.5,614)→`She laughs.`→`Five years, and that's your big secret?`→对话关闭；5 snapshots/4 shots/2 clicks/errors0（round19-path）。
- **关键修正**：全程 `.lu-dialog__ask-text` 为空/askRect=`20,705,992,0`/askOn=0/0。只读源码定位：`RanchSystem qh()`把Claire脚本数据 `ask:"Anything."` 作为`{text:t.ask,choices}`传入`.lu-dialog__text`（所以Anything.在正文span）；全asar JS唯一构造line.ask的是 **StoryRunner `_say`@~44405**：`{...l,speaker,ask:u.text,choices:o}`（held line+choice.text同speaker的脚本提示）→**`.lu-dialog__ask-text`属StoryRunner故事选择提示，不在Claire菜单/Chat路径**。本轮未真实触发StoryRunner askEl，按约不写ask overlay/不硬试；Claire菜单中文选项有round19-path真实OCR；首见/对白overlay中文由round19-meet DOM snapshots证明（该目录OCR本轮为空，不冒充）。下一轮若要验ask需到StoryRunner故事选择场景（非Claire日常Chat）。

## 4. H库 Round12：覆盖69已测/9部分/2未测；RH2通过；Arrival H/裸启均暗屏待定（非H独有P0，不写通过）
报告 `docs\evidence\library-coverage-triage12-2026-12-22.md`；轻量证据 `tools\compat-library-triage5\evidence\round12\`=165,908B纯文本（无图/data/home/WebView2/Edge缓存），完整证据外部library5。H最终1.87.34+f4ef9e97；无人工目视，仅OCR+像素+几何+进程。
- **#30 RH2（RuralHomecoming2，Unity Mono0.359GB）— 干净通过**：H PID13680/游戏PID26052+crashhandler19472嵌入UnityWndClass，初检1280×750→稳定client1264×711/1.7778；t8/16/24/32 foreignGtbox=[]/fg本游戏(t8)或本H(t16~32)/H RespondingTrue CPU6.06→6.20s；游戏RespondingTrue CPU0.55→1.66→3.17→3.53s、WS117.7→203.8→194.5MB；子窗t8暗底启动图luma18.33/27色→t16 Loading luma0.25/12色→**t24/32英文主菜单 luma71.45/71.35、std45.8、colors514/520**，整窗+子窗OCR `Language: English / Rural Homecoming 2 / Start / Continue / Gallery / Config / Credits / Quit / ©2021 NTRMAN`；关1069/1069/1069ms回主窗ownPid残留0。仅菜单未点/未验翻译。
- **#14 Arrival of the Goddess v1.05（Unity Mono3.281GB）— 部分/未验，非H独有P0，不写通过**：H干净轮r3（20:26空档，H PID13100/游戏PID7376嵌入UnityWndClass1264×711/1.7778）t10/16/24/32/45/60/80七时点全部foreignGtbox=[]/fg本游戏(t10)或本H(t16~80)/H RespondingTrue；游戏RespondingTrue，**CPU1.55→1.70→1.88→2.06→2.56→2.95→3.58s缓慢上升（非冻结）、WS150.8→152.8→155.4→158.1×→158.2MB**；子窗**t10~80恒暗 luma7.16/std3.17/dark0.9966/8色**，整窗OCR仅标题无Loading/菜单/error；关999/999/999ms residual0。r1/r2被Electron Sunmeadow污染作废。
  - **同副本裸启同参数两轮**（到48s/到108s）：窗口UnityWndClass1280×750/client1264×711；args t≈8 luma6.56/40色→t≈16~48恒luma9.42/std10.78/dark0.9234/23色 OCR仅标题；args2 t≈10~108s全部同luma9.42/23色仅标题，110.66s仍存活未到菜单。→**H嵌入与裸启同参数双方均暗屏≥88~110s未到菜单，非Chona/Christa式“裸启20s内正常菜单而H失败”**，不判H P0、不写通过；原因待定（极慢加载/样本自身初始化/交互或运行条件；未抓Player.log/未驱动排查）。未点/未验翻译。
- **#7 IVAV 12.062GB、#19 Corrupting_your_Guild 14.435GB** 未复制未测（路径存在；#19 inventory14.435GB为RootDir合集口径含同级其它游戏，实际exe大小未单独核，如实注记）。
- 覆盖 **69已测/9部分/2未测（仅#7/#19超大包）**；未验全部未点正文/存档/缩放/H翻译/无人工目视；本轮library5路径无残留进程。

## 5. 最终交付（待构建补齐）
- 版本1.87.35；产品源码改动仅`GodotRunCopy.cs`+新增`SelfTest.GodotRunCopyGuard.cs`/SelfTest.cs调用（+6断言），实验Godot M12改动不属主产品功能；待主代理集成Rebuild Debug/selftest、Release/Setup/H安装/H selftest/UIA/commit/dist与最终交付记录。


## 6. 最终交付记录（2026-12-22 21:20）
- 代码提交 `e5eb5dd1227ef0e2cee9e24c1fd9250d7985bd23`（1.87.35，干净树构建；docs收尾提交后续补记）。产品源码改动仅`GodotRunCopy.cs`+新增`SelfTest.GodotRunCopyGuard.cs`/SelfTest.cs调用；experimental M12不属主产品功能；Electron无产品改动。
- Debug 1.87.35+源码构建0错误；首跑372/373因`glossary.json`被占用IOException提前中止（保留log round39-selftest-debug），换全新隔离目录重跑 **1490/1490 PASS**（round39-selftest-final/logs selftest-20261222-205341.log）。
- H 安装版（Setup来自干净e5eb5dd1）GUI/CLI **1.87.35+e5eb5dd1227ef0e2cee9e24c1fd9250d7985bd23**；H selftest首跑 **398/399失败1**：`System.IO.IOException: The process cannot access the file '...\h18735-selftest\glossary.json' because it is being used by another process`（`TestGlossaryTools` ReadAllBytes；日志`gtbox-audit-20261218\h18735-selftest\logs\selftest-20261222-210934.log`保留）；新版**新隔离数据目录立即重跑 1489/1489 PASS exit0**（`h18735-selftest-rerun\logs\selftest-20261222-211636.log`）。与本轮Debug及1.87.33 H首次同类的自测文件锁瞬时失败，不宣称首次通过；建议后续为selftest读写加短暂重试（本轮未改，非运行时兼容代码）。H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round39-uia-smoke-H18735一次通过）。
- 产物：GTBox-1.87.35-Setup.exe **95,761,905B（91.3MB）**；zip **104,944,473B（100MB）**；保持排除docs/evidence瘦身。两处dist保留 **1.87.34/1.87.35**；dev/main+主仓库clean。**1.87.19–1.87.35均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机：GodotRunCopy guard四真实Godot桶（Mobhent/BDCC/Byte/GoingFlat）隔离run-copy启动到标题自然exit0；Godot M12真实Mobhent/Justan多标签+热重载（实验DLL/injector重编，仅experimental）；Electron隔离Debug真实Claire菜单/Chat（无产品改动）；H库Round12 H1.87.34实际版（RH2通过；Arrival H与裸启均暗待定；#7/#19未测）。最终H1.87.35只做H selftest重跑/UIA冒烟+版本确认；未重跑游戏真机。无活动GTBox/Game/注入器窗口。
