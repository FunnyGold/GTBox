# GTBox 1.87.36 更新说明（新导入游戏兼容性第 16 轮 / Round 20，ponytail）

本版完成 Round 20：**修掉 selftest 偶发首跑失败**（glossary.json 被外部短暂锁住时备份读/恢复写有界重试，仅测试设施；三个全新隔离目录首跑1491/1491）；Godot原生桥M13实验完成64槽压力/安全矩阵并最小修两个边界bug（retired饱和引用泄漏、raw map重复键/额外=>/控制字节未拒绝，实测784捕获/765 applied/694热重载/10类畸形拒绝）；Arrival #14暗屏根因查明为本机玩家`Settings.json`0字节损坏（非H独有/非慢加载，移除后24.6s到标题）；Bastion TMP中文字体可行性见后。仍为本地版本，未push/Release/签名。

## 1. selftest 偶发首跑失败修复：glossary.json 备份读/恢复写有界重试（仅测试设施）
报告 `docs\evidence\selftest-glossary-lock-2026-12-22.md`；产品改动仅测试代码：新增 `SelfTest.GlossaryIoRetry.cs`，15个 `SelfTest*.cs` 中 glossary 备份 `ReadAllBytes` 与 finally 恢复 `WriteAllBytes` 改调重试助手，`SelfTest.cs` 注册1条新断言；生产运行逻辑零改动。
- **背景**：1.87.33/35 多次在全新隔离目录首次 selftest 遇 `TestGlossaryTools()` L12 `File.ReadAllBytes(AppPaths.GlossaryFile)` 抛 `System.IO.IOException ... glossary.json ... being used by another process`，整轮提前中止（Debug372/373、H398/399）；重开新目录即过。属外部AV/索引器/其它进程短暂持锁。
- **修复**：`ReadAllBytesRetry`/`WriteAllBytesRetry` 仅重试共享/锁冲突（`IOException` HResult低16位32/33），6次尝试×60ms（最坏约300ms），最后一次仍原样抛出；非共享类错误（缺失文件FileNotFoundException）0ms不重试；`shortcut:`注释。覆盖 GlossaryTools/AutoApply/GlossaryCandidates 及 Audit2、ControlCodes、GlossaryAdvanced/Fixes/Inspect/Replace/Tabs/Ux、PerfEdges、Progress、ThinkingHeal、WholePack 共15文件；保留backup null/`.bak`清理/finally结构。
- **验证**：持锁harness全部PASS——修复前直接读约12ms抛`IOException HResult=0x80070020`、直接写同样失败；约180ms独占锁释放后retry读184ms成功读到17B/写185ms成功；持续独占锁超预算读309ms/写305ms最终仍抛、失败写后原文未改；缺失文件`FileNotFoundException`0ms不重试。**三个全新隔离目录依次首跑Debug --selftest全部exit0：1491/1491全过**（原1490+新1；三轮新断言均PASS；日志`gtbox-compat-20261222\selftest-lock\run{1,2,3}\logs\`）。
- **边界**：仅加固glossary备份读/恢复写，其他测试文件I/O未泛化；外部持锁持续>约300ms仍抛出（不吞永久错误）；未在H1.87.36前验证（最终H见§6）。

## 2. Godot原生桥M13（experimental）：64槽压力/安全矩阵 + 两处边界bug最小修
报告 `docs\evidence\godot-native-bridge-m13-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m13\`；仅experimental，不改主产品/版本。
- **发现并修复①：retired槽满时桥引用泄漏**。原`kRetiredMax=1024`饱和后只计overflow、丢弃旧指针，桥初始引用永不归还→提取`release_pinned_one`；饱和时立即归还桥自己的旧缓存引用（引擎仍持有则安全保留，仅桥最后引用则free）；正常未饱和路径不变；`hook_stats`新增`retired_total/retired_overflow/map_snapshot_retries`。**诚实边界**：真实长跑`retired_total=282, overflow=0`，未达到1024饱和；该饱和分支仅代码/编译验证，未加测试后门。
- **发现并修复②：raw map接受重复键/额外`=>`/控制字节**。`injector.cpp encode_maps_utf8`现拒绝from/to含`=>`、控制字节、重复原始from键；启动与热更新共用。最终二进制真实注入已证实重复key、目标含额外`=>`被拒绝并保留旧表。
- **真实矩阵**：
  - **Justan全64条合成map**（35真实观察标签+29 filler）early长稳45s：捕获100/100、非空47事件全命中 **applied47/47**、35唯一目标索引0..34；drop0/bad0/write0；pinned alloc35/reuses12/release35/left_engine35；retired0；QPC均值11.106µs/max37.3µs；clean无残留。
  - **Mobhent全64条合成map长跑+多轮热更新**：持续 **248.61秒**，捕获784/784、**applied765/765**、drop0/bad0/write0；整表热更新 **attempts694/success694/errors0/generation1388**（远超16轮）；pinned alloc300/reuses465/release300/zero_freed282/left_engine18；retired_total282/overflow0/snapshot_retries0；clean零残留。长跑中测试host一次写map遇Windows `PermissionError`提前退出，人工写`stop.control`后injector正常clean并写出完整报告（测试host健壮性非桥崩溃）；未能通过更长轮达到1024饱和。
  - **Mobhent最终二进制真实10类畸形/超限热更新**，逐类errors+1、旧表持续running、旧译继续各+3 applied：坏UTF8、缺`=>`、目标额外`=>`、重复key、65条、from128B、to256B、空文件、仅注释、缺失文件；从8→38旧译持续生效；恢复有效新表自动成功后新译+3总applied41；attempts11/success1/errors10/generation2、drop0/bad0/clean。
  - **25项Python tests OK**；四桶verify全部exit0；本轮真机Justan/Mobhent；pone/GoingFlat仅verify未重跑。
- **最终哈希**：DLL `567D88B6…CCC3F` / Injector `6E58CCD4…C1D2`；64条地图 Mobhent `051C4C71…AAD5` / Justan `BDCC3FD0…0B5C`。
- **未验/风险**：retired饱和修复未真实触发overflow只有代码/编译证据；Mobhent长跑实际触达动态标签并非64槽全部调用；64槽仍受仅Label/长度127-255B/控件截断/词典覆盖限制，不能直接当产品正式支持。

## 3. Arrival #14 暗屏根因查明：本机玩家 Settings.json 0字节损坏（非H独有/非慢加载）
报告 `docs\evidence\arrival-triage-2026-12-22.md`，工具 `tools\compat-arrival\observe-arrival.ps1`、还原校验`tools\compat-arrival\evidence\restore-verification.txt`；完整证据外部`library5\evidence\arrival-triage-20261222\`。**只读诊断/临时隔离对照，未改产品/原件**。
- **根因**：`C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json`调查前已存在为**0字节**（mtime2026-12-15 05:18:13，SHA256空串哈希）。`Player.log`：`NullReferenceException at Naninovel.CameraManager.LoadServiceStateAsync`，栈`LoadSettingsAsync→Engine.InitializeAsync→RuntimeInitializer.InitializeAsync→Naninovel_Init.Start`；初始化任务中断后窗口保持暗屏，进程仍RespondingTrue、CPU缓升/WS平台属异常后空转，非加载慢。
- **受控实测（同副本同裸启参数-屏幕1264×711）**：原始坏配置35s复现 t18–30恒luma9.66/43色仅标题、CPU1.109→2.766s/WS131.3→157.8MB/IO Read18.36MB后停增，日志再次同NRE；**保留原GlobalSave.nson2103B、仅去掉0字节Settings**→游戏自动重建Settings1051B，**t=24.625s出现标题页 luma47.57→47.84、colors346→364**，t32.5起OCR含`Press or Click anywhere to Start`；全干净用户数据**t=24.422s出现标题页 luma46.26→46.40、colors241–272**，OCR含Language English/Arrival/Press or Click anywhere to Start/NTRMAN。成功启动t16 IO Read178MB/t24 222MB/WS≈296–299MB→正常约24s到标题，无需等3–5分钟或调显卡/窗口参数。仅到标题页，未点击Start/未验证主菜单/正文。
- **恢复**：调查前完整备份该样本LocalLow与注册表键，结束后原样还原并校验四原始文件路径/大小/mtime/SHA256一致、注册表导出哈希一致、自启进程退出。**当前真实LocalLow仍为原始坏状态(Settings0字节)**，直接重跑仍暗屏；重测前需备份后移走/改名让游戏重建合法Settings。
- **结论/建议**：非H独有P0，是用户侧已损坏存档/设置文件；未重跑H干净轮（修复Settings后建议t10/16/24/32确认）。未来产品可考虑启动前检测0字节/损坏的Naninovel Settings并备份/提示修复（本轮未做）。

## 4. Bastion TMP中文字体可行性：XUnity纯配置不支持、运行时系统字体POC真机失败（本轮无中文渲染方案，未改产品）
报告 `docs\evidence\bastion-tmp-font-2026-12-22.md`，证据 `new-unity-xunity\evidence\tmp-font\`，POC源码/构建 `tools\compat-new-unity-xunity\tmp-font-poc\{TmpCjkFontPoc.cs,GtboxTmpCjkPoc.csproj,build.ps1}`。仅tools/报告，不改产品/版本/原件/H数据/未联网/无残留；真实LocalLow原文件时间/大小未变。
- **盘点**：隔离bastion-r4 BepInEx5.4.23.2、XUnity.AutoTranslator5.6.1、TMP1.4.0；config `OverrideFont=Microsoft YaHei`(UGUI)，`OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=`空；游戏数据无CJK TMP FontAsset；系统有Noto Sans CJK全系列OTF（Regular16.5MB，OFL）及微软雅黑/SimHei/SimSun等。
- **XUnity IL只读证据**：`FontHelper.GetTextMeshProFont(String)`只支持游戏根目录内AssetBundle或Resources资产名，无`CreateFontAsset`/OS字体/`fallbackFontAssets`引用→**纯配置不支持字体名/动态创建**。隔离副本纯配置实测（两TMP键=Microsoft YaHei，无POC）：BepInEx日志`Attempting to load TextMesh Pro font from internal Resources API`→`Could not find the TextMeshPro font asset: Microsoft YaHei`→`Could not load fallback font for TextMesh Pro: Microsoft YaHei`；OCR警告标题`〖GT译〗Attention!`（原已可替换）、正文仍英文、主菜单可读(UGUI)，无改善；该次点击时序偏早未进New Game，不把配置算成功。
- **最小POC**：C#插件netstandard2.1编译成功7680B（0错0警；dotnet csproj4.15s正常，早先in-box csc因Unity DLL netstandard2.1失败）；DLL装隔离副本`bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc\`，**真机全流程跑到New Game剧情**：BepInEx日志`Loading [GTBox TMP CJK Font POC 0.1.0]`，插件`OS dynamic Font created: Noto Sans CJK SC`；随后Player.log `Unable to load font face for [Noto Sans CJK SC]. Make sure "Include Font Data" is enabled in the Font Import Settings.`；插件`TMP_FontAsset.CreateFontAsset returned null`→未注册fallback、字体未变。OCR t=40/48/56/64剧情仍tofu `DßT 囗 ÜBen: 囗 … O WeII, there it nGTCESki`，与task-110基线本质一致，无改善；主菜单/警告标题OCR与无POC相同。
- **原因/边界**：TMP1.4.0有`TMP_FontAsset.CreateFontAsset(Font)`/fallback/ForceMeshUpdate API，但`CreateFontAsset(Font)` IL开头调用`FontEngine.LoadFontFace(Font,90)`；`Font.CreateDynamicFontFromOSFont`产生的OS动态Font不走嵌入数据（要求Include Font Data）→加载返回false→null。**结论：API具备但按系统字体运行时创建TMP dynamic FontAsset这条路在本机TMP1.4.0失败；纯配置无效；本轮没有成功中文渲染方案**，不记“POC可修”。后续：优先提供Unity2021.3/TMP1.4.0匹配的合法CJK TMP FontAsset bundle（OFL Noto等）用现有`--tmp-font`；或更深POC用`FontEngine.LoadFontFace(String path/Byte[],Int32)`+反射构造TMP资产/Harmony替换（未做未验，不保证）。
- **事实澄清**：警告正文一直是英文未进入翻译替换（非tofu；task-110）；tofu在New Game剧情TMP；字体POC也不自动翻正文。

## 5. 最终交付记录（2026-12-22 22:24）
- 代码提交 `19e874ff6c431bd787db58e9a7a2c609a7923d6a`（1.87.36，干净树构建；docs收尾提交后续补记）。产品源码改动仅测试设施：新增`SelfTest.GlossaryIoRetry.cs`+15个SelfTest文件调用+SelfTest.cs1断言；experimental M13/Bastion TMP POC均不在主产品；主产品运行逻辑零改动。
- Debug 1.87.36+源码构建0错误；仓库根+全新隔离数据 **首次selftest 1491/1491 PASS exit0**（round40-selftest-debug/logs selftest-20261222-220820.log；glossary短锁重试修复后不再需重试整轮）。
- H 安装版（Setup来自干净19e874ff）GUI/CLI **1.87.36+19e874ff6c431bd787db58e9a7a2c609a7923d6a**；**H selftest 首次 1490/1490 PASS、exit0**（`h18736-selftest\logs\selftest-20261222-222049.log`；1.87.33/35 H首跑glossary.json锁异常未再复现，H比Debug少1项为既有差异）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round40-uia-smoke-H18736一次通过）。
- 产物：GTBox-1.87.36-Setup.exe **95,768,800B（91.3MB）**；zip **104,958,542B（100MB）**；保持排除docs/evidence瘦身。两处dist保留 **1.87.35/1.87.36**；dev/main+主仓库clean。**1.87.19–1.87.36均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机：selftest锁重试harness持锁+3新目录首跑+Debug/H集成首跑；Godot M13实验真实Justan/Mobhent 64条map长跑/694热更新/10类畸形（实验DLL/injector重编）；Arrival调查裸启坏Settings复现+移除坏Settings后24.6s标题对照并还原LocalLow/注册表校验；Bastion TMP隔离纯配置+POC真机到New Game剧情仍tofu。最终H1.87.36仅H selftest首跑/UIA冒烟+版本确认，未重跑游戏真机；无活动GTBox/Game/注入器窗口。
