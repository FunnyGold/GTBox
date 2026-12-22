# GTBox 1.87.31 更新说明（新导入游戏兼容性第 11 轮 / Round 8，ponytail）

本版完成 Round 8：修掉新确认的 **ntragent（RPG Maker MV）H内置WebView2宿主黑屏 P0**（启动数据库同步 XHR 垫片，3/3真机到中文主菜单）；Godot 原生桥 M9 扩到**第四个版本桶 JustanNPC 4.7.0**并可见中文菜单回填；H库Round8/8b复核：tenants慢加载撤回P0、unholy实际16:9撤回P1、adelaide干净通过，覆盖56已测/8部分/16未测；LonaRPG门控变体仍不足已回退P0未关闭；Electron ask/toast边界查清无产品改动。仍为本地版本，未push/Release/签名。

## 1. ntragent（RPG Maker MV 官方中文）H内置WebView2宿主黑屏 P0 → 已修
根因/修复/报告 `docs\evidence\ntragent-host-fix-2026-12-22.md`，证据/工具 `tools\compat-ntragent\`。
- **复现**：H1.87.30内置WebView2宿主注入 ntragent 后只启H自身（无Game/nw），子窗1264×822，t8/14/20/28 恒近黑 luma1.07/std14.62/20色，OCR恒 `Error Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')`；同副本裸NW.js正常到中文主菜单（t≈16，luma74.06/≈1215色，OCR `全員寝取2/开始游戏/继续游戏/设置`）。
- **根因（硬证据）**：隔离Debug冷启动`NavigationCompleted`后107ms控制台error精确指向`http://127.0.0.1:<本地端口>/js/plugins/Hakubox_Translate.js:279`，随后`SceneManager.onError`停游戏主循环；同一构建紧接warm启动无错到中文主菜单，属竞态。System.json合法（17,881B/57键/无BOM/严格JSON），14个启动data JSON全合法。MV `Scene_Boot.create()`先`DataManager.loadDatabase()`发14个异步XHR（System排第13）再`ConfigManager.load()`；Hakubox经`applyData→setLanguage→loadLocalTranslateFile`的`setTimeout(100ms)`回调直接读`$dataSystem.gameTitle`。GTBox本地HTTP（短连接+6并发上限）下System解析晚于100ms回调→TypeError→`SceneManager.onError`→`stop()`永久停主循环→黑屏错误字。时序探针：baseline warm成功时`$dataSystem`于约3382ms才变object，距推算100ms回调≈3394ms仅约12ms余量，冷启动翻车。
- **最小修复（3文件 +42行）**：
  - `MvMzInjector.WebViewMvBootSyncShim`：文档最早仅把MV启动数据库`DataManager`两参`open('GET','data/X.json')`强制同步；正则仅Actors/Classes/Skills/Items/Weapons/Armors/Enemies/Troops/States/Animations/Tilesets/CommonEvents/System/MapInfos/Test_*；**地图/maps、显式async/带第三参的请求、MZ不碰**。
  - `RuntimeHostWindow.InitAsync`：仅`StaticHttp && EngineId=="mv"`时在Navigate前`AddScriptToExecuteOnDocumentCreatedAsync`挂接；失败只记日志继续。
  - `SelfTest.Injection.cs`：+1 shim断言（两参GET/args[2]=false/System|MapInfos/不包含\/maps\/）。
- **真机A/B（隔离Debug补丁默认启用、无探针）**：
  - 修复后连续 **3/3到中文主菜单**：OCR均含`开始游戏|继续游戏|设置`，全程无Hakubox/gameTitle错误；UIA关闭宿主 **300/287/291ms** 销毁，游戏残留0/GTBox余量0。
  - 探针：14个启动DB在约2875–2999ms同步加载，`$dataSystem`于约2995ms（`loadDatabase()`内）即object、errors=[]；baseline为异步并发且晚至ConfigManager.load后约88ms。
  - 回归：MV nursery到中文标题菜单（新游戏/继续游戏/回想，关187ms）；MZ Mogitate标题（关287ms）；MZ NTR Hunter（`ntrhunter NTR STUDIOS`，关217ms）；均无残留。
- **集成**：主代理无并行ReBuild Debug0错误；仓库根+全新隔离数据 selftest **1476/1476 PASS**（含新增shim断言；round35-build-debug/round35-selftest-debug）。代理自己240s超时未拿到结果（并行构建影响），主代理结果为准。
- **边界/未验**：未在最终H1.87.31实装版跑 ntragent 全流程（仅同源隔离Debug；最终H仅selftest/UIA冒烟，见§6）；未测读档/存档/翻译命中/长稳；仅针对MV WebView2 StaticHttp宿主启动DB两参异步XHR；若未来有MV插件依赖这些DB异步完成语义/自定义`data/`路径变体，需实测（shortcut可扩展）；同步XHR会短暂阻塞页面加载（14个本地小JSON），换取初始化顺序正确。临时诊断 worktree `E:\Downloads\DeepSeek\gtbox-ntragent-wt` 保留在仓库外，主工作区仅含最终最小垫片。

## 2. Godot原生桥M9（experimental）：第四版本桶 JustanNPC 4.7.0 可见中文回填
报告 `docs\evidence\godot-native-bridge-m9-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m9\`；仍实验/无产品接线。
- **第四桶独立定位**（不盲套4.7.2）：隔离副本 JustanNPC_0.2.exe 109,387,776B SHA5AD34BCF…0D723 + pck89,233,092B SHA37247EB0…9C1C3；Godot v4.7.stable.official x64映像0x69D3000。PE/Capstone：Label绑定RVA0x18880a0..0x188d1bd；`0x1888457 lea rax,[rip+0x4d62]`→**Label::set_text RVA0x188d1c0**；text偏移this+0x860；入口14B `415741565756534883ec404889cb`；现代CowData ABI(string_abi=0)。与Mobhent4.7.2(0x18911d0)不同；verify_bucket新增`godot_4_7_0_justan_x64`（exe名/映像大小/SHA/入口字节），四桶校验exit0。
- **bridge/injector/controller扩桶**：kHookCount9→10新增slot9 Justan Label，仅bucket3安装；旧桶RVA/ABI/分支未改。**真实发现**：默认`--suspended-inject`在Justan上远程LoadLibraryW线程STILL_ACTIVE(259)超时、无hooks/capture（证据归档suspended-mode-failure，不夸大）；复用已有`--early-inject`真实成功；controller仅对Justan桶自动选`--early-inject`，其余三桶仍`--suspended-inject`，无新增用户选项。
- **真实中文回填+OCR**：controller最终early运行pid14772：捕获100/100、47非空/35唯一(Start/Load/Gallery/Options/Exit等)、drop0/unconsumed0/bad0/write_errors0；mapping `m9-justan-menu-zh.map` Start/Load/Gallery/Options/Exit→`[GTBOX-M9] 开始/读取/画廊/设置/退出`；**applied7=consumed7**（开始1/读取1/画廊2/设置2/退出1），pinned_allocations5/reuses2/release5/left_to_engine5，Hook均值7.899µs/max50.7µs；卸载存活true、无残留。PrintWindow+RapidOCR：baseline识别Start/Load/Gallery/options/Eit；回填后识别`[GTBOX-M9]开始`、读取、设置、退出，右菜单裁剪识别画廊+`[GTBOX-M9]`，fullmenu裁剪一次识别五中文菜单名开始/读取/画廊/设置/退出；未映射标题保留原样；装饰字体marker OCR有少量误读。
- **回归/边界**：pone4.6真实回归仍suspended/bootstrap/resumed，捕获182/182/applied1(Auto→自动档)/drop0/clean，Justan槽计数0；Mobhent4.7.2与GoingFlat4.4.1本轮只verify exit0+路径核对，未重跑实机/OCR；RichText/Font无新捕获（Justan RichText仅静态引用）。10单测OK；最终DLL `6C47D3DF92F744425148EF439264F840557FC784AF968262E0CB9D6ADD776393`(27648B)/injector `3CB2BB939D93036A82B1DA7B4D92F02A2FF2C3A4DECB701FF5B50B5C222646AC`(421376B)。**风险**：Justan依赖early运行注入（放弃挂起恢复前的强保证，不保证其他配置永不漏钩）；四个精确构建桶手动布局，非通用Godot4.7支持/非产品默认路径。

## 3. H库 Round8 / 8b：覆盖56已测/8部分/16未测；tenants/unholy撤回候选、adelaide通过，ntragent P0见§1
报告 `docs\evidence\library-coverage-triage8-2026-12-22.md`、`library-coverage-triage8b-2026-12-22.md`，清单 `tools\compat-library-triage5\coverage.md`，H1.87.30真实版隔离副本无人工目视（OCR+像素+几何+进程）：
- **unholy 不洁圣女 Unholy maiden v1.08（MZ内置WebView2宿主）— P1比例撤回**：子窗1264×822 luma160/≈1950色 OCR New game/Continue/Load/Options/不洁圣女 v1.08；逐行/列亮度分析四帧：顶部56行+底部55行纯黑（luma0），中间rows56..766共711行，左右无黑列→**实际内容1264×711=1.7778(16:9)**，与原生package/data System 1280×720=1.7778一致，只是上下居中黑边(共111行/13.5%)，无拉伸/裁切；关闭gameGone490/host492/mainFg492ms returnedToMain/ownPid residual0。未重开H仅像素边界，未点New Game/翻译未验。
- **tenants Tenants_of_the_Dead_v1.08（Unity Mono）— P0候选撤回：是慢加载非黑屏**：H长采样到t145：t8/12近黑(luma0.26/10色)，**t25.4到主菜单 luma38.54/422色**，t40–145稳定luma38.06–38.77/427–437色，OCR Language/NTR TENANTS OF THE DEAD/Start/Extras/Config/Credits/©；全程foreignGtbox0/fg本轮游戏/本H/RespondingTrue CPU3.17→10.14s WS371→398.6MB；关闭927ms回主窗/ownPid/residual0。裸启同参数同副本 t≈6 luma4.55/26色→t≈12暗屏仅标题→**t≈20到同一菜单luma38.94/403色**稳定；→原生自身也需约12–20s暗屏加载，H约25s内到菜单并稳定，撤回P0，记通过(仅主菜单)。
- **adelaide Adelaide_Remake_v1.01（Unity Mono+Naninovel+预装ReiPatcher/AutoTranslator）— 无并发干净r3通过**：H PID48604→游戏PID42648嵌入UnityWndClass1264×711(t+2.33s)；t8 luma4.17/28色→t16过渡31.98/11色→**t24/32/40稳定菜单luma115.78/116.67/115.78、std62.9–63.6、1568–1571色**；OCR `v1.01（中文）…开始/回忆/赞助/仅限成人/Copyright@2021 NTRMAN`；foreignGtbox0/fg自身；关闭980ms回主窗/ownPid/residual0。预装AutoTranslator/ReiPatcher存在但直接启主exe，菜单中文系内置或预装补丁自生效未区分、**不归因H翻译**；未点开始/正文，H翻译流程未验。round8 r1/r2受并发污染作废保留。
- **ntragent**：P0确认并见§1已修；Round8 H轮与裸启对照证据保留。
- 覆盖：Round8 4样本后55已测/9部分/16未测→8b adelaide转已测，最终 **56已测/8部分/16未测**；unholy/tenants注记撤回P1/P0，ntragent P0保持。未验：菜单点击后/正文/存档/缩放/翻译。

## 4. LonaRPG间歇停滞：变体D收窄门控仍1/2，已回退；P0未关闭
报告 `docs\evidence\lonarpg-embed-fix3-2026-12-22.md`；`NativeEmbedSession.cs`/`SelfTest.EmbedDisplay.cs`已恢复HEAD，无产品改动进入本版。
- **宽松门控中间版fix3b曾Lona 5/5到标题**（均CPU活跃触发，等待18.4–34.9s，嵌入19.45–36.03s，title≤t92–112，t130保持luma86.6–89.5/colors267–308，关闭395–1083ms残留0）**但误伤其他VX Ace**：把初始550×445也算动态等待→rux✓原6s，Mogitate✓，**sayoko被误入动态等待embed10.1s**（原6s，虽亮），**hent误入动态等待45.2s超时才嵌、t27仍非标题/亮白luma234.63 colors52、关闭gameGone15484ms**→必须收紧。
- **收窄门控fix3c**（仅宽600–800且宽高比≥1.5的宽屏小窗进入动态等待；每250ms置前；仅CPU持续≥20%单核2s才嵌；45s保底；550×445/646×509不入动态等待）：**r1✓**等待21.6s CPU活跃True embed22.96→title≤112 luma88.87/296、t130 luma86.36/265、关778/780/780ms残留0；**r2✗**等待45.2s超时(CPU活跃False) embed46.95→t130仍LOADING ARP6 SKILLS(CPU5.39s/WS105.3MB luma36.33/69)，关360/361/361ms残留0。**1/2不足，立即停止，r4/r5未跑，已回退**；selftest候选Debug1477全过仅代码断言；回归未重跑（失败立即停）。
- **教训/下一步**：持续置前能让Lona切全屏并加载，但CPU≥20%持续2s判据临界不稳（r2瞬时21.9%未持续→超时慢爬）。下一步改稳健进度判据（累计CPU≥8–10s或WS/私有内存/OCR脱离LOADING等）或外部窗到标题后再嵌；仍需≥5–10轮+完整回归；**P0未关闭**。

## 5. Electron只读字幕覆盖延伸调查（本轮无产品改动）
报告 `docs\evidence\electron-typerwriter2-2026-12-22.md`（src零改动，task122字幕层保留；未跑selftest因无代码变动，HEAD基线1475）。
- 只读JS：说话人名`.lu-dialog__speaker`（`.lu-dialog__name`内）与选项`.lu-choice__label`均为普通`textContent`节点，现有applyNode理论上可译，无需额外overlay（若加overlay会挡可点击label）；ask `.lu-dialog__ask-text`由`_buildInto`建逐字`span.lu-c`（同旁白）→唯一同构未覆盖缺口，已写最小扩展方案（同updateTypeOverlay增加ask容器+独立只读Shadow盒子+rect>0守卫）但**本轮未真机到达实际ask，验证不足按约定不合并**；toast `.lu-toast`经`_renderToast`先replaceChildren再全部canvas绘制，外层textContent/innerText为空，原文只在私有`_toastSpecs` Map→DOM只读无法安全取源文本，不硬改，建议游戏本地化/OCR。
- 真机：`round8-live` Continue→choice（中文）→Space→保存HUD，`__ranch.state.flags=[intro]`/day1 hour8/playerName=Ethan/level farm；玩家(22.5,27.525)距Claire(10,10.8)约21单位；后续导航轮因world加载~20–30s/CDP Eval超时/焦点竞争未到Claire，**未取得实际说话人名译文/ask/choices点击真机DOM+OCR+推进证据，不冒充已验**；WM_CLOSE各轮无残留(gameGone≈1174–1619ms)。建议下一轮可靠自动化目标(10,11.4)真实WASD+Space触发_meetClaire验证。

## 6. 最终交付（待构建补齐）
- 版本1.87.31；主代理集成Rebuild Debug0错误、仓库根+全新隔离数据 selftest **1476/1476 PASS**（round35-selftest-debug/logs selftest-20261222-091144.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist与体积补记。


## 7. 最终交付记录（2026-12-22 09:45）
- 代码提交 `f19c6dc`；清理误纳入的ntragent运行缓存（WebView2 data/home/bin共约424MB，工具目录441.5→17.3MB，仅留脚本与轻量证据）提交 `81ec00411a95c81672171c60ffa27ecf028355ae`；以该干净提交构建1.87.31；docs收尾提交后续补记。
- Debug 1.87.31+源码构建0错误；仓库根+全新隔离数据 selftest **1476/1476 PASS**（selftest-20261222-091753.log，round35-selftest-final）。
- H 安装版（Setup来自干净81ec004）GUI/CLI **1.87.31+81ec0041…**；H selftest **1475/1475 PASS**（selftest-20261222-092923.log）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round35-uia-smoke-H18731一次通过）。
- **最终H1.87.31真机复核 ntragent（关键P0修复）通过**（报告`docs\evidence\release-1.87.31-ntragent-verify-2026-12-22.md`，小证据`tools\compat-library-triage5\evidence\release-1.87.31\`=53KB小文本，无大图/data/缓存进仓库）：H PID30060，SHA256 D05B6094…83CD2D0，无并发foreignGtbox=[]/foregroundAtStage 5/5本H，Responding=True CPU7.52→7.53s WS298→295MB；内置WebView2子窗1264×822，t8/16/24/32/40 **luma59.90/59.96/59.72/59.96/59.71、colors1108/1107/1098/1107/1097、std≈81.86**；整窗中文OCR每帧均见`开始游戏/继续游戏/设置`及标题`全員寝取2…Ver26.08.21`；OCR正则查`gameTitle|Hakabox|Uncaught|TypeError|Error`全为0（对照H1.87.30恒Error/luma1.07/20色）；关闭 **gameGone339/hostGone340/mainForeground340ms**、returnedToMain True、foregroundAfterIsOwnPid True、residual0、oldHostWindowsAlive=[]。顺带MZ回归unholy内置WebView2未回归：t8/16/24 luma117.76→160.24/160.23 colors1207/1956/1954、OCR菜单正常无error、关gameGone404/host405/mainFg405ms residual0。未点开始/继续/设置、未验正文/存档/H翻译（菜单中文为官方中文）。其余旧MZ/MV回归见前Dev证据。
- 产物：GTBox-1.87.31-Setup.exe **95,713,050B（91.3MB）**；zip **104,864,071B（100MB）**；保持排除docs/evidence瘦身（1.87.30 95.7MB/104.8MB同量级，对比1.87.29 436.6MB/476.9MB -78%）。两处dist保留 **1.87.30/1.87.31**；dev/main+主仓库clean。**1.87.19–1.87.31均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机：ntragent A/B隔离Debug3/3+最终H1.87.31真机通过；M9四桶实验真机；库tenants/adelaide/unholy无并发H1.87.30（unholy1.87.31复测）通过；Lona候选已回退未进版P0未关；Electron无源码改动。最终H只做H selftest/UIA冒烟+ntragent/unholy定点复核，未逐款重放其余游戏。清点无活动GTBox/Game/注入器窗口。
