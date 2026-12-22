# GTBox 1.87.34 更新说明（新导入游戏兼容性第 14 轮 / Round 18，ponytail）

本版完成 Round 18：**修掉 Chona + 新确认同类 ChristaAndTonyo 的 Unity嵌入Loading黑屏P0**（仅NTRMAN这两个实测样本启用“独立顶层窗加载完成再嵌入”门控，Chona干净7/7、Christa3/3，其余Unity/非Unity回归不受影响）；修掉 ponytail-review Round10 的 P2 实测项（Electron inlineOwned/常量折叠注释跨行实体、Unity短标签、XUnity孤立`\r`）；Godot M11实验单命令两阶段真实Mobhent端到端通过；H库覆盖更新至68已测/8部分/4未测。仍为本地版本，未push/Release/签名。

## 1. P0修复：Chona / ChristaAndTonyo Unity嵌入Loading黑屏 → 标题门控（仅两实测NTRMAN样本）
报告 `docs\evidence\chona-embed-fix2-2026-12-22.md`，证据/脚本 `tools\compat-chona\evidence\`、`run-rounds.ps1`/`run-host-chona.ps1`/`run-regress.ps1`；**产品改动仅2文件**：`NativeEmbedSession.cs`(+125)、`SelfTest.EmbedDisplay.cs`(2条白名单正反断言)；未改NativeHostWindow/Overlay。
- **背景/根因线索**：H1.87.32/33嵌入Chona后超90s Loading暗屏(luma0.28/15色)，CPU/WS冻结；同构建偶发/诊断次运行可到标题，Player.log成功轮含`TITLE_CG`、停滞轮停在`Setting up 8 worker threads`；事后SetForegroundWindow/AttachThreadInput+Alt等不可靠已回退（前报告chona-embed-fix）。新确认**ChristaAndTonyo（#18 Unity Mono0.342GB）同类**：H1.87.33嵌入后CPU从3.84s冻结/WS250.9→250MB、t10–85 luma0.19/7色 Loading；裸启t14英文主菜单luma78.56/443色。
- **修复**：`StartAsync`找到主窗口后，仅当 `EngineId=unity` 且 `app.info` company=NTRMAN，并且 `Chona.exe/Chona` 或 `ChristaAndTonyo.exe/ChristaAndTonyo`（exe名+product精确白名单）时启用启动门控：
  - 先作为独立顶层窗口加载，200ms轮询`%LocalAppDataLow%\NTRMAN\<product>\Player.log`（KnownFolder路径，不受测试USERPROFILE影响）；Chona等`TITLE_CG created`+600ms收尾；ChristaAndTonyo等`unused Assets to reduce memory usage`+1500ms收尾；45s保底（超时仅告警、按原流程嵌入，不比旧版更坏）。
  - 等待期仅当GTBox本进程抢回前台且游戏仍顶层时归还前台，不抢其它应用；之后按现有比例/去边框/嵌入逻辑。
  - `shortcut:` 仅白名单这两样本；其他类似Unity游戏需实测特征后扩充。
- **真机验收（隔离Debug，干净轮foreignGtbox=0/关回主窗/残留0）**：
  - **Chona 干净7/7通过**：初版窄门控r2a/r2d + 终版泛化r2e/r2f/r2g/r2h/r2i；门控`TITLE_CG created`@14.5–14.7s→嵌入t+16.47–16.96s（≤35s）；t24–44子窗恒定标题 **luma118.78–118.91、colors739–762**，OCR `Click Anywhere to Start`；CPU3.53–3.92s/WS231–235MB（旧停滞1.33s/135.6MB/luma0.28/15色）；关968–1085ms。r2b/r2c被外部H/Sunmeadow抢焦点遮挡作废如实留证。
  - **ChristaAndTonyo终版3/3通过(c2a-c2c)**：标记@11.3/11.6/11.5s+1.5s→嵌入t+13.29–14.04s；t16–36 **luma81.36–81.40、colors463–464**（裸启参照78.56/443），OCR `ChristaAndTonyo Language: English … Start Continue Extra Config Exit NTRMAN`；CPU3.89–4.23s/WS≈258–260MB；关933–1047ms。
  - **回归（均无门控日志）**：adelaideinn到菜单luma77.1/495色 OCR THE INN NEW GAME CONTINUE…关1603ms；ruralhome luma39.0/432–434 OCR The_Rural_Homecoming…关1577ms；adelaide t28 luma115.78/1571色关1021ms；sakura(MZ非Unity) luma108/1907–1940色关415–416ms；全部回主窗无残留。GoingFlat/pone不在library5 runner样本中，本轮未用runner回归；全量selftest覆盖。
  - 集成Rebuild Debug **1484/1484 PASS**（含新增断言；并行Electron/Unity P2测试合计）。
- **限制/未验**：白名单只覆盖这两个实测样本；若拿不到app.info/日志路径或45s内未等到标记则退回原流程（可能仍Loading，不比旧版坏）；加载期先以独立顶层窗露出约11–15s；未点标题菜单/正文/存档/H翻译/长稳。

## 2. P2修复：Electron inlineOwned被外部改写、常量折叠注释/跨行/HTML实体
报告 `docs\evidence\electron-p2-fixes-2026-12-22.md`；仅改 `RuntimeInjection.cs`、`ElectronAdapter.cs`、相关SelfTest（+4 Electron Checks，更新Injection断言），未碰ask。
- **inlineOwned**：WeakSet→**WeakMap(node→最后写入值)**。applyNode在空值early-return之前判断：仅`nodeValue===get(n)`时owned跳过；外部改写则delete owned+orig，回落常规applyNode按新文本翻译/建新orig；禁用还原仅在当前仍为写入值时还原（不覆盖外部新内容）。setNodes/inside同步set写入值。
  - Node真实生成脚本（r18_injection.js 29365字符）：旧review脚本21 PASS/13 FAIL复现T5（rewrite后`Next label这里继续`、disable回旧`Click here to continue`）；**新脚本34/34 PASS**（T5→`下一标签这里继续`、disable→`Next labelhere to continue`、T5b `Third labelPatreon`不还原旧`Play now `、T6/T7 overlay正常）；旧r7 16项16/16 PASS。
- **ElectronAdapter常量折叠**：新增`TemplateCommentRx=/\*[\s\S]*?\*\/|\/\/[^\r\n]*/`在模板/引号mask后mask行/块注释；读字面量前空白跳用`char.IsWhiteSpace`支持跨行`const xn =\n "0.38.2"`；HTML改单次`WebUtility.HtmlDecode(html).Replace('\u00A0',' ')`。
  - 旧apiharness实测B `A GAME v0.0.0`/C `Build v1.2.3`/D空/E双解失败→**新9/9 PASS**（B v0.38.2/C v4.5.6/D跨行v0.38.2/E `Use &lt;b&gt;…`单次解码/E2/F/G正常/H属性id=app不误折/版本行）；真实CLI extract **15,689条**(JS2732/模板2698)、版本行1/旁白1/属性误折0。
  - 真实Electron app-r18 Debug+seed-r10快速回归：标题inline整句中文且`<b>Patreon</b>`原标签保留、无Player app（hits19）；真实CDP Continue→choice中文；exceptionThrown0/logErrors0；harness `round18-regress` PASS gameGone1691/overlayGone1112/mainFg1112/residual=[]；未重跑真实首见对话（沿用round10-claire整句overlay证据+Node T4/T6/T7）；标题OCR截到“准备就绪”未作完整OCR以真实DOM为准。
- **ask**仍未到（无产品改动/未合入）；独立请求仍待后续稳定进屋Continue→Claire Chat验证。

## 3. P2修复：Unity短标签误删 + XUnity孤立`\r`
报告 `docs\evidence\unity-xunity-p2-fixes-2026-12-22.md`；`UnityAdapter.cs`(+14/-3)、`UnityXUnity.cs`(+4/-2)、`SelfTest.Unity.cs`(+8/-2)、`SelfTest.XUnity.cs`(+48)。
- **UnityAdapter再收窄**：`ShortUiLabels`增 `save/load`、`bgm/sfx`、`ok/cancel`、`yes/no`、`play/stop`；单字母不再一律噪声——**非首位独立大写字母B–Z**视为按键/等级提示（保留Press X/Key Z/Plan B/Stage B/Sample B file），首位对象名`F care`/`B - exit`、小写`b card b`/`b disc on`/`r door`仍过滤；TitleCase技术词条件加长度≥2避免x/z∈PropertyWords误当属性；场景短句门槛新增含非首位B–Z独立大写字母且可读（排除A，防止Bastion `Text monster A`泄漏）。
  - 必须保留 **17条**（上轮7+本轮10）全过；旧15噪声全0；只读提取 **Bastion226/223唯一、A Small Village100/87唯一与旧project按(File,Original) diff0增0删**；警告365字1条+8菜单、SAV六菜单在，SourceLang=en。限制：启发式边界/新短标签仍需白名单。
- **UnityXUnity孤立`\r`**：Escape顺序`\`→`\\`、CRLF→LF、LF→`\n`、孤立`\r`→`\\r`、`=`→`\=`；Unescape单遍还原`\\`/`\n`/`\r`/`\=`（字面`\\r`保持字面不误当CR）；导出无裸CR，Import不截断；CRLF保持归LF。新增2 Check：尾三反斜杠+双反斜杠等号+单反斜杠等号3/3；字面`\n`/真实LF/孤立CR保留/CRLF归LF count=4 entries=4 added=4。旧XUnity缓存CLI回归（Bastion3行/SAV45行 Import→Export/Purge→再Import）**ALL_PASS=True**，与task125一致。真实XUnity运行时反斜杠约定仍未真机核对（沿用未验证风险）。
- 集成selftest1484/1484 PASS。

## 4. Godot原生桥M11（experimental）：`run_project.py`单命令两阶段，真实Mobhent端到端通过
报告 `docs\evidence\godot-native-bridge-m11-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m11\`；仅新增标准库编排脚本+测试/文档，**未改DLL/injector/controller/主产品**。
- `experimental/godot_bridge/run_project.py --project <project.json> --game <隔离exe> --output-dir <fresh> [--baseline <已有真实capture>] [--observe-seconds 12] [--game-args "..."]`：预检schema/eligible（坏项目不启动进程）→阶段1新controller无映射有限观察clean stop（或复用已有真实baseline）→阶段2 `project_to_map.generate(--capture)`只由真实观察命中生成map→`map_entries<1`不启live→阶段3 map≥1才新controller实例+新空`live/`应用→输出各阶段回执/捕获/generated.map/map-report.json/summary.json。退出码 **0=ok(map≥1/live clean且applied>0)、1=runtime/BridgeError失败、2=输入/坏项目/非空输出目录、3=no_map(live不启动)、4=no_applied(clean但applied0不算成功)**；失败清理自己的controller子进程，不按名字杀其它进程；输出目录必须fresh不覆盖旧证据。
- 单测 `test_run_project.py` **9 tests OK**；连同project_to_map5+controller10=**24 tests OK**（覆盖坏JSON/schema不启、Excluded/Failed-only不启、0 observed只停基线不启live、复用baseline仅启live、BridgeError不冒充、start抛错但子进程活仍cleanup stop、applied0 exit4、非空输出目录不覆盖等）。
- **真实Mobhent端到端**：首次自动两阶段真实遇一次瞬时suspended远程LoadLibrary超时(exit259/module_loaded=false/无hooks)→工具如实`exit1/status=baseline_failed/ok=false`，未生成map/未启live/未冒充成功；该失败暴露controller.start超时抛错后底层子进程短暂存活清理等待不足→对`_observe`最小加固：异常时无论start是否已抛错都再次cleanup stop（新增单测；未改controller/injector），失败报告归档。
  - 重试自动成功 **exit0**：阶段1真实新基线(pid15316)捕获58/58、非空39/唯一18、SYSTEM观察1次、applied0、drop0、clean；阶段2真实项目8849→eligible6890→observed map仍1条`SYSTEM=>【中】汉化测试文本：SYSTEM`45B SHA`1A8648…075BC`同M10/M10b；阶段3新实例live(pid22768)捕获64/64、非空45/唯一18、**applied1/1**、drop0/unconsumed0/bad0/write0、clean（约38.8s）。
  - 最终代码真实UI运行（复用M10真实baseline跳过基线游戏）：新live pid24440捕获90/90、非空68/唯一21、**applied1/1**完整中文回执、drop0/bad0、clean、exit0；PrintWindow+RapidOCR底栏`【中】汉化测试..`score0.77、4×裁剪`【中】汉化测试`0.838（M10基线同位置`SYSTEM`0.85）；其他英文标签保留；长译文被Label宽度截断，不宣称整句全显。
- 工具SHA：run_project.py `E7DF74D1…B3879A`；test `BA292E64…F67224`；二进制仍M9/M10（DLL`6C47D3DF…6393`/injector`3CB2BB93…46AC`）。**边界**：阶段1无UI自动驱动只定时观察或复用baseline；自动两阶段仅重试一次未做高负载循环，不自动重试瞬时失败；仍实验/仅Label raw/容量8/长译文截断/不接产品默认/真实Provider；底层injector强杀或目标早退沿M8限制需宿主终止/重建。

## 5. H库 Round11：覆盖68已测/8部分/4未测；Christa P0（本版已修）；campmom/queen/muichi通过
报告 `docs\evidence\library-coverage-triage11-2026-12-22.md`（代理完整28.3KB；上游502后代理恢复落盘），轻量证据 `tools\compat-library-triage5\evidence\round11\`=246,807B纯文本（无图/data/home/WebView2缓存），完整证据外部`library5\`。H最终1.87.33+123a1a9b；无人工目视，OCR+像素+几何+进程。
- **ChristaAndTonyo（#18 Unity Mono0.342GB）— P0确认**：H嵌入后t10–85七时点foreign0/own fg/RespondingTrue；游戏CPU t10 3.27→t20 3.84→t85 3.84s冻结、WS250.9→250.0MB、线程110→104；子窗恒luma0.19/std3.53/dark0.9967/7色，OCR仅标题/Loading；关1123ms残留0。裸启同参数t≈8启动暗屏6.49/39色→**t≈14英文主菜单luma78.56/443色** OCR ChristaAndTonyo/Language:English/Start/Continue/Extra/Config/Credits/Exit/NTRMAN至t56稳定→P0确认，**本版§1标题门控已修并3/3验证**。
- **campmom（#16 CampWithMomExtend Unity Mono0.578GB）—干净通过**：t8暗启动5.88/14色→t16 Loading0.25/12色→t24/32英文菜单luma88.10/88.11 colors755/746 OCR Language English/Start/Continue/Gallery/Config/Quit/©2021 NTRMAN；关1066ms残留0。
- **queen（#39 The_Queen_v1.1 Unity Mono+Naninovel0.403GB）—r2干净通过**：t8暗启动0.19/7色→t16/24/32菜单luma147.44/std46.54/colors1177，整窗OCR中文继续游戏/设置/制作人员/新游戏/For Adults Only/©2021 TRMA；关1018ms残留0；中文菜单为游戏自带不归因H。
- **muichi（#43 無知っ娘マオと堕落の街 MV1.494GB）—到标题/画面（边界）**：内置WebView2子窗1264×822 t8–32 luma55.27/55.26/55.10/55.18、std≈70.7、colors1873–1874；子窗OCR日文乱序含堕落/街/始/統，无清晰菜单选项但非黑非白无error；关430/432/432ms残留0；未裸启/未点菜单/H翻译未验。
- 覆盖：#16/#18/#39/#43转已测→**68已测/8部分/4未测**；剩余未测4：#7 IVAV(12.062GB>4GB跳过)、#14 Arrival of the Goddess(3.281GB本轮未选/未测非失败)、#19 Corrupting_your_Guild(14.435GB>4GB跳过)、#30 RH2(0.359GB四样本上限未选/未测)。未验全部未点正文/存档/缩放/H翻译/无人工目视。

## 6. 仍留的Review P2/边界
- GodotRunCopy旁置复制仍无大小/数量/类型上限（静态未实测大目录，未修）。
- Electron ask逐字span overlay未到真机/未合入；toast canvas不可只读（边界同前）。
- Chona/Christa门控仅这两个白名单；其他慢加载/加载停滞Unity需实测后扩充。
- LonaRPG P0未关（自动阈值探索已结束；建议外部窗到标题/手动嵌入或默认外部窗）。

## 7. 最终交付（待构建补齐）
- 版本1.87.34；主代理集成Rebuild Debug0错误、仓库根+全新隔离数据 selftest **1484/1484 PASS**（round38-selftest-debug/logs selftest-20261222-191335.log）；待Release/Setup/H安装/H selftest/UIA/最终H Chona+Christa快复核/commit/dist。


## 8. 最终交付记录（2026-12-22 19:52）
- 代码提交 `f4ef9e97193685f1239cccc1c0c5d7d74455ddd3`（1.87.34，干净树构建；docs收尾提交后续补记）；两仓库已sync。
- Debug 1.87.34+源码构建0错误；仓库根+全新隔离数据 selftest **1484/1484 PASS**（selftest-20261222-191335.log，round38-selftest-debug）。
- H 安装版（Setup来自干净f4ef9e97）GUI/CLI **1.87.34+f4ef9e97193685f1239cccc1c0c5d7d74455ddd3**；H selftest **1483/1483 PASS**（`gtbox-audit-20261218\h18734-selftest\logs\selftest-20261222-194339.log`，一次通过）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round38-uia-smoke-H18734一次通过）。
- **最终 H1.87.34 实际安装版 Chona+Christa 快复核通过**（主代理直跑 `tools\compat-chona\run-host-chona.ps1 -HostExe H:\Game\Other\GTBox\GTBox.exe`；日志归档`tools\compat-chona\evidence\release18734-chona.log`/`release18734-christa.log`；完整外部evidence `library5\evidence\{chona,christa}-h18732-release18734`）：
  - **Chona**：H PID16492；日志`Unity 启动门控：Player.log 已出现 “TITLE_CG created”（17.1s，归还前台0次），600ms后转入嵌入`；t24/32/38 子窗 **luma118.77/std61.02/colors741（恒定）**，子窗OCR含 `Click Anywhere to Start`，游戏CPU3.59s/WS231.2MB（旧停滞1.33s/135.6MB/luma0.28/15色）；关gameGone1014/hostGone1014/mainForeground1014ms、oldHostsAlive=[]、residualGamePids=[]、主窗回前。未点正文/未验H翻译；仅到标题。
  - **ChristaAndTonyo**：H PID7376；日志`Player.log 已出现 “unused Assets to reduce memory usage”（11.5s，归还前台0次），1500ms后转入嵌入`；t24/32/38 子窗 **luma81.38/std43.22/colors452（恒定）**，子窗OCR `Language … Start … Continue Extra Config … Exit … NTRMAN`，游戏CPU4.44→4.45s/WS262.5MB（旧停滞3.84s/250MB/7色 Loading）；关gameGone1036/hostGone1036/mainForeground1036ms、无残留、主窗回前。未点正文/未验H翻译；仅到主菜单。
- 产物：GTBox-1.87.34-Setup.exe **95,744,149B（91.3MB）**；zip **104,919,049B（100MB）**；保持排除docs/evidence瘦身（与1.87.33同量级）。两处dist保留 **1.87.33/1.87.34**；dev/main+主仓库clean。**1.87.19–1.87.34均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮其余真机：Electron隔离Debug真实标题/Continue/choice回归；Unity只读提取diff0/XUnity旧缓存回归；M11真实Mobhent自动两阶段/UI运行；H库Round11在H1.87.33实际版（Christa P0确认后本版修复并在最终H复核）；无活动GTBox/Game/注入器窗口。
