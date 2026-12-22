# GTBox 1.87.33 更新说明（新导入游戏兼容性第 13 轮 / Round 15/10 续，ponytail）

本版完成因上游 AUTH403 暂停后恢复的 Round15：**修掉 ponytail-review 实测的两个 P1**（MV 启动同步垫片过宽影响插件、M10工具未跳过Excluded/Failed）；Electron 真机**进屋并首次验证真实说话人名/选项中文DOM+OCR、首次见面对白overlay整句中文**（ask仍未到，无产品改动）；H库新四样本覆盖64已测/8部分/8未测，新确认 **Chona Unity嵌入Loading停滞 P0**（修复未成已回退，保留诊断）；Lona自动阈值探索正式结束未采纳。仍为本地版本，未push/Release/签名。

## 1. P1修复：ntragent MV BootSyncShim收窄为仅DataManager启动数据库首次请求
报告 `docs\evidence\ntragent-shim-narrow-2026-12-22.md`，证据 `tools\compat-ntragent\runs\shim-narrow-*`/`narrow-prod*`。
- **ponytail-review实测P1风险**：1.87.31/32的`WebViewMvBootSyncShim`把所有两参GET启动data文件永久强制同步；真实Edge同步XHR后设`responseType='json'`或`timeout`抛`InvalidAccessError`，两参默认异步正常→任何MV插件若后续两参读这些data并设responseType/timeout会崩/阻塞主线程（全MV，不只ntragent）。
- **最小修复（`MvMzInjector.cs`+`SelfTest.Injection.cs`；RuntimeHostWindow无需改）**：三层保护：①仍要求两参`open`+`GET`+启动DB正则（不含地图）；②`new Error().stack`精确匹配V8帧`DataManager.loadDataFile`；③`syncedOnce`每URL只同步首次（去`./`/query小写归一）；加`__gtboxMvBootSyncInstalled`幂等；取栈失败则不改保持异步；`shortcut:`注明依赖V8 stack帧名，若游戏覆盖Error.stackTraceLimit/prepareStackTrace则退回安全异步。
- **验证**：Node V8假XHR **25/25 PASS**（首次同步/非loadDataFile栈异步/同URL第二次异步/显式async/POST/完整URL/地图/iframe/重复安装/无stack）；**真实Edge Chromium隔离profile 16/16 PASS**：DataManager.loadDataFile栈两参启动DB首次同步；非该栈同URL保持异步且responseType='json'/timeout=1000不抛正常加载；同URL第二次DataManager调用也异步；原生三参undefined会被Edge当同步（无shim对照同抛，非回归）。真机隔离Debug **ntragent narrow-prod1b/2b/3b 3/3**到中文主菜单OCR开始游戏/继续游戏/设置、Trace无Uncaught/Hakubox/gameTitle、关闭197/299/302ms、残留0；回归MV nursery中文标题（关295ms）、MZ Mogitate（185ms）、MZ NTR Hunter（297ms）正常残留0；selftest1476/1476。未在最终H1.87.33 GUI直接跑本补丁（构建后补记）。
- **风险**：若某游戏覆盖V8栈不可用则不同步（安全但ntragent类竞态可能复现）；未深度流程/存档/译文命中/Release验证。

## 2. P1修复（M10实验工具）：project_to_map.py跳过Excluded/Failed
报告 `docs\evidence\godot-native-bridge-m10b-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m10b\`。
- **ponytail-review实测P1**：旧M10工具只统计Excluded/Failed但未跳过——Excluded/Failed且Translated非空旧译文也进map；且被排除旧译文与正常同key不同译会触发整键冲突，把正常译文也挤掉。M10尚未接产品但接线前必修。
- **修复**：语义筛选先`if Excluded: skip.excluded++; continue` / `if Failed: skip.failed++; continue`（即使Translated非空）；flag总数仍分别统计（同时两flag各计）；跳过原因excluded优先；其余规范化/wire限制/去重冲突/容量/capture排序不变。新增单测覆盖非空Excluded/Failed不入map、同key正常+排除旧译文不冲突且正常保留、空/纯空白flag跳过、双flag计数；**生成器5项+controller10项=15 tests OK**（新测在旧代码上会失败）。
- **真实Mobhent项目重算**：Excluded=True156其中Translated非空0、Failed0，真实项目未触发旧bug；统计8849/all、excluded/failed156/0、semantic_valid8693、eligible_unique_keys6890、observed map1、first8 map8（omitted6882）均不变；仅`skipped_reason_counts`由empty_translation156变为excluded156更准确；observed map仍45B `SYSTEM=>【中】汉化测试文本：SYSTEM` SHA `1A864879…6075BC`逐字节相同，first8 map SHA `E1BEF658…C75DA`同前。**未重跑游戏/OCR**：工具语义改变，DLL/injector/controller二进制未改哈希同M10且map字节相同，M10真实回执/OCR（126捕获/103非空/applied1/OCR`【中】汉化测试`）仍对应同一map；本轮不宣称新跑游戏。工具SHA `9205443F…E6F024`。非空旧译文正确性由合成单测锁定，未用真实带禁用旧译文项目复验。

## 3. ponytail-review Round10（只读）：P0无；两项P1已修（见§1/§2），P2留清单
报告 `docs\evidence\ponytail-review-18732-2026-12-22.md`，工具/证据 `tools\ponytail-review-round10\`；基线HEAD a33dc0e(1.87.32)。
- **已复核生效**：RenPy五种组合均FontGroup/`_gtbox_wrap_font`/`_gtbox_string_types=(str,unicode)`且定义先于使用；XUnity反斜杠/`\\=`/Purge往返通过；XUnity队列600hit+600miss后均512；Godot Excluded写入/统计；Generic .md移除；typewriter overlay基础显示/关闭/换回/重开/处置正常；M9四桶/early/参数对齐/热重载空表拒绝一致；controller10/10、project_to_map旧4/4（新15tests）。
- **P2未修（实测/静态，下一轮候选）**：
  1. **inlineOwned回归（P2，本轮修复引入）**：`RuntimeInjection`被外部复用的inline-owned文本节点永久跳过翻译；禁用时旧原文覆盖应用新文本（Node真实HEAD脚本：Click <b>here</b> to continue→点击这里继续后before节点改Next label并characterData→仍"Next label这里继续"；禁用变回Click here to continue覆盖Next label）。建议WeakMap记录inline写入值，仅当前值仍等于写入值才owned跳过；外部改写则清owned/orig重译；补行为测试。
  2. **Electron常量折叠**：mask未屏蔽注释，`// const xn="0.0.0"; const xn="0.38.2"`误折v0.0.0；块注释同理；跨行`const xn =\n "0.38.2"`回归漏折（旧能折）；`&amp;lt;`双重解码仍为`<`而DOM为`&lt;`。建议mask `//`、`/*...*/`；空白用char.IsWhiteSpace；HtmlDecode一次或&amp;最后替换；补测试。
  3. **Unity短标签仍误删**：Save/Load、BGM/SFX、OK/Cancel、Yes/No、Play/Stop、Press X、Key Z、Plan B、Stage B、Sample B file；建议斜杠/单字母规则再收窄到对象名模式并补必须保留用例。
  4. **XUnity孤立`\r`未转义**：Escape仅处理\r\n/\n，裸\r原样写出，Import ReadAllLines按\r分行→译文截断/条目丢失（9边界测7往返，2 mismatch：裸\r截断与CRLF按设计归LF）；建议孤立\r归一\n或转义`\\r`还原；仓内真实样本无反斜杠，XUnity是否真写`\\`未联网/实机核对，可能导出双反斜杠键不匹配（未验证风险）。
  5. **GodotRunCopy旁置递归复制仍无大小/数量/类型上限**（screenshots/saves/mods/logs也复制且每次先删旧run-copy），静态未实测大目录。
  6. typewriter overlay基础正常；inlineOwned旧节点问题见①。

## 4. Electron Round10：真机进屋并验证真实说话人名/选项中文DOM+OCR、首次见面对白overlay整句中文；ask仍未到（无产品改动）
报告 `docs\evidence\electron-typerwriter4-2026-12-22.md`；**src零改动、未合并ask代码、未跑selftest（无产品改动；HEAD1476/1476为之前记录）**；14:22全部我方进程关闭left0。
- **Round9 W阻挡根因**：farm高度图 z4..11 x3..19为高台h4，唯一楼梯在东侧x13..15,z12..13；直线x10跨h2→h4被`tileMap.move`高度限制挡住。真实WASD绕行waypoints `(10.08,12.33)→(11.8,14)→(14,14.15)→楼梯→(14,11.4)→(10,10.2)→W到(9.97,9.56)`，HUD真实提示`Space 进入`；真实CDP按Space成功 **region="Your House"**、pos(11,10.7)、claire present/visible，自动`_meetClaire`。
- **`round10-house`（seed-r9）真实首次见面对话**：speaker DOM=`【测试】克莱尔`/`【测试】伊森`（`.lu-dialog__speaker` textContent，outerHTML实证普通文本）；title=`Your wife`（未映射）；8 snapshots；英文choices `Stay here. With you. | I don't know yet...`；真实鼠标点击(912.5,614)成功推进Claire回应；harness PASS gameGone613/overlayGone1140/mainFg1140/residual0。
- **`round10-claire`（seed-r10映射首次对白/两选项/title）**：真实DOM speaker=`【测试】克莱尔`/`【测试】伊森`、title=`【GT测试】你的妻子`；choices DOM=`【GT测试】留在这里。和你在一起。|【GT测试】我还不知道……`，zh-Hans OCR读到`〖测试〗留在这里。在一起。`与`〖测试〗我还不知道……`；真实鼠标点中文choice成功推进；**现有只读Shadow overlay在真实首次见面对白上OCR读到整句中文**（`intro-speaker-1`=`〖GT测试〗伊森？！真的是你吗？你怎么没告诉我你要回来了？`；`intro-speaker-2`整句中文），换句/未映射回退正常；17 snapshots；harness PASS、关闭回主窗无残留（详见报告）。
- **ask未到**：首次见面后flags出现`met-claire`，但再次交互需从屋内走到Claire（直线被家具挡(11,8.25)）；写了只读tileMap BFS `r10_path.mjs` 12 waypoints，attach先后遇标题/默认选到`新的旅程`，游戏正常流程覆盖隔离副本屋内save，未测到Claire菜单/Chat/ask；无任何存档文件/内存修改绕过。**未取得ask真机DOM/OCR证据，ask overlay未合并**；说话人名OCR未识别金色人名仅DOM+HTML实证；intro7句本轮未重跑（代码未改）。工具r10_agent/r10_attach/r10_path/r10_login/r10_nav/r10_tail/seed-r10与round10证据保留。下一轮：修复login按Continue一次→choice Space→HUD稳定读屋内存档，BFS避家具到Claire→Chat；或先做inlineOwned/常数折叠P2。

## 5. H库 Round10：覆盖64已测/8部分/8未测；新确认 Chona Unity嵌入Loading停滞P0；ruralhome/seedwife/hc3通过
报告 `docs\evidence\library-coverage-triage10-2026-12-22.md`，轻量证据 `tools\compat-library-triage5\evidence\round10\`=244,402B纯文本（无图片/data/home/WebView2）；完整证据留外部。H最终1.87.32+61941cf SHA FA7D…954B；无人工目视。
- **Chona（#17 Unity Mono0.810GB）— 确认P0**：H长采样有效无并发 `chona-h18732-long`：H PID11008/游戏PID13812嵌入UnityWndClass1264×711/1.7778；t10/20/30/40/55/70/85七时点 foreignGtbox=[]/fg本游戏(t10)或本H(t20~85)/H RespondingTrue；游戏RespondingTrue但**CPU从t20起冻结1.33s(t10 0.91→t20 1.33→t85 1.33)、WS恒135.7→135.6MB、线程105→101**；子窗t10 luma0.19/std3.53/7色→**t20~85恒luma0.28/std5.16/dark0.996/15色**；OCR仅`Chona … Loading`/`Loading-`，注入后≥90s无推进；关1010/1010/1010ms/returnedToMain/ownPid/残留0。裸启同参数(-screen-fullscreen0 -screen-width1264 -screen-height711)：t6 luma5/42色 OCR Character Voices…；t12暗过渡3.72/25色；**t18~20到标题屏 luma113.05/std63.37/728色 OCR `Chona / English / Click Anywhere to Start / NTRMAN`**，t58稳定113/727色→样本正常非慢加载，H嵌入停滞P0（修复见§6）。
- **ruralhome（#40 The_Rural_Homecoming_v1.0，Unity Mono+Naninovel0.418GB）— 干净通过**：H PID21052嵌入UnityWndClass1264×711；foreign=[]/fg本游戏或本H/RespondingTrue CPU0.84→6.45s WS111.4→192.3MB；t8暗底0.19/7色但整窗OCR成人警告全文；t16/24/32菜单luma38.94/38.97/39.01 colors425/430/434 OCR `The Rural Homecoming v1.02 / Start / Continue / Scenarios / Config / Credits / Quit / ©2019 NTRMAN`；关2192ms/ownPid/残留0；中文水印杂兵七夜个人为样本自带不归因H。
- **seedwife（#34 Seed My Wife，Unity Mono0.505GB）— r3干净通过**：r1/r2被Sunmeadow污染作废；r3 H PID21132/游戏8956嵌入UnityWndClass1264×711 foreign=[]/fg本游戏或本H；暗色主题菜单**luma8.72/std10.84/dark0.5627/59色恒定**；OCR language:English/START/Seed/EXTRA/CONFIG/CREDITS/QUIT；RespondingTrue CPU2.81→2.92s WS214→213.8MB；关1134ms/ownPid/残留0。
- **hc3（#2 Henteria Chronicles 3 v20 part1，MV内置WebView2 0.955GB）— 通过到标题画面（边界）**：H PID5768内置宿主不启Game；t10/20/30/45 foreign=[]；luma43.52/43.56/43.51/43.52 colors1276/1282/1292/1268 OCR仅标题`Henteria Chronicles 3 v20 part1`按钮文本未识别；t30 fg=explorer#11540（Windows外壳瞬时非游戏/GTBox，像素OCR前后一致）如实标；关479/481/481ms/ownPid/残留0；未裸启/未点菜单/翻译未验。
- 覆盖：#2/#17/#34/#40转已测→**64已测/8部分/8未测**；剩余未测：#7 IVAV(12GB)、#14 Arrival of the Goddess(3.281GB)、#16 CampWithMomExtend、#18 ChristaAndTonyo、#19 Corrupting Guild(14GB)、#30 RH2、#39 The_Queen、#43 無知っ娘マオ。未验：均未点菜单进正文/存档/缩放/H翻译；无人工目视。

## 6. Chona P0修复尝试：未成已回退，保留根因/诊断证据
报告 `docs\evidence\chona-embed-fix-2026-12-22.md`，原始日志 `tools\compat-chona\evidence\`；`NativeEmbedSession.cs`/`NativeHostWindow.xaml.cs`已恢复HEAD（diff空），未进本版。
- 隔离Debug复现：baseline fixbase t20~48恒Loading(0.28/15色)，CPU1.20→1.67→1.72→1.73后冻结；无改动对照 fixclick1 t18已到标题(118.83/772色 OCR Click Anywhere to Start CPU4.55)，fixfocus1 t18到标题(118.84/741色 CPU3.53→4.61)，两轮关闭回主窗/残留0→同构建时序/输入相关、非固定坏。
- Player.log：成功轮含`TITLE_CG`；停滞轮停在`Setting up 8 worker threads`（无TITLE_CG）→疑加载早期线程初始化受嵌入/焦点影响。
- 产品补丁两轮隔离Debug：①纯SetForegroundWindow timer确实运行，trace先21次fg==game，随后fg=本进程另一WPF窗0x1E0B1C，SetForegroundWindow返回False73次→t14~28仍Loading；②AttachThreadInput+ShowWindow+BringWindowToTop+Alt轻敲+SwitchToThisWindow仍ok=False(fg=0x3F0AE4)，t20~36仍Loading(CPU1.48恒定)。即“加载期失活/暂停”相关但**事后还给子窗不可靠**；抢焦点的是本进程同UI线程哪个窗口（疑悬浮层/宿主重激活）未定位；fixclick1点击发生在已到标题后不能证明点击唤醒；fixrecover探针太晚无结论。产品补丁全部回退。
- **下一步**：先试“延迟到Player.log TITLE_CG/加载完成再SetParent嵌入”，或定位抢焦点WPF窗口从源头阻止；验证卡住后真实点击/按键能否唤醒；须多轮稳定+回归adelaideinn/ruralhome/adelaide/GoingFlat/pone。**Chona P0未关**。

## 7. LonaRPG自动阈值探索正式结束：变体F固定驻留90s首轮失败，已回退；P0未关
报告 `docs\evidence\lonarpg-embed-fix5-2026-12-22.md`；两产品文件已回退HEAD a33dc0e（diff空）。
- 变体F：窄门控宽屏小窗每250ms置前；不再CPU/WS提前；进入动态等待起固定驻留≥90s/总等待≥105s再嵌；候选selftest1478全过（3新断言）。
- **fix5-r1✗**：window切大在等待56.3s（比E-r1 35s慢，受负载影响）；`预嵌入等待93.2s（固定驻留≥90s）：rect1926×1100 WS101MB CPU2.0s 动态驻留90.2s`→embed t+95.13s；t105 luma37.41/colors56 CPU3.25/WS94 OCR LOADING CHS；t120 CPU4.12/WS95.8；t150 luma37.56/colors74 CPU5.86/WS105.4 OCR仍LOADING ARP6 SKILLS无标题；关606/609/609ms残留0。仅1轮即失败按约停止，r2清理，r3-r5未跑。
- 结论：90s时外部阶段WS101/CPU2.0（E-r1同期9.6s）→外部加载速度受负载波动大，固定等待不可靠；**正式结束自动阈值/计时探索，1.87.33不合入，Lona P0未关**。建议改“窄门控大工程保持独立外部窗到标题/用户手动嵌入”或默认外部窗/设置项文档提示1–2分钟加载；回归未执行（首轮失败即回退）。

## 8. 最终交付（待构建补齐）
- 版本1.87.33；主代理已构建Debug（版本1.87.33+a33dc0e）并跑完整selftest **1476/1476 PASS**（round37-selftest-final/logs selftest-20261222-152422.log）；待Release/Setup/H安装/H selftest/UIA/最终H ntragent复测/commit/dist与体积补记。


## 9. 最终交付记录（2026-12-22 18:08）
- 代码提交 `3231a473`（1.87.33功能/P1修复/报告）+ 清理 `123a1a9be38a8931cd92780c0ad416984fb6f5fa`（清掉ntragent误纳入的Edge隔离profile缓存12MB，仅留脚本/轻量证据；ntragent工具365.8→38.7MB）；以 `123a1a9b` 干净树构建安装1.87.33；docs收尾提交后续补记。`tools\compat-library-triage5\run-host-test.ps1`同日更新为h18733隔离路径供最终H复核。
- Debug 1.87.33+源码构建0错误；仓库根+全新隔离数据 selftest **1476/1476 PASS**（selftest-20261222-152422.log，round37-selftest-final）。
- H 安装版（Setup来自干净123a1a9b）GUI/CLI **1.87.33+123a1a9be38a8931cd92780c0ad416984fb6f5fa**。**H selftest**：安装后首次运行**异常提前结束398/399失败1（仅6项目文件）**，日志随临时隔离目录清理未保留；**立即同exe新隔离数据重跑 1475/1475 PASS、exit0**（`gtbox-audit-20261218\h18733-selftest-rerun\logs\selftest-20261222-155641.log`）——首轮为未复现的瞬时失败，不宣称首轮通过；后续H UIA与ntragent真机均正常。H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round37-uia-smoke-H18733一次通过）。
- **最终H1.87.33真实版 ntragent收窄shim复核通过**（主代理直跑；报告`docs\evidence\release-1.87.33-ntragent-verify-2026-12-22.md`，轻量文本证据`tools\compat-library-triage5\evidence\release-1.87.33\`=214,633B无图/缓存）：H PID12324无并发foreignGtbox=0/fgStage 5/5本H/RespondingTrue；t8/16/24/32/40子窗 **luma59.83/60.07/59.72/59.86/60.04、std81.83–81.93、colors1105/1107/1098/1104/1111**；OCR每帧见`全員寝取2…Ver26.08.21`及`开始游戏/继续游戏/设置`，全OCR查gameTitle/Hakabox/Uncaught/TypeError/Error **0命中**；关gameGone379/hostGone381/mainForeground381ms、oldHostWindowsAlive=[]、residualGameProcesses=[]（验收GTBox PID12324由脚本finally清理）。未点开始/正文/H翻译，菜单为游戏官方中文；MZ/MV回归见隔离Debug报告。
- 产物：GTBox-1.87.33-Setup.exe **95,730,322B（91.3MB）**；zip **104,895,345B（100MB）**；保持排除docs/evidence瘦身。两处dist保留 **1.87.32/1.87.33**；dev/main+主仓库clean。**1.87.19–1.87.33均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机：H库Round10四样本在H1.87.32实际版；Electron隔离Debug真实进屋/见面对话；Chona/Lona候选回退未进版；M10b工具单测/真实项目只读重算；ntragent收窄在最终H1.87.33已复核。无活动GTBox/Game/注入器窗口。
