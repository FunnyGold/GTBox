# H 库 80 条覆盖盘点 + 未测真实游戏 Triage（library5，H 1.87.27，2026-12-22，task-114）

## 0. 结论摘要（先看这里）

- **只读盘点**：`H:\Game\Other\GTBox\data\library.json` 共 **80 条**，80 条 ExePath 均存在；未改 H 库、H 数据、原件或产品源码。对照既有 `docs/evidence`（2026-12-21/22）报告，分类为 **已测 49 / 部分覆盖 11 / 未测 20**；逐条清单见 [`tools/compat-library-triage5/coverage.md`](../../tools/compat-library-triage5/coverage.md)（脚本 `coverage.py` 只读 H 库生成，外部副本 `gtbox-compat-20261221\library5\coverage.json`）。`部分` 仅表示有裸启/仅静态/安全副本或受污染记录，**不等于通过**。
- **选样 5 个此前无运行证据的未测样本**（全部复制到外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\games\<key>`，不在仓库）：
  1. `genes` — **Genes_of_Glory**：库判 generic（“资料打进 exe，暂不支持”），实为 **Construct 3 HTML5 + WebView2 封装**；40MB。裸启✅；H1.87.27 注入✅ 嵌入 `WindowsWebview2Wrapper`，1264×711，菜单 OCR，关闭 408ms 回主窗、残留 0。
  2. `immortal` — **Above The Immortality Realm**：**Unity IL2CPP**（`GameAssembly.dll` 82MB + `il2cpp_data`，无 MonoBleedingEdge）；0.885GB。裸启✅；H 注入✅ 嵌入 `UnityWndClass`，1264×711，标题页 OCR 清晰，关闭 915ms 回主窗、残留 0。
  3. `phereon` — **Portals Of Phereon**：**Unity Mono + 预装 BepInEx Doorstop**（`BepInEx/core/BepInEx.Preloader.dll`、`doorstop_config.ini enabled=true`、`winhttp.dll`）；1.205GB。裸启✅（约 24s 到中文免责声明）；H 注入后能嵌入 1264×711，但子窗画面从 +11s 到 +27s **三帧像素哈希完全相同、近黑静止、OCR 全空**。**P0 候选（嵌入后黑屏/卡加载），单轮证据、尚待延长复现确认**，详见 §4。
  4. `mother` — **Mother's Lessons**（杂兵七夜汉化版）：**Unity Mono + Naninovel + 预装 ReiPatcher/XUnity AutoTranslator**；0.575GB。裸启✅（24s 到菜单 OCR）；H 注入能嵌入 1264×711，t8 近黑→t16 亮屏 30 色→**t24 捕获被另一子任务 H 实例（pid 11556，`GTBox · LonaRPG`）覆盖/抢前台**，该轮 `returnedToMain=False` 为并发污染，**不能判 P0，需无并发复测**，详见 §5。
  5. `lustvoyage` — **The Lust Voyage v1.04**：普通 **Unity Mono 对照**（无 BepInEx/ReiPatcher）；0.61GB。裸启✅（24s 到菜单 OCR：Language English / Start / Continue / Gallery / Config / Credits / Quit）；**H 注入两次都因其它子任务 H 安装版进程占用而中止，本轮未取得 H 结果**，如实列为待验。
- **本轮未改任何产品源码、版本、Release、签名，不 commit/push，不联网**；只写 `tools\compat-library-triage5\` 与 `docs\evidence\library-coverage-triage5-2026-12-22.md`；运行数据全部在外部 `library5\`。全部本轮副本进程已退出（检查 `ExecutablePath like ...\library5\*` 为 0）。

## 1. H 可执行文件与环境（本轮实测对象）

- `H:\Game\Other\GTBox\GTBox.exe`：FileVersion `1.87.27.0`，ProductVersion `1.87.27+abbb5431c7cfd2ef59c788743e499923950307cd`，SHA256 `1DF6D62C0BE7CB36B55CD76D06CE6CB6A7B81DC0CF4A4F850504174D833EB175`；每次注入运行的 `result.json` 均记录实际启动 PID 路径与哈希等于该 H 安装版（`pathIsHInstall=True hashMatchesH=True`）。
- 运行根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`；每样本独立 `data\<key>-h18727`、`home\<key>-h18727`（含 APPDATA/LOCALAPPDATA/TEMP/USERPROFILE）、`evidence\<key>-h18727`；裸启独立 `home\bare-<key>-h18727`、`evidence\bare-<key>-h18727`。
- 隔离库由脚本从零构造：只含一条本样本副本条目；settings `SourceLang=ja; TargetLang=zh-CN; ProviderId=echo; AutoCoverOnLaunch=false; UpdateAutoCheck=false; AllowIl2CppAutoInstall=false; InstallRuntimePlugin=false; EmbedLaunchMode=follow; EmbedDesignAspect=auto; EmbedAspect=fit; EmbedAutoFixDpiScaling=true`（即不自动下载/安装运行时插件，不触网）。
- 脚本复用并最小改写自 `tools\compat-new-engines2`：
  - `tools\compat-library-triage5\run-host-test.ps1`：真实 H 主窗 + UIA「注入运行」+ 进程/窗口树追踪 + 多时点整窗与子窗裁切 `CopyFromScreen` 截图 + 像素统计 + Windows OCR（zh-Hans-CN/en-US）+ UIA「关闭」+ 关闭耗时/回主窗/残留统计。改写仅：runnerRoot→`library5\`、版本标签 `h18727`、5 个样本表、并发等待逻辑（只把 H 安装版自身路径视作占用，绝不杀其它 GTBox；finally 只清理本脚本 appPid 与 `library5\games\<key>` 根内进程）。
  - `tools\compat-library-triage5\bare-launch.ps1`：隔离副本裸启动对照（不经 GTBox），记录窗口、像素、OCR、时间线并清理本次副本进程。
  - `inventory.py` / `coverage.py`：只读 H 库；`inventory.py --out <外部根>` 统计每条大小/文件数/存在性；`coverage.py` 生成 `coverage.md`（断言 80 条全覆盖）。
- 截图实现事实（`tools\compat-triage\WinProbe.cs` L165–218）：整窗截图先临时置顶宿主再 `CopyFromScreen`（近黑时回退 `PrintWindow(...,2)`）；子窗裁切 `CaptureWindowRect` 直接 `CopyFromScreen(childRect)`。故并发的另一个 H 窗口若也临时置顶会污染整窗/子窗截图（§5 已实际观察到），而干净并发下的暗屏是真实屏幕像素。

## 2. 覆盖盘点（80 条）

| 分类 | 数量 | 说明 |
|---|---:|---|
| 已测 | 49 | 既有报告 47（对魔忍风雪、被侵犯勇者IV、Nursery、A Small Village、Ashfall、GALs、GoingFlat、LonaRPG、Mogitate、pone、sayoko、seeds-of-chaos、Sunmeadow、TheHeroine、agent_feminine、连公主、索瓦蕾、Abyssal、鲁克斯利亚、Elf、HeNTeRia、Rabbits、Ruins of Mist、BrokenSky、Wife、Kagachi、Millhaven、Bastion、BDCC、HoleDweller、JustanNPC、Netoria、wifes_bedroom、Club Bifrost、NTR Hunter、Family Legacy、lioras、Milkmaid、This goddess、Garden of Glass、Anamnesis、Byte、Mobhent、PokeBreeder、RJ01534777、Perfect Pair、Whispers）+ 本轮 `genes`、`immortal`。其中 JustanNPC/Perfect Pair 按 task-114 既有覆盖清单记账，本轮未重测。 |
| 部分 | 11 | 既有部分 8：种付勇者传2（仅裸启）、HeroPartyMustFall（仅裸启，样本自带 traceback）、InterdimensionalTFRogueWIN（仅静态提取无可用副本）、Project Hadal（仅安全副本历史实测被闸拦）、Sachiko（仅安全副本裸启，H 未验）、ZombieSurvivalGame（仅静态，加密 0 提取）、鬼父（仅裸启，样本自身保护认证失败）、魅魔庄园（仅静态，v1 安全闸拦）。本轮部分 3：`phereon`（P0 候选）、`mother`（并发污染待复测）、`lustvoyage`（仅裸启通过，H 待验）。 |
| 未测 | 20 | 亨特里亚编年史3（MV）、樱子（MZ）、不洁圣女（MZ）、全員寝取2（MV）、IVAV（Unity 12.062GB，仅历史隔离复制未运行，>5GB 本轮排除）、Adelaide_Inn / Adelaide_Remake（Unity+ReiPatcher 目录）、Arrival of the Goddess（Unity 3.281GB）、CampWithMomExtend / Chona / ChristaAndTonyo（Unity Mono）、Corrupting_your_Guild（Godot 14.435GB >5GB）、RH2 / Seasons of Loss / Seed My Wife / Tenants_of_the_Dead / The_Queen / The_Rural_Homecoming（Unity Mono）、無知っ娘マオ（MV）、Sana/My_Girlfriend_Advanced…（MV，证据仅路径扫描）。 |

未测清单里最多的是 Unity 系（尤其 NTRMAN 合集与预装 ReiPatcher 的两款）和大量重复 MV/MZ；本轮据此优先选“generic 壳引擎 / Unity IL2CPP / Unity Mono+BepInEx / Unity Mono+Naninovel+ReiPatcher / 普通 Unity Mono 对照”五类，且全部 ≤1.3GB 可快速隔离复制，未复测已广泛验证的 Godot/MZ/MV。

## 3. 样本静态判定与选样理由

| key | 库内引擎判定 | 实测静态签名（只读原件/副本） | 大小/代表风险 |
|---|---|---|---|
| `genes` | generic / 资料打进 exe（暂不支持） | `GoG_V_0603.exe` 594,944B；`package.json` 具 Construct 3 导出字段 `c3-app-icons/exported-properties/messages.install-webview2-required/hosting-mode windowed`，`main=index.html`，`www/` 大量 JSON/媒体（data.json 2.43MB、scripts、fonts、Scenes、Chapter1/2）；实际窗口类 `WindowsWebview2Wrapper` | 40MB；**未知壳/HTML WebView2 风险**；库判 generic 但非传统 Bakin/GameMaker，H 的 generic 宿主是否可承载未证实 |
| `immortal` | unity / Unity | `AboveImmortalRealms.exe` 672,256B；`UnityPlayer.dll` 33.56MB；`GameAssembly.dll` 82.33MB；`AboveImmortalRealms_Data\il2cpp_data`；无 `MonoBleedingEdge` → **IL2CPP**；数据目录有 `level0`、`resources.assets`、`D3D12` | 0.885GB；未测 Unity IL2CPP 真实样本（既有 GALs 也是 IL2CPP 但为 6000 版，此款另有独立 `D3D12` 目录） |
| `phereon` | unity / Unity | `PortalsOfPhereon.exe` 646,656B；`UnityPlayer.dll` 24.9MB；`MonoBleedingEdge\`；`BepInEx\core\BepInEx.Preloader.dll`+Harmony/Mono.Cecil；根 `winhttp.dll`、`doorstop_config.ini enabled=true,target_assembly=BepInEx\core\BepInEx.Preloader.dll`；`PortalsOfPhereon_Data\data.unity3d` 1.213GB；无 il2cpp_data → **Mono + BepInEx** | 1.205GB；**大型单 asset 包 + 自带预加载器**，最可能和 H 注入/重父窗口/启动参数冲突 |
| `mother` | unity / Unity | `Mother Lessons Mitsuko.exe` 650,752B；`MonoBleedingEdge\`；`Mother Lessons Mitsuko_Data\Managed\`+`NaninovelData\`；根预装 `AutoTranslator\`、`ReiPatcher\`、`SetupReiPatcherAndAutoTranslator.exe`、`Mother Lessons Mitsuko (Patch and Run).lnk`；库 ExePath 指向主 exe 而非 .lnk → **Mono + Naninovel + 预装 XUnity/ReiPatcher** | 0.575GB；**已有汉化补丁加载器 + 视觉小说框架**，高代表性；H 是否与预装 ReiPatcher/自动翻译器冲突未验 |
| `lustvoyage` | unity / Unity | `VoyageOfLust.exe` 650,752B；`UnityPlayer.dll` 26.0MB；`MonoBleedingEdge\`；`VoyageOfLust_Data\`；无 BepInEx/ReiPatcher → **普通 Unity Mono** | 0.61GB；作为与 `phereon`/`mother` 比较的干净 Mono 对照；计划中被并发阻塞未完成 H 轮 |

## 4. P0 候选：Portals Of Phereon（Unity Mono + BepInEx）H 嵌入后近黑静止

**状态：P0 候选，未最终定性；仅一轮 H 真机观测，需延长与对照复现。**

- 原生裸启（`library5\logs\bare-phereon.log`、`evidence\bare-phereon-h18727\`）：`PortalsOfPhereon.exe` PID 20756；t+3.78s 出现 `UnityWndClass title='PortalsOfPhereon' rect=356,198,816,639 client=800x600`；截图像素：shot1（t≈8s）meanLuma 237.13/656 色（白/亮启动图），shot2（t≈14s）meanLuma 246.22/591 色，**shot3（t≈24s）meanLuma 34.83/19993 色，OCR 读到中文免责声明“本游戏仅限成人游玩…未满18周岁…退出游戏”与 `PortalsOfPhereon`**；进程存活 30s+。→ 样本自身在 H 外能正常加载到交互前免责声明。
- H1.87.27 注入（`library5\evidence\phereon-h18727\`、`library5\logs\host-phereon.log`）：脚本先等待并确认另一子任务 H 占用退出（`waitedForFreeSec=56.3`），04:05:38 UIA「注入运行」=True；H 启动 PID 40112（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler32.exe` PID 33724；t+8.27s 检出于宿主子孙：`SUB hwnd=0x4305EA cls='UnityWndClass' title='PortalsOfPhereon' rect=328,195,1264,711 client=1264x711 parent=0x300764`，宽高比 1.7778 与原生 800×600（1.333→H 按客户区等比嵌入）、嵌入日志 `客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`；H 进程存活，窗口持续可见。
- **异常证据**：子窗裁切截图 `03-t8-game.png`、`03-t16-game.png`、`03-t24-game.png` **三个 SHA256 完全相同（前缀 `1AFDD0D4091D16FE`）**，像素均 **1264×711、meanLuma 21.61、stdLuma 3.02、distinctColors 28、darkRatio 0、nearWhite 0**（近乎均匀暗灰/黑），子窗 OCR 三次均空（len=0）；对应 host 整窗 OCR 只有 H 标题栏/宿主提示 `Portals Of Phereon … 已嵌入 … 父 0x300764`，看不到游戏正文。采样时刻为注入后约 t+11.1s / +19.1s / +27.2s，即**注入后至少 27s 仍冻结在近黑帧**；而裸启同时长已到免责声明。
- 关闭：UIA「关闭」后 `gameGoneMs=1550 hostGoneMs=1550 mainForegroundMs=1550 returnedToMain=True`，`residualGamePids=[]`，appAlive=True，foregroundAfter 为本轮 GTBox PID 6332「GTBox — 游戏翻译工作台」→ **关闭/回主窗/残留测试通过，问题集中在嵌入后的画面/加载**。
- H 关闭前日志（`gtbox-before-close.log`）仅 4 行关键记录：`[接管检查] … 未命中 PortalsOfPhereon.exe`、`[启动器追踪] 启动前快照…`、`发现本次新出现的同根进程 UnityCrashHandler32.exe … 计入本次启动归属`、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778…`；无失败/异常栈。运行后 `library5\games\phereon` 无新增/修改文件（原 `BepInEx\` 只有 `core\`，无新 `LogOutput.log`/config）；隔离 home 仅出现 NVIDIA DXCache、Intel ShaderCache 及 H 自身 WPF 临时目录，LocalLow 下无 `Player.log`/`output_log`。
- **根因候选（未定，按优先级）**：
  1. **BepInEx Doorstop 预加载器与 H 嵌入/重父窗口或启动参数交互导致挂起/黑帧**：裸启（无 H、默认参数）24s 出正文；H 下（H 添加 resolution 参数并重父 `UnityWndClass`）≥27s 静止暗屏。需裸启带完全相同参数（`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）对照以分离“参数”与“重父/嵌入”。
  2. **该老版 Unity/Mono 游戏在重父后渲染暂停或首帧未恢复**（HUD/窗口消息循环挂起）；或 `BepInEx` 控制台/异常框被 H 嵌入流程隐藏。
  3. **加载显著变慢而非永久黑屏**：BepInEx 注入 + 大 `data.unity3d` 1.2GB 可能让首画面超过 27s；需延长时点 30/45/60/90s 复测才能区分。
  4. 截图失真可能性较低但未排除：子窗用屏幕 `CopyFromScreen` 真实区域取样且本次主窗前台正常、其它 Unity 样本同法正常；但未做物理屏幕拍照/视频核验。
- **建议复现/下一步（未执行，时间到点）**：
  - `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-library-triage5\run-host-test.ps1 -Key phereon -SampleOffsets '10,25,40,60,85' -WaitSec 95 -Tag long`（Tag long 保留原证据，不覆盖本轮 `phereon-h18727`；需无其它 H 并发）。
  - 裸启对照参数：可给 `bare-launch.ps1` 加 `-Args '-screen-fullscreen 0 -screen-width 1264 -screen-height 711'` 后同法采样；以及在副本中临时重命名 `doorstop_config.ini`/`winhttp.dll`（仅副本）做“禁 BepInEx”对照，确认是否加载器相关。
  - 在隔离 home 下设置/查看 Unity Player.log（`AppData\LocalLow\<company>\<product>\Player.log`，本轮未找到）或用 H 日志的进程存活+帧差证明冻结。
- 证据索引：`library5\evidence\phereon-h18727\{result.json,timeline.txt,gtbox-before-close.log,gtbox-final.log,03-t8-game.png,03-t16-game.png,03-t24-game.png,03-t8.geometry.json,04-before-close.processes.json,05-after-close.png}`；裸启 `library5\evidence\bare-phereon-h18727\{shot-001.png,shot-002.png,shot-003.png,timeline.txt}`；日志 `library5\logs\host-phereon.log`、`bare-phereon.log`。

## 5. P0 未定：Mother's Lessons（Unity Mono + Naninovel + 预装 ReiPatcher/XUnity）首轮 H 结果受并发污染，需无并发复测

- 裸启（`library5\logs\bare-mother.log`、`evidence\bare-mother-h18727\`）：PID 44728；t+3.36s `UnityWndClass title='Mother Lessons: Mitsuko' rect=551,146,818,788 client=802x749`；shot1（t≈6s）meanLuma 7.89/2382 色，OCR 成人警告全文；shot2（t≈14s）meanLuma 2.38/1096 色，仅标题（黑过渡）；**shot3（t≈24s）meanLuma 90.14/33294 色，OCR `V1.0 (ENG) Mother's Lessons… 加载 制作人员 退出 仅限成人/版权所…`**；进程存活 30s+。→ 裸启正常到主菜单。
- H1.87.27 注入（`library5\evidence\mother-h18727\result.json`、`library5\logs\host-mother.log`）：脚本等另一 H PID 44468 退出（waited 49s）后于 04:08:44 点击「注入运行」；启动游戏 PID 2200 + `UnityCrashHandler64.exe` PID 33028（cmd 带 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；t+2.00s 检出于宿主子孙 `SUB hwnd=0x3D07F2 cls='UnityWndClass' title='Mother Lessons: Mitsuko' rect=328,195,1264,711 client=1264x711 parent=0x1E037C`，比例 1.7778；嵌入日志 `客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`。
- 多时点（按注入点击计）：
  - t8（实际 t+11.59s）：**仅本窗口有效**（整窗 OCR 标题为 Mother's Lessons 汉化版）。子窗 1264×711，**meanLuma 0.19、stdLuma 3.53、distinctColors 7、darkRatio 0.9967、OCR 空**——接近纯黑（可能加载过渡）。
  - t16（t+19.42s）：整窗 OCR 仍是 Mother 标题；子窗 **meanLuma 171.90、stdLuma 104.04、distinctColors 30、nearWhite 0、OCR 仅 `每 & 10 1`**——亮色大色块/白屏类过渡或错乱，非可读菜单。
  - t24（t+27.10s）：**已受污染**——子窗 meanLuma 239.20/std 10.38/17 色/OCR 空，而**整窗 OCR 变成 `LonaRPG … 父 0x2E30`**，与本轮游戏 Mothers 无关，证明此时屏幕采样区域被另一 H 窗口覆盖。
  - 并发证据：另一子任务 H 进程 **PID 11556 创建于 04:08:54**（本轮 Mother 会话 04:08:44 点击后约 10s 启动），其窗口标题 `GTBox · LonaRPG`；关闭阶段本脚本于 04:09:13 发 UIA 关闭，`gameGoneMs=1145 hostGoneMs=1145 mainForegroundMs=1145`（自身主窗一度在前），但最终 **`returnedToMain=False`，foregroundAfter={pid:11556, process:'GTBox', title:'GTBox · LonaRPG'}`**——前台被另一 H 实例抢走；旧脚本只等待启动前无 GTBox，未能阻止启动后其它子任务插入。旧日志 `00-main-buttons.json`/`timeline.txt` 记录 preexisting GTBox=44468，之后 11556 在运行中出现。
- **结论**：不能把 t24 异常或 `returnedToMain=False` 归因于 Mother's Lessons/H 缺陷；该轮受并发污染作废，**P0 未定**。t8 近黑→t16 30 色亮屏的过渡也需无并发延长轮确认真实终态（裸启 24s 已到菜单，H 该轮没有取得菜单 OCR）。同时该样本带预装 ReiPatcher/AutoTranslator/Naninovel，库直接启动主 exe 而非 `(Patch and Run).lnk`，其与 H 自身注入/嵌入的交互仍完全未验。
- 后续复测命令（未执行）：`run-host-test.ps1 -Key mother -SampleOffsets '8,16,24,36,50' -WaitSec 60 -Tag clean`；要求启动前及全程无其它 H 安装版进程（本轮已把脚本改为启动前只等 H 安装版自身，但**未加运行中互斥锁**，并行调度时仍可能被插队；建议 lead 串行化所有 H 真机轮次，且关闭判定应要求 `foregroundAfter.pid == appPid` 而不只看标题）。
- 证据索引：`library5\evidence\mother-h18727\{result.json,timeline.txt,03-t8-geometry.json,03-t8-game.png,03-t16-game.png,03-t24.png,gtbox-before-close.log,05-after-close.png}`；裸启 `library5\evidence\bare-mother-h18727\`；日志 `library5\logs\host-mother.log`、`bare-mother.log`。

## 6. 其余样本实测记录

### 6.1 Genes_of_Glory（generic/Construct3 WebView2）— 裸启 + H 注入通过（仅启动/画面/关闭；翻译未验）

- 裸启（`bare-genes.log`、`evidence\bare-genes-h18727\`）：PID 43340；t+5.95s 出现 `WindowsWebview2Wrapper title='GoG_V_0603' rect=234,234,656,399 client=640x360`（package.json 声明 640×360）；shot1 t≈8s meanLuma 4.05/361 色（启动暗）；shot2/3 t≈14/24s meanLuma 47.22/1297 色，OCR `GoG_V_0603 New Game`；进程存活 32.8s，脚本清理隔离 PID。
- H1.87.27（`host-genes.log`、`evidence\genes-h18727\result.json`）：H PID 22828，t+2.0s 主窗；UIA「注入运行」True；游戏 PID 8436 于 t+0.77s 出现，cmd 无额外参数；t+5.55s 嵌入 `SUB hwnd=0x100744 pid=8436 cls='WindowsWebview2Wrapper' title='GoG_V_0603' rect=328,195,1264,711 client=1264x711 depth=2 parent=0x450EA0 rootOwner=0x5A0DE6`（其下为 `Chrome_RenderWidgetHostHWND`）；H 日志 `嵌入宽高比：客户区 1.778，窗口 1.644，启动 1.778 → 按设计比例等比处理`。
- 画面/OCR：子窗 t8/t16/t24（注入后 t+11.9/18.9/27.0s）均 1264×711，**meanLuma 47.64/47.64/47.69、std 74.3、164/162/163 色、nearWhite≈0.024**，子窗 OCR 均 `Load New Game Settings Quit`（另有噪声字），整窗 OCR 见 `Genes Of Glory V0.6.0.3 … Load New Game Settings`。→ 菜单已渲染，不黑屏；并非只有宿主壳。
- 关闭：UIA「关闭」sent=True，`gameGoneMs=408 hostGoneMs=409 mainForegroundMs=409 returnedToMain=True`；`residualGamePids=[]`，`appAlive=True`，foregroundAfter 为本轮 main（GTBox PID 22828，标题「GTBox — 游戏翻译工作台」）；`05-after-close.buttons.json` 与主窗按钮一致。
- 结论：**通过（裸启/H 注入/嵌入等比/菜单可见/关闭回主窗/无残留）**。未验：H 对该 generic 样本的实际翻译/提取能力（WebView2 内 JSON 驱动文本是否被提取、DOM 文本是否回填）、点击 New Game 后流程、enable-devtools/R5 等更广兼容；本轮只证明 H 能以 WebView2 宿主正常起画面并关闭。库内 EngineName 仍为「资料打进 exe 的游戏（暂不支持）」，建议后续评估是否把 Construct3/WebView2 导出识别为 html/webview 类或至少保留通用宿主支持。

### 6.2 Above The Immortality Realm（Unity IL2CPP）— 裸启 + H 注入通过（仅到标题页；XUnity/IL2CPP 翻译未验）

- 裸启（`bare-immortal.log`、`evidence\bare-immortal-h18727\`）：PID 19228（+UnityCrashHandler64 PID 2292）；t+3.9s 起始 818×788 启动画面 meanLuma 34.92、OCR `AboveImmortalRealms GREAT…`；t+8.94s UnityWndClass rect `312,160,1296,759 client=1280x720`（1.778）；t≈14/24s shot2/3 meanLuma 147.60/147.57、79798/79857 色，OCR `Above The Immortal Realm / DLsite v0.4.3…续…`；30.4s 仍存活。
- H1.87.27（`host-immortal.log`、`evidence\immortal-h18727\result.json`）：H PID 34540，UIA「注入运行」True；游戏 PID 19608（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ UnityCrashHandler64 PID 37840；t+2.17s 嵌入 `SUB hwnd=0x2002FA pid=19608 cls='UnityWndClass' title='AboveImmortalRealms' rect=328,195,1264,711 client=1264x711 parent=0x110744`（嵌入瞬间树中曾见 rect 640,300,1280,750，随后稳定为宿主子窗 1264×711）；日志 `嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`。
- 画面/OCR：子窗 t8/t16/t24 均 1264×711，**meanLuma 153.94、std 69.5、distinctColors 1711、nearWhite 0.0146、darkRatio 0.0087**；子窗 OCR 见 `Above The Immortality Realm / DLsite v0.4.3…`，整窗 OCR 含标题与「续…」等菜单字。非黑屏/非白屏，画面稳定三帧一致。
- 关闭：`gameGoneMs=915 hostGoneMs=915 mainForegroundMs=915 returnedToMain=True`；`residualGamePids=[]`，appAlive=True，foregroundAfter 本轮 main PID 34540「GTBox — 游戏翻译工作台」。
- 结论：**通过（Unity IL2CPP 原生窗口嵌入/等比/标题画面可见/关闭回主窗/无残留）**。未验：点击进入正文/交互、IL2CPP 运行时翻译（settings 禁止自动安装 IL2CPP 插件，本轮未装未测）、XUnity 文本提取/回填、`D3D12` 子目录的渲染后端实际使用情况。

### 6.3 The Lust Voyage v1.04（普通 Unity Mono 对照）— 裸启通过；H 未执行（并发阻塞）

- 裸启（`bare-lustvoyage.log`、`evidence\bare-lustvoyage-h18727\`）：PID 26588（+UnityCrashHandler64 PID 17488）；t+3.42s `UnityWndClass title='VoyageOfLust' rect=551,146,818,788 client=802x749`；shot1 t≈6s meanLuma 7.86/2375 色、OCR 成人警告全文；shot2 t≈14s meanLuma 2.34/1083 色、仅标题（黑过渡）；shot3 t≈24s **meanLuma 79.59/59204 色，OCR `VoyageOfLust … Language: English / CHARACTERS / ISLE / Start / Continue / Gallery / Config / Credits / Quit / V1.04 / © 2023 NTRMAN`**；30.5s 仍存活，脚本清理隔离进程。
- H 注入：**未执行**。第一次 04:10 左右脚本启动时检测到其它子任务 H 安装版 PID 11556（LonaRPG）占用，等待 150s 仍占用后中止（未启动任何 H 或游戏进程）；04:17:12 第二次在补齐并发过滤后仍检测到其它子任务 H 安装版 PID 51912 占用，立即中止（`library5\logs\host-lustvoyage.log` 记 `…检测到已有 H 安装版 GTBox.exe 进程…：51912`）。因此 `The Lust Voyage` 只有裸启数据，**H 嵌入/像素/OCR/关闭回主窗全部未验**，不作通过或失败结论。
- 后续复测命令（未执行）：`run-host-test.ps1 -Key lustvoyage -SampleOffsets '8,16,24' -WaitSec 32`（无 H 并发时）。

## 7. 覆盖边界、未验与如实声明

- 覆盖清单的 49 条“已测”来自多轮既有报告压缩记账，既有报告的验证深度差异很大（有的端到端中文正证、有的仅启动/嵌入、有的仅静态），本清单不重复逐条断言翻译质量；`coverage.py` 中注明了主要依据报告名，精确状态以对应原报告为准。
- 本轮 5 个样本都只观察到 **启动/标题/免责声明/主菜单**，没有做菜单点击后的真实玩法、存档/读档、退出确认弹窗、窗口缩放/最大化/DPI 混合、多显示器、输入法/键盘焦点、翻译提取/回填/质检；所有“通过”仅限 §6 各项实测范围。
- 本轮没有修改或新建任何产品源码，也没有修复产品缺陷；`tools\compat-library-triage5\` 仅新增测试脚本与覆盖清单。无网络访问。无 commit/push/Release/签名操作。未触碰原件、H 真实 `data\library.json` 或 H 数据目录内容。
- 图像查看工具在本会话不可用（模型不支持图像输入、modlens 未配置 provider），因此**没有人工目视截图**；所有画面结论来自 Windows OCR 文本、`WinProbe.Stats` 像素统计与截图文件哈希。建议 lead 集成前目视复核关键截图（尤其 `phereon` 暗屏与 `mother` t24 污染帧）。
- 并发边界：本轮亲眼看到其它子任务在 04:08:54 启动 H PID 11556（LonaRPG）并在 04:12–04:17 持续占用 H，导致 Mother 首轮 t24 采样被覆盖、Lust Voyage H 两轮无法启动。现有脚本只做启动前等待 H 安装版空闲，**没有跨进程运行期锁**；lead/后续并行任务应串行化 H 真机轮次。其它子任务的自建 GTBox 副本（如 new-electron\app-r5、vn-custom debug）也会出现在 `Get-Process GTBox` 列表，不能用按名称计数判断 H 占用，应比较 `ExecutablePath` 与 `H:\Game\Other\GTBox\GTBox.exe`。
- 文件清理：本轮所有隔离游戏进程与 H 测试实例均已退出；脚本 `finally` 只杀 `library5\games\<key>` 路径内进程与本次 H PID。未删除其它子任务进程或文件。`library5\games\` 保留 5 份隔离副本（约 3.3GB）供 lead 复现；如磁盘需释放可删整个外部 `library5\`，不影响仓库/H 库。

## 8. 工具与证据索引

| 项目 | 路径 |
|---|---|
| 覆盖清单（80 条） | `tools\compat-library-triage5\coverage.md`（生成脚本 `coverage.py`；外部结构化副本 `library5\coverage.json`） |
| 库盘点原始数据（含大小/文件数） | `library5\inventory.json`（`inventory.py --out` 生成） |
| 测试脚本 | `tools\compat-library-triage5\run-host-test.ps1`、`bare-launch.ps1`（复用自 `compat-new-engines2`，仅最小改写） |
| 运行日志（含并发/等待/裸启时间线） | `library5\logs\bare-genes.log`、`bare-immortal.log`、`bare-phereon.log`、`bare-mother.log`、`bare-lustvoyage.log`、`host-genes.log`、`host-immortal.log`、`host-phereon.log`、`host-mother.log`、`host-lustvoyage.log`（最后一份仅两次中止记录） |
| 本轮 H 逐样本证据 | `library5\evidence\<key>-h18727\`：`00-executable.json`、`00-runtime-process.json`、`result.json`、`timeline.txt`、`03-t{8,16,24}.{png,geometry.json,zh.ocr.txt,en.ocr.txt}`、`03-t*-game.png`、`03-t*-game.zh.ocr.txt`、`gtbox-before-close.log`、`gtbox-final.log`、`04-before-close.*`、`05-after-close.png`、`05-after-close.buttons.json`（`lustvoyage` 无此目录成功运行结果） |
| 裸启逐样本证据 | `library5\evidence\bare-<key>-h18727\shot-{001,002,003}.png`、`shot-*.{zh,en}.ocr.txt`、`timeline.txt` |
| 隔离副本 | `library5\games\{genes,immortal,phereon,mother,lustvoyage}\`（原件仅只读复制，副本内运行） |
| 隔离数据/用户环境 | `library5\data\<key>-h18727\`、`library5\home\<key>-h18727\`、`library5\home\bare-<key>-h18727\` |
| 本报告 | `docs\evidence\library-coverage-triage5-2026-12-22.md` |
