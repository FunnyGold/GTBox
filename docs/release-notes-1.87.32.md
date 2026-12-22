# GTBox 1.87.32 更新说明（新导入游戏兼容性第 12 轮 / Round 9，ponytail）

本版完成 Round 9：**没有主产品功能源码改动（src 与1.87.31相同，仅版本号/文档；H1.87.32为同源重建批次）**；新增 Godot 原生桥实验工具 `project_to_map.py`（真实GTBox项目JSON→map，Mobhent真实命中/OCR）；H1.87.31最终版 H库Round9四样本无并发全通过（覆盖60已测/8部分/12未测）；LonaRPG稳健进度判据仍4/5失败已回退P0未关闭；Electron查明Claire在屋内/农场NPC present=false但未成功进门，无ask产品改动。仍为本地版本，未push/Release/签名。

## 1. 本轮性质：验证/实验工具批次，主程序行为同1.87.31
- `src/`、`publish.ps1`（除版本号）、主产品代码相对1.87.31 HEAD `408030f` **无功能改动**。本轮产出为：实验工具`experimental/godot_bridge/project_to_map.py`+自检、H库有效复测、Lona候选回退报告、Electron导航调查/Node持久CDP脚本/证据、文档。H1.87.32为按每批流程从干净树重建安装（行为同1.87.31）；最终H验证见§6。

## 2. Godot原生桥M10（experimental）：真实GTBox项目→Godot map工具与Mobhent真实命中
报告 `docs\evidence\godot-native-bridge-m10-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m10\`；**不改DLL/injector/controller/主产品代码**。
- **新增**`experimental/godot_bridge/project_to_map.py`+`test_project_to_map.py`（仅标准库）：
  - 只读GTBox `*.project.json`的`Segments[].Original/Translated/File/Locator`；键规范化同`RuntimeDictionary.Normalize`（NFKC+Unicode空白折叠+trim）。
  - **只输出规范化键与原始Original逐字节相同的条目**（native桥目前raw精确比较不做规范化）；规范化后才命中的明确跳过计数不虚报。
  - fail-closed跳过并统计：原文>127B/译文>255B、换行/控制符、原文或译文含`=>`、原文以`#`开头、译文首尾ASCII空白/tab；不转义冒充原文；富文本方括号按普通Label字面量保留不解析；同键同译文去重保留首次；同键不同译文**整键排除**（真实样本0冲突，合成单测覆盖）。
  - 上限**8条**（共享内存`GTBOX_MAP_MAX`）；无capture按项目顺序取前8仅确定性fallback；`--capture baseline.jsonl`按真实`text_captured`原文频次只选观察到的项目键最多8条；输出UTF-8无BOM LF每行一条；先临时文件再原子替换；`--report`聚合统计。
  - 自检：生成器4项+controller既有10项=**14 tests OK**。
- **真实项目统计**（外部合成测试项目 Mobhent2,853,781B SHA C5B2A43A…02A4，不是H数据/真实Provider译文）：全部8849→Excluded156/空156→语义有效8693；规范化不符180/原文超长476/目标首尾空白543→wire候选唯一键**6890**；重复译文键364/额外重复646；冲突0/0；方括号条78；observed-ranked只生成**1条**`SYSTEM=>【中】汉化测试文本：SYSTEM`（45B，SHA256 `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`）；默认first8生成8条但实际applied0（不能盲装前8）。
- **真实Mobhent4.7.2+controller验证**（隔离副本，M9二进制未改）：无映射基线81捕获/81消费/62非空事件/18唯一，applied0，clean；经Continue→点击→Skip后PrintWindow OCR底栏`SYSTEM` score0.85。项目生成map运行79捕获/79消费/57非空/21唯一，**applied1=消费1**（map_index0，完整译文回执），drop0/bad0/clean；同位置OCR **`【中】汉化测试.`** score0.85，4×底栏裁剪`【中】汉化测试`score0.808（长译文被Label宽度截断）；未映射SHOPPING/GAMES/RELATIONS保留英文。较长会话126捕获/103非空事件/22唯一，applied1，drop0/unconsumed0/bad0/write0，均值12.45µs/max49.4µs，clean：唯一原文命中**1/22=4.545%**、非空捕获事件命中**1/103=0.971%**（含空126则0.794%）、命中后回填1/1=100%；默认first8反例58捕获/39非空/18唯一**applied0**。
- **最小产品接线设计（仅文档，未改产品）**：默认关闭显式实验开关；仅`EngineId=godot`且verify_bucket四精确桶之一才尝试，未知回退普通路径不改原件；隔离run-copy两阶段：①无映射观察基线并clean stop→②`project_to_map.py --project --capture基线 --out本次map --report`→③新controller实例+新空目录启动映射（Justan自动early，其余suspended），游戏退出/用户停用调用stop()；map0条/全冲突/无有效译文回退不盲塞；未知桶/BridgeError/hooks_skipped/目标早退不得当running；强杀风险按M8；不联网/不上传项目/译文/截图/OCR。**瓶颈/边界**：仅Label::set_text raw精确；RichText/Font/非Label不支持；容量8、规范化差异、长译文截断；只能作显式实验接点，不能宣称整项目实时汉化；Justan外置pck产品侧另验哈希（本轮仅记录）。工具SHA `8EF8C8F3…B8E0`；二进制未变仍M9：DLL `6C47D3DF…6393`/injector `3CB2BB93…46AC`。

## 3. H库 Round9：最终H1.87.31四样本无并发全部通过，覆盖60已测/8部分/12未测
报告 `docs\evidence\library-coverage-triage9-2026-12-22.md`，轻量证据 `tools\compat-library-triage5\evidence\round9\`=116,587B纯文本（无图片/data/home/WebView2缓存）；完整证据留外部`library5\`。H1.87.31+81ec004 SHA D05B…CD2D0；无人工目视，仅OCR+像素+几何+进程，仅到主菜单/标题。
- **sana（#73 Sana v1.2，MV0.504GB，内置WebView2宿主）— r3干净通过**：H PID43936，全程foreignGtbox=[]/fg本H/RespondingTrue CPU6.88s WS285→283MB；t8/16/24子窗1264×822 **luma67.34/67.21/67.44、colors626/621/627**；OCR `Sana v1.2 My Girlfriend Advanced to the Dancer Class / New Game / Continue / Options`。实际画布顶/底各99黑行+左右各224黑列→内容**816×624=1.3077**居中，与原生816×624同比例无拉伸；关345/346/346ms回主窗/ownPid/残留0。r1/r2被Lona/Mobhent污染时点作废。
- **sakura（#3 樱子被夺走的故事 桜子寝取られ譚 Ver2.0，MZ1.618GB）— r3干净通过到标题画面**：H PID21468，t8/16/24/32 foreign=[]/fg本H/RespondingTrue CPU6.92→6.94s WS288.5→285MB；子窗1264×822 **luma108.12/108.19/108.30/108.16、colors1882/1922/1933/1928**，非黑非白无错误；整窗OCR稳定仅标题「樱子被夺走的故事…Ver2.0」，**按钮OCR未识别**（未点/裸启未跑，菜单可操作性未验如实）；画布左右各94暗列→内容约1076×822=1.309与原生813×621≈1.309同比例，容器黑边非拉伸；关370/372/372ms回主窗/ownPid/残留0。r1/r2污染作废。
- **seasons（#33 Seasons of Loss v1.03，Unity Mono2.872GB）— 干净通过，慢加载约30–45s**：H PID24900/游戏PID5092嵌入UnityWndClass1264×711(1.7778)，foreign=[]/fg游戏或本H/RespondingTrue CPU0.95→5.91s WS118.6→323.4MB；t10/20/30加载暗屏luma0.25/12色 OCR仅`Loading...`；**t45/t60到英文主菜单 luma25.74/25.75、dark0.195、colors446/428**，OCR `Language: English / Start / Continue / Gallery / Config / Credits / Quit / ©2022-2025 NTRMAN`；关866ms回主窗/ownPid/残留0。未误判黑屏P0；未跑裸启基线/H翻译未验。
- **adelaideinn（#12 Adelaide_Inn_v1.0，Unity Mono+Naninovel0.359GB）— 干净通过**：H PID22076/游戏PID18140嵌入UnityWndClass1264×711(1.7778)，t8/16/24 foreign=[]/fg游戏(t8)或本H(t16/24)/RespondingTrue CPU1.41→6.16s WS113.4→198.4MB；t8白亮启动页luma245.68/33色→**t16/24稳定英文菜单luma80.62/77.59、colors501/498**，OCR `THE INN / NEW GAME / CONTINUE / CG GALLERY / SETTINGS / CREDITS / EXIT / Copyright@2019 NTRMAN`；关1538ms回主窗/ownPid/残留0。更正旧注记：顶层无AutoTranslator/ReiPatcher。
- 覆盖：#3/#12/#33/#73转已测 → **60已测/8部分/12未测**（剩余未测：#2 HC3、#7 IVAV、#14 Arrival of Goddess、#16 CampWithMomExtend、#17 Chona、#18 ChristaAndTonyo、#19 Corrupting Guild、#30 RH2、#34 Seed My Wife、#39 The_Queen、#40 The_Rural_Homecoming、#43 無知っ娘マオ）。未验：全部未点菜单进正文/存档/缩放；Sakura按钮未识别/裸启未测；seasons仅H慢加载无裸启；均未验H翻译、不把游戏自带文本归因H。

## 4. LonaRPG间歇停滞：变体E稳健累计CPU/WS判据4/5，r5仍停滞；不采纳已回退，P0未关闭
报告 `docs\evidence\lonarpg-embed-fix4-2026-12-22.md`；`NativeEmbedSession.cs`/`SelfTest.EmbedDisplay.cs`已恢复HEAD `408030f`（diff空），无产品改动进入本版。
- 变体E：窄门控宽屏小窗（约600–800宽且宽高比≥1.5）每250ms置前；嵌入判据WS≥250MB或累计CPU≥10s，90s超时保底（其他VX原6s路径不置前）。WS外部等待期长期仅83–109MB从未达250，实际触发靠累计CPU10s。
  - r1✓ 90.1s超时保底(WS107MB/CPU9.6s差0.4)→embed91.87→title≤t105(luma87.75/colors311完整菜单)→t140保持(87.97/259)，关1108ms残留0；
  - r2✓ 等待72.9s CPU10.0s/WS105→embed74.29→title≤t85(luma87.71/314)→t140保持(87.68/288)，关444/446/446ms残0；
  - r3✓ 等待64.2s CPU10.0s/WS103→embed70.13→title≤t85(luma87.38/301)→t140保持(87.49/271)，关968/968/394ms残0；
  - r4✓ 等待69.8s CPU10.0s/WS107→embed70.93→title≤t105(luma88.01/310)→t140保持(88.22/266)，关717/721/721ms残0；
  - **r5✗** 等待62.4s CPU10.0s/WS109→embed63.63，此后CPU/WS停10.28→10.62s/102.5MB，t65~t140 luma36.4–36.8/colors80–103，OCR全程`LOADING LONA PORTRAIT`未到标题，关670/673/673ms残0。
- **4/5成功仍不足≥5/5或6/6，按约定立即停、不采纳、已回退**；r5证明CPU10s仍靠边界，触发嵌入后可能停滞；不建议再调阈值耗轮。候选selftest Debug1479/1479（含4条变体E断言）仅代码自检；rux/sayoko/hent/Mogitate回归未执行（失败即停）。
- **下一步建议**：不再试自动阈值；对此类大工程保持独立外部窗到标题后再嵌/提供手动“嵌入”动作或明确取舍，另立产品交互方案。**P0未关闭**。

## 5. Electron只读字幕/ask延伸（Round9，无产品改动）：Node持久CDP导航到农场近Claire，查出她在屋内，未进门
报告 `docs\evidence\electron-typerwriter3-2026-12-22.md`；**src零改动、未合并ask代码、未跑selftest（无产品改动；HEAD 408030f上次记录1476/1476非本轮实测）**。
- 新写Node24持久CDP WebSocket控制器`r9_agent.mjs`（真实CDP鼠标点击Continue+真实rawKeyDown/keyUp WASD/Space、无OS焦点依赖、单次Eval毫秒级；只读`__ranch`位置小步导航、逐步日志）。
- 真机成功：标题→真实点击继续→开局选择中文→Space→HUD `flags=[intro]`、day1 hour8、playerName=Ethan、region Sunmeadow Ranch/farm；玩家从(22.5,27.525)真实WASD走到(10.0839,12.329)，距理论Claire(10,10.8)约1.53、facing≈(0,0,-1)朝北；`round9-claire` harness PASS（gameGone1280ms/overlayGone1708ms/residual=[]）。
- **查明未触发对话原因**：只读`__ranch`实时query显示farm的`claire_farm` NPC `present=false, sprite.visible=false`，其他农场NPC（vagrant/mayor__farm/sammy__farm/jack__courier）也present=false，`r.wife=null` → `_findInteractable`永久忽略NPC、`_target`空、Space无对话。**Claire在house内**（house.json约7.4,3.9），需从农场`exit:door_house`（kind=exit,label=Enter,pos(10,9.1),radius≈1.3817,disabled=false）按Enter进屋，再触发_meetClaire。
- 尝试两阶段到门：只读tileMap.isWalkable z10.0–12.6 x7..13全true；colliders仅房屋大box x7.4–12.6/z4.55–8.25、门口小box/circles（含圆12.4,12.9 r.26）等；但实际在z≈12.30处按W `moved=0`（S/A/D正常），sidestep只在x10.1–12.2，round9-house 78步停在(11.79,12.30)未到门半径，`insideState.npcs=[]`仍farm；具体移动阻挡原因未查明，按约定停止未再试。
- **边界**：未进入任何对话，**未取得说话人名/choice/ask真机DOM+OCR证据**；ask `.lu-dialog__ask-text`逐字span方案仍未合入；toast canvas边界同前；typewriter overlay本轮未在对话复跑（代码未改，Round6 7句证据有效）。工具`r9_agent.mjs`/`r9_tail.js`/seed-r9/r9_probe*.mjs与round9证据目录保留供后续。下一轮可修正进屋导航（门Enter）或改从屋内/存档点触发对话。

## 6. 最终交付（待构建补齐）
- 版本1.87.32（仅版本/文档/实验工具，无主产品功能源码改动）；待Debug selftest/H安装/H selftest/UIA/commit/dist与体积补记。


## 7. 最终交付记录（2026-12-22 10:55）
- 代码提交 `61941cf434c300935e396bbd4f3f25ede6b1c064`（1.87.32，干净树构建；相对1.87.31主产品功能源码无改动，仅版本/文档/实验M10工具/验证证据）；docs收尾提交后续补记。
- Debug 1.87.32+源码构建0错误；仓库根+全新隔离数据 selftest **1476/1476 PASS**（selftest-20261222-104400.log，round36-selftest-final）。
- H 安装版（Setup来自干净61941cf）GUI/CLI **1.87.32+61941cf4…**；H selftest **1475/1475 PASS**（selftest-20261222-105119.log）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round36-uia-smoke-H18732一次通过）。
- 产物：GTBox-1.87.32-Setup.exe **95,727,619B（91.3MB）**；zip **104,878,555B（100MB）**；保持排除docs/evidence瘦身（1.87.30 95.7MB/104.8MB、1.87.31 95.7MB/104.9MB同量级）。两处dist保留 **1.87.31/1.87.32**；dev/main+主仓库clean。**1.87.19–1.87.32均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机：H库Round9四样本在H1.87.31实际版无并发4/4通过；M10真实Mobhent4.7.2+四桶实验二进制未改；Lona候选已回退未进版P0未关；Electron无源码改动。最终H1.87.32只做H selftest/UIA冒烟+版本确认（主程序行为同1.87.31；ntragent/unholy等最终H1.87.31验证见前版及本版先生效）。清点无活动GTBox/Game/注入器窗口。
