# GTBox 1.87.26 更新说明（新导入游戏兼容性第 6 轮 / Round 3）

本版收口 Round 3：VX Ace 嵌入黑屏的运行时注入风险改为默认 opt-in；Ren'Py BrokenSky 正常对白与 TheHeroine 回归取得 H1.87.25 真机正证；XUnity 富文本 `\=` 转义修复并查清 Bastion 剧情替换/字体与警告正文限制；Electron DOM 翻译注入正证；Godot 安全副本 BDCC 兼容复核与如实覆盖告警；原生桥 M5 第三个版本桶(4.4.1)+运行中热重载。仍为本地版本，未 push/Release/签名。

## 1. VX Ace 嵌入黑屏 P0：默认关闭运行时 RGSS 注入（opt-in）
- **triage A/B（new-engines2）**：鲁克斯利亚遗迹（RPG Maker VX Ace，RGSS300）H1.87.25 默认「注入运行」嵌入 RGSS Player 1096×822(4:3居中)后10/22/36/52s全黑（luma5.51/colors8/OCR空）；同副本 `GTBOX_RGSS_INJECT=0` 同几何恢复 luma126.66/126.49、colors2580/2576、OCR「新的游戏/退出游戏」；裸启动正常(首亮t+3.22s)。另一 VX Ace HeNTeRia 默认正常到标题。
- **根因候选**：NativeHostWindow 在嵌入/Resize 后自动启动 `InitRgssInjectionAsync`（4s后远程线程把 `GTBoxRgssProbe32.dll` LoadLibrary 进游戏→再等30s Eval Ruby）；GTBOX_RGSS_INJECT=0 是唯一可辨差异且恢复→黑屏与探针远程加载链路相关（偶发竞态；代理自建 harness 用 H1.87.25 默认注入连跑3次 r2/r3/r4 都正常 luma126.46–126.66/2570–2580，未复现黑；未做指令级钉死 attach vs DllMain）。
- **保守修复（NativeHostWindow.xaml.cs）**：`RgssRuntimeInjectionOptIn()` 仅 `GTBOX_RGSS_INJECT=1` 才自动加载探针；默认 VX Ace 不再提取/远程加载 `GTBoxRgssProbe32.dll`（保留补丁脚本 F8 路径）；opt-in attach 后加进程存活/会话一致性检查；能力/提示文案同步（默认提示可安装作弊脚本或显式设 env=1）；NativeEmbedSession.cs 仅注释澄清，6s等待/几何/关闭/launcher逻辑未改。
- **修复版Debug真机默认路径**：rux 子窗1096×822(rel L/T/R/B=92/30/92/8) t10/22/32 luma126.49/126.50/126.64、colors2576/2574/2583、OCR「新的游戏/退出游戏」；隔离 data\tmp 无 `GTBoxRgssProbe32-*.dll` 确认未注入；关闭 gameGone421/hostGone423/mainFg423ms、residual0、main可见前台。回归默认路径：HeNTeRia t12 luma177.84/colors190 标题OCR PASS；sayoko t12/24 207.35/206.87 PASS；Mogitate t12 153.61/1589 PASS；kiri-hero4 1024×768 luma82.57/3644 PASS；LonaRPG到t60仍LOADING/脚本行(进程活、关421ms/残留0)，未到标题不算标题PASS（符合历史加载慢）。
- **如实限制**：没有“H亲自从黑跑亮”的正证（H连跑3次都未复现黑）；依据是 triage 黑/禁注入亮 A/B+默认路径已移除唯一可辨环节“探针加载”；`GTBOX_RGSS_INJECT=1` 的 F8/地图传送本轮未回归；黑屏具体 attach/探针哪个时刻未定证。报告 `docs\evidence\vxace-blackscreen-fix-2026-12-22.md`，工具 `tools\compat-vxace-black\`，证据外部 `vxace-black\`。

## 2. Ren'Py：BrokenSky 正常对白 H1.87.25 正证 + TheHeroine 回归正证
（产品代码本轮无新改动；1.87.25 的引号who+CJK FontGroup 生效验证）
- **BrokenSky**：干净副本 H CLI extract **21585** → 填`【实测】`测试译文 → apply rc0：对白15498/UI113，overlay3,135,050B + `gtbox_cjk_font.ttf`9,753,388B。H1.87.25真机注入真实鼠标驱动：NOTICE/Intro OCR 中文（`实测 *重要提示*`、完整 NOTICE、Lilly 中文、`实测〗+英文`无方框）；年龄确认→主菜单→悬停命中 Start[695,529]→**正常带角色名 say 框 OCR**：`Wistala 〖实测〗你好！我是Wistala，本作的游戏开发者…正式开始之前，我想先交代几件事！`、`Wistala 〖实测〗这是游戏的早期版本，许多功能尚未完成…`；H observed：`Wistala 〖实测〗My personal recommendation is to leave them turned on...`。证据 `body-brokensky-driver\timeline.txt`+004..036 png、`brokensky-body-h\03-observed.*`。未验：Start后若干句未进选项/战斗。
- **TheHeroine回归**：旧 vn-custom 副本 archive.rpa尾部损坏(extract unsupported)，从原件只读重置干净副本（archive SHA752269…A267F0C）；extract rc0 **1261（1135 message/126 ui）**，填`【实测】`测试译文apply rc0→对白1135/UI112+字体；H1.87.25真实注入：标题菜单OCR `【实测】开始游戏/读取游戏/画廊/设置/关于/帮助/退出…`；真实点开始游戏box(464,432)→正文OCR `【实测】雨点落在青石街面上…`+属性栏+快捷栏；最终observed `【实测】岁月荏苒，流年在指尖匆匆滑落。`，无方框乱码/无traceback/errors。
- **卸载/原件保护**：`renpyoverlay --remove` rc0 两游戏均删 gtbox_translations.rpy/.rpyc/gtbox_cjk_font.ttf，gtbox残留0；BrokenSky 29个原始rpy哈希 apply后/remove后与干净源29/29一致；TheHeroine archive.rpa/SourceHanSansLite.ttf/script_version/exe前后哈希全同。
- selftest：代理隔离构建1439/1439；主代理最终仓库根集成Debug **1443/1443 PASS**。报告 `docs\evidence\renpy-brokensky-theheroine-2026-12-21.md`，工具 `tools\compat-renpy-verify\`。

## 3. Unity/XUnity：`\=` 转义修复 + Bastion 剧情/字体/警告正文真实边界
- **重大产品修复（UnityXUnity.cs）**：真实XUnity自缓存/导出把key/value里的`=`写成`\=`（如`<color\=#B67844>Ben:</color> Oh. Well, there it is.`、`<sprite\=31> x 0\n<color\=#CCFFCC>100% </color>`）。旧Import/Purge用`IndexOf('=')`截断成`<color\`伪片段、回填失败/清不掉；旧Export不转义`=`会被XUnity首`=`截断。新增 `TrySplitEntry`（首个未转义=）、`Unescape`（`\n`/`\=`）、`Escape`（`=`→`\=`等），Import/Purge使用。实测：真实自缓存3条正确回填（含尾空格/`<sprite=31>`/`v6d`），226→229；补到237条/34译文，export写`\=`，自缓存3条`\=`占位清到0字节。`SelfTest.XUnity.cs` +3条转义断言。
- **Bastion New Game 剧情**：真机 Continue→New Game→面板Start→第一句：未补译OCR `Ben: Oh. Well, there it is.`；后端misses=`Ben:`、`Oh. Well, there it is.`，自缓存落盘组合富文本行→**XUnity5.6.1能捕获并请求New Game对白/说话人**。补译后再进：后端只有空key探活，不再请求对白（静态表命中）；OCR `STDDBen: STDDOh. Well, there it is. GTCESki`/中文 `囗 囗 DBen: 囗 gT 囗 囗 O Well... GTc 工 ]S ki` → **对白与Skip已被替换为含【GT译】文本，但剧情TMP字体缺中文字形，标记显示方块(tofu)，不是可读中文**。尝试 `FallbackFontTextMeshPro`/`OverrideFontTextMeshPro=Microsoft YaHei` 无效（XUnity日志找不到TMP font asset/fallback；TMP需font asset(bundle)，不是系统字体族）；GTBox安装器有`--tmp-font <bundle>`但离线无CJK TMP bundle未下载。默认安装下剧情“能替换、中文方块”；需提供匹配Unity2021.3/TMP1.4.0的TMP CJK字体资产包。
- **18+警告正文/配置矩阵**：XUnity5.6.1 README/Core.dll IL确认 EnableTextMeshPro=True已开，无逐hook开关；`TMP_Text_SetCharArray_Hook3`只查`SetCharArray(int[],int,int)`，Bastion TMP1.4.0只有`SetCharArray(char[])`/`(char[],int,int)`，Warning是版本差异；Hook1/2(char[])、SetText_Hook1/2/3、TMP_Text_text_Hook、maxVisibleCharacters、TMP/UGUI OnEnable hooks均已注册。10个配置/热键变体（基线/ForceMonoModHooks/IgnoreVirtualTextSetterCallingRules/DisableTMPScrollInEffects/GeneratePartialTranslations/MaxChars600/HandleRichText=False/ALT+U热键/EnableTextPathLogging/PersistRichTextMode=Fragment）真机到警告页：**只有Quit/Continue按钮带标记，警告标题+5句正文仍全英文**，退出均0.4s exit0。**保留**：矩阵用的是旧未转义GTBox表，之后才发现`\=`转义bug；Bastion首次警告页后设置持久化不再出现，修好转义+全新玩家设置下警告页未重测→不能把矩阵失败外推为打满补丁后的定论。
- 安装新文案/后端FIFO命中日志/SourceLang en/菜单提取等已在1.87.25；本轮selftest集成 **1443/1443 PASS**。报告 `docs\evidence\bastion-xunity-remaining-2026-12-21.md`，工具 `tools\compat-new-unity-xunity\`。注意：早期测试脚本未隔离USERPROFILE，Bastion LocalLow `C:\Users\Administrator\AppData\LocalLow\Impy\Bastion` 的settings/awards/Player.log被样例写过（非H数据）；之后run_e2e已补USERPROFILE隔离，未删改原LocalLow。

## 4. Electron Sunmeadow：DOM 翻译注入真实生效正证 + 关闭回主窗保持
- **空库`__gtboxStats=NO_GTBOX_STATS`原因**：`_dict.Count==0`时ElectronHostController只附加不调用InjectAsync（日志“项目里还没有译文，先只附加；翻译开关不可用”），是预期，不是脚本失效。
- **H1.87.25 + 非空测试译文项目真机**（隔离测试种子：CLI extract真实12998条取6组+手写7条欢迎页映射，无Provider/无网络）：`__gtboxStats=installed:true enabled:true scriptVersion:p0-3 hits:17 sentenceHits:3 uiHits:9 enNodes:132 enHits:13 nodes:962 enginePatchRequested:false`；`__gtboxDict`12键；CDP DOM 8个可见节点替换为`【GT测试】阳光牧场/你的农场/感谢游玩/赞助开发者/继续游戏/春春丸开发·v0.38.2版/阳光牧场标题/首段`；PrintWindow+CopyFromScreen 1600×900 zh-Hans OCR实际像素识别“阳光牧场标题/感谢游玩/由独立开发者制作/赞助开发者/继续游戏/春春丸开发”（符号OCR有误）；标题页meanLuma26.71→28.76、colors89→123。页面非React（#app/#luminati-ui+THREE WebGL canvas #0 1584×861、33 canvas），console仅2游戏侧信息/警告、exception0。
- **关闭保持**：带译文WM_CLOSE gameGone6665/overlayGone6665/mainForeground4693ms/residual0 PASS；带译文「结束游戏」t+0ms主窗回前/gameGone1168ms/residual0，t+2377ms被并发Bastion抢前台致末检OBSERVED（非回主窗逻辑失效；前一PASS轮为准）。
- **未验/缺口**：Continue后实际游玩/游戏内对话/WebGL画布字未验；段落第2句因节点内换行被bySentences拆碎未译、第3句被内联Patreon链接拆片段未译（RuntimeInjection.cs不在作用域未改；建议sentence内换行归一或整节点合并句变体）；CLI extract 12991条未抽到欢迎页硬编码UI（本轮手动追加7条），提取器改进留后续；翻译开关按钮/统计tile/toast/截图按钮/overlay --i18n字幕未验；Electron无字幕叠加层仅悬浮工具栏+DOM替换。本轮无src改动（ReturnShellToFront保留）。报告 `docs\evidence\electron-sunmeadow-translate-2026-12-21.md`，工具/证据更新 `tools\compat-electron-sunmeadow\`。

## 5. Godot 安全副本：BDCC 假阴性澄清 + 覆盖告警如实输出
- **BDCC 旧记录根因=观察器假阴性**：旧`observe_i18n.py`的pick_window只认可见且标题非空，旧摘要t=34s其实已有可见空标题`Engine`窗口被丢弃且立刻taskkill；当时Popen30.43s是主机瞬时慢。新观察器三组：纯净对照 Popen0.17s/首可见1.59s/标题5.83s；旧run-copy0.22/2.15/7.51s；新Debug CLI重建pck(7.9s exit0) Popen0.23/首可见1.61/标题7.92s，PrintWindow OCR `BROKEN DREAMS… ENTER/Characters`，WM_CLOSE自然exit0。新pck SHA-256 `119C51B8…932281F1F` 与旧副本相同。**Godot3.6.2安全副本无需拒绝**；只证启动兼容，210条DonationInfo外正文仍英文。
- **告警实现**：GodotAdapter新增 `GodotPatchStats` + `AddCoverageWarnings`：已填N/实际写入M/跳过未匹配K（按原因）、项目条目按扩展名分布；`.tscn/.tres`明说文本场景/资源需Godot资源系统重建（不统称二进制），`.gdc/.scn/.res`分别单列；GodotRunCopy meta新增 FilledTranslations/WrittenTranslations/SkippedOrUnmatched/ProjectEntriesByExt/UnwrittenByReason，仅`stats.Committed`（临时包校验+File.Move成功）才报成功。
- 实测：Mobhent已填**8693→写入7987/未写入706**（全白名单.json，SerializeLiteral原文匹配不到，具体转义/重复未逐条归类，如实计数不静默；.gdc156非白名单未译）；Sachiko1179/657/522=非白名单27(.gdc24+.res3)+白名单.json未匹配495；BDCC46801=.tscn40840+.txt4534+.tres1217+.json210，已填210/写210/未写0，其余46591未译（其中42057非白名单.tscn/.tres、4534 .txt待译）。重建/启动回归：BDCC/Mobhent/Sachiko三者新副本真实启动成功自然退出；GoingFlat/Byte旧完整副本启动OK（Byte旧不完整副本误用会单色失败，换round27完整副本正常，非代码回归）。selftest 1443/1443（集成后）；报告 `docs\evidence\godot-runcopy-bdcc-warnings-2026-12-21.md`，工具 `tools\compat-godot-runcopy\`。

## 6. Godot clean-room 原生桥 POC M5（实验，未进产品）
报告 `docs\evidence\godot-native-bridge-m5-2026-12-21.md`，证据 `tools\compat-godot-native\evidence\m5\`：
- **第三个版本桶 Godot4.4.1 GoingFlat**：clean-room静态定位 Label::_bind_methods 0x1622b40→**Label::set_text RVA0x1621f90**，text偏移this+0x968；发现4.4旧CowData布局（refcount@ptr-16,size@ptr-8,data@ptr）与4.6/4.7(size@ptr-16)不同，按版本切换g_string_abi后读全文本（ON THE RIG/GOING\nFLAT/Six months. One phone./Are you 18 or older?等）；实机Label命中32次/32可读/消费、drop0、卸载存活；**可见中文回填**：年龄确认Label→`[GTBOX-441] 你是否已年满18周岁？`，基线OCR英文0.90→回填后8帧均识别`[GTBOX-441]`~0.85与`你是否已年满18周岁`0.91，其余英文/Yes/No保持；32捕获/applied1/1/drop0/存活卸载。
- **RichTextLabel/Font探索**：4.4.1 RichTextLabel仍直接绑定helper，静态解出add_text0x16b6a60/append_text0x16c53d0/set_text0x16cd600；三钩子已装字节校验通过，但真实GoingFlat启动阶段0命中；仅静态+只读观测，**未实证RichText捕获/回填**；Font未做。
- **运行中映射热重载**：共享内存头version2新增map_generation seqlock；注入器消费者线程约100ms轮询`--map-file` size+mtime，有效变更重建并发发布，无效保留旧表；DLL无锁快照、按译文hash校验缓存、旧缓冲retired、卸载统一归还。真机Mobhent4.7.2同进程同轮覆写文件：旧译`08:00 旧译`×29+`9月1日 旧日期`×14=43，新译`08:00 新译`×22+`9月1日 新日期`×11=33；旧译最后seq129/新译首次seq131一次刷新切换；map_reload_attempts1/success1/errors0/generation2；捕获120/120应用76/76/drop0/坏0；Hook均值18.59µs/max160.7µs；pinned allocations4/reuses72/release_decremented4/**zero_freed2**(旧retired释放)/left_to_engine2(新缓冲)，alive卸载后存活。
- 边界：Label::set_text跨三个精确构建桶4.4.1/4.6.0/4.7.2有真实捕获，4.4.1/4.6/4.7均有可见中文OCR；非通用版本支持；最终热重载二进制在4.7.2验证，GoingFlat4.4.1完整证据来自热重载前同4.4 ABI路径；最终DLL SHA `8ED1E111…AB35`，injector `A001E6D2…B0B8`；无真实Provider/网络/产品接线。

## 7. New engines2 triage（只读/隔离）
报告 `docs\evidence\new-engines2-triage-2026-12-21.md`，工具 `tools\compat-new-engines2\`：
- **SRPG Netoria**：H1.87.25真实注入PASS到标题（game.exe t+1.10s，game-win子窗t+4.27s，t10/22/36/52s OCR `Netoria Tactics/Revolution/New Game/Continue/Config/Wishlist on Steam`，mean175.1/colors1236；关gameGone543/host545/mainFg545/residual0）。未点进New Game。
- **VX Ace HeNTeRia**：默认路径PASS到标题（RGSS Player子窗t+5.50s 1075×822=1.3078原比例居中；t12暂暗mean3.65，t25/40/55 luma177.5/colors191 OCR `HeNTeRia Chronicles…Chapter1…Continue…Game`；关766/768/769ms/residual0）。未点Start/正文。
- **Kirikiri Kagachi**：PASS嵌入/4:3居中/≥86s/推进到标题/关3594ms/residual0；t10/22/32 IPPA/伦理声明，t42.31起标题画面(colors106→878→2564,luma122.96)，但菜单项/语言/正文OCR未取得（美术字碎片），语言选择未证实。9项真实输入(点击/Enter/Space/滚轮)派发。
- **wifes_bedroom**：extract447/9文件，两JSON尾逗号报错属实且内容为对白/直播词池；独立探针用真实GenericTextFilter+JsonDocumentOptions(AllowTrailingCommas=true,CommentHandling=Skip)证：priestess23/23字符串通过、livestream67/70（`<3`,`:3`,`8======D`被既有过滤拒），规范化严格JSON往返文本全等→预计447+90=**537条/11文件**；建议GenericAdapter选用容错ParseJson（回写会去尾逗号规范JSON）；本轮未改共享源码/未做wifi真机。HoleDweller仅data.win不支持。
- **VX Ace鲁克斯利亚遗迹**黑屏见§1已修；其余未验在报告列明。

## 8. 最终交付（待构建补齐）
- 版本1.87.26；主代理最终集成Debug构建0错误、仓库根+全新隔离数据 selftest **1443/1443 PASS**（round30-selftest-debug/logs selftest-20261222-013703.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist补记。


## 9. 最终交付记录（2026-12-22 01:58）
- 代码提交 `70a21a351fe58d794853a83609ffab0ffdb6f2a3`（1.87.26，干净树构建），docs收尾提交后续补记。
- Debug 1.87.26+源码构建0错误；仓库根+全新隔离数据 selftest **1443/1443 PASS**（selftest-20261222-014552.log，round30-selftest-final）。
- H 安装版（Setup来自干净70a21a3）GUI/CLI **1.87.26+70a21a35…**；H selftest **1442/1442 PASS**（selftest-20261222-015601.log）；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round30-uia-smoke-H18726）；H库仍 **80条/失效0**。
- 产物：GTBox-1.87.26-Setup.exe 253,934,346B；zip 283,398,933B；两处dist保留 **1.87.25/1.87.26**；dev/main+主仓库clean。**1.87.19–1.87.26均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机验证均为隔离Debug/隔离副本/独立数据；最终H仅H selftest+发布UIA冒烟，未逐款在最终H重放VX Ace/Ren'Py/Electron/Bastion等。未验项见§1–7与各报告。
