# GTBox Godot Native Bridge POC M14（实验，不接入默认构建）

本目录只存放 clean-room 自研的可验证原型，不复制任何商业或 GPL 组件。**实验代码，未接入主产品/默认构建/发布流程。**

> **M14真实项目覆盖/接入结论（只读评估，未改代码）**：外部compat四个真实Godot测试项目（译文均带`【中】汉化测试文本：`合成测试前缀，非真人译文/H数据）在64槽下observed匹配：Mobhent1/22唯一(1/103事件0.97%)、Justan14/35(14/47事件29.8%)、GoingFlat7/9(77.8%，离线)、pone0/44。**64槽不是当前瓶颈**：Mobhent多数UI/动态标签根本不在项目Original，免责声明在项目但Excluded空译/过长；Justan项目只覆盖部分changelog不含主菜单；GoingFlat剩2条是大小写不同/Excluded空译换行。真实run_project最终二进制：Mobhent真实项目成功map1/applied1/clean；Justan真实项目成功map14/applied14(14唯一changelog)/clean；GoingFlat真实项目生成map7但live遇瞬时suspended超时fail-closed exit1（未冒充成功、无新OCR）。产品接入需默认关闭opt-in、两阶段baseline→map→二次注入、外部run-copy/临时会话/profile、失败回退原i18n；当前**仍experimental不应默认发布**。详见`docs/evidence/godot-native-bridge-m14-2026-12-22.md`与`tools/compat-godot-native/evidence/m14/`。

## M6–M8 最小宿主控制器（产品化接线原型，M8健壮性收紧）

> 本轮已先加载并遵循 `ponytail`：最小完整改动、复用现有 injector/DLL/verify_bucket、不写无关抽象；控制器中已知限制以 `shortcut:` 注释。只做实验目录，不改主产品 csproj/启动流程。

- `controller.py`：标准库 Python（Windows）最小 API/CLI。不重复实现注入或哈希表，只组合已有产物：
  - `GodotBridgeController(game_exe, map_file=None, state_dir=None, game_args="", observe_ms=3_600_000, ready_timeout_s=20.0)`
  - `start() -> health`：先跑现有 `verify_bucket.py`，未知哈希/入口字节直接 `BridgeError` 且不启动；创建 injector 子进程 `--suspended-inject --graceful-unload --control-file <state_dir/stop.control>`；等 `receipt.jsonl` 的 `hooks_installed.bucket` 匹配预期后返回。
  - **M9注入模式**：默认/已验pone4.6、Mobhent4.7.2、GoingFlat4.4.1仍用`--suspended-inject`；新第四桶`godot_4_7_0_justan_x64`自动改用现有`--early-inject`（进程运行后立即LoadLibrary）。原因：JustanNPC在CREATE_SUSPENDED时远程LoadLibraryW线程等待超时`STILL_ACTIVE(259)`，挂起注入不适用；同一最终DLL在early运行注入下成功。Controller API无新增必填参数，自动按已校验桶选择，其他桶行为未改。
  - `health() -> dict`：不阻塞快照 `{state, bucket, pid, hooks_installed, skipped_reason, injector_exit_code, target_alive, report_ready, state_dir}`；`state` 为 `running/degraded/stopped_clean/failed/not_started`。只读 receipt/report，必要时用 Win32 `OpenProcess` 查目标存活。`target_alive` 语义：运行中为真实存活；injector无报告异常退出时仍探测真实目标（M8修复：强杀injector后应显示`true`而非`null`）；干净停止有报告或未start为`null`。
  - **状态语义**：`not_started`未start；`running` injector/目标均活且hooks已装；`degraded` hooks skipped或目标观察期提前死亡但injector仍活；`stopped_clean`报告确认卸载且进程存活后测试器清理；`failed`注入器异常退出/报告不健康/目标早退导致无法安全卸载。
  - `stop(timeout_s=20.0) -> report`：幂等；写控制文件请求injector提前结束观察并走原安全卸载。成功仅当injector退出0且`module_unloaded/alive_after_unload/unload_worker_clean`均真，否则`BridgeError`可带`.report`。超时抛`BridgeError("safe stop timed out ... injector ... left intact")`，**不杀injector、不谎报已停**，调用方可随后重试`stop`（M8真实测超时→重试成功→重复stop返回同一报告）。`stop()`在未start抛`BridgeError("not started")`。目标在观察期被外部关闭时`stop`会以`BridgeError`报告`alive_after_observe/alive_after_unload/module_unloaded=false`（injector退出10，无法对已死目标安全卸载），不会崩溃或假装clean。
  - `run(duration_s) -> report` 与 `with` 上下文快捷用法。
  - **单次会话/重启**：一个`GodotBridgeController`实例只能`start()`一次；`start→stop`后再次`start`抛`BridgeError("controller already started")`。重启/连跑请创建新实例并使用**新的空state_dir**；复用含旧receipt等文件目录在构造时抛`BridgeError("state_dir already contains ...")`。默认自动临时目录每实例唯一。
  - CLI：`python controller.py --game <隔离game.exe> --map-file <utf8.map> --state-dir <freshdir> --game-args "--windowed --resolution 1024x576" --run-ms 9000`。输出 state_dir/report 路径/摘要；成功0、`BridgeError`/参数/启动拒绝1（argparse缺必填参数通常2）；不返回其他业务码。
  - **自检**：`python -m unittest -v test_controller`（**9 tests**：原4项+stop未start拒绝、stop超时后重试/幂等重复stop、强杀injector无报告时health暴露目标存活、单次会话+新实例独立目录、目标早退health degraded；FakePopen不启动真实游戏）。真实M6/M7/M8证据见`tools/compat-godot-native/evidence/m6,m7,m8`。
  - **M7 真实回归（controller.py/二进制未改动）**：同一最终 controller 依次跑通三个精确桶——pone4.6（M6：181捕获/1应用）、Mobhent4.7.2（`m4-472-clock-zh.map`，run16s：78捕获/34应用：`08:00 上午`23次+`9月1日 星期一 上午`11次，stop clean）、GoingFlat4.4.1（`m5-441-onboard-zh.map`，run20s：32捕获/1应用 `[GTBOX-441] 你是否已年满18周岁？`，stop clean）。两轮M7均 `hooks_installed=true,target_alive=true`→写stop.control→exit0→`module_unloaded/alive_after_unload/unload_worker_clean=true`。证据 `tools/compat-godot-native/evidence/m7`；报告 `docs/evidence/godot-native-bridge-m7-2026-12-22.md`。
  - **局限/shortcut**：仅Windows；只包装固定三桶；控制文件50ms轮询而非内核事件；控制器若被强杀不会代替 injector安全卸载；无服务守护/HTTP/RPC/真实Provider；仍未解决产品级主线程安装与签名。未来GTBox接入建议由宿主管理会话对象与状态目录，仅显式实验开关启用，非默认路径。
  - **M8强杀/异常边界**：仅强杀controller Python进程时，injector与目标继续、DLL仍加载、无报告；可手动写`state_dir/stop.control`让存活injector安全卸载（实测恢复成功）。仅强杀injector时，目标与已加载DLL残留、无报告，控制器`health`显示`state=failed,target_alive=true`；无法自动远程卸载，需由宿主终止/重启该目标。产品化需父进程死亡检测/JobObject或把停止权交给可信服务。
  - **M8热重载校验**：监视的`--map-file`变为坏格式/空或纯注释/缺失时，injector计数`map_reload_errors`并保留上一有效映射表继续运行；文件恢复为有效非空后自动重新加载。启动时仍允许空映射文件表示不翻译（只热重载强制非空），无新Provider/网络。

## M10 真实GTBox项目 → Godot map（实验工具与最小接线设计；含 M10b P1修复）

> M10已重新加载并遵循`ponytail`：只新增一个标准库Python工具+自检，不改DLL/injector/controller/主产品；没有把完整项目JSON或外部游戏二进制复制进仓库。**M10b P1修复**（再次加载遵循`ponytail`，仅改工具/测试）：`Excluded=True`或`Failed=True`的条目即使`Translated`非空（旧译文残留）也在语义筛选处直接跳过并分别计`skipped_reason_counts.excluded/failed`，不再进入分组合键、不会让禁用旧译文进map，也不会和同键正常译文冲突而误删正常译文。同时置两flag时两flag总计数都+1、skip原因按`excluded`优先；`excluded_segments/failed_segments`仍是各flag总数。

- **[project_to_map.py](E:/Downloads/DeepSeek/GTBox/experimental/godot_bridge/project_to_map.py)**：读取真实`*.project.json`（只读，schema来自`src/GTBox.Core/Models.cs`：`Segments[].Original/Translated/Excluded/Failed/File/Locator`），输出UTF-8无BOM、LF、`原文=>译文`每行一条的map；可选`--capture baseline.jsonl`按真实基线`text_captured`原文频次排序，只输出项目中真实观察到的键。**M12起上限64条，由`src/shm_ring.h`的`GTBOX_MAP_MAX`单一真值解析，不再散落硬编码8**；历史M10/M11为8条。默认无capture时按项目顺序取前N条，仅作确定性fallback；实测M10对Mobhent旧cap前8条applied=0，不推荐产品直接使用。
  - CLI：`python project_to_map.py --project <id>.project.json --out <file.map> [--capture <baseline capture.jsonl>] [--report <stats.json>]`；成功0、输入/IO错误2；报告只含统计/选中条目，不含完整项目。输出先写`.tmp`再`os.replace`原子发布，避免运行中热重载读到半文件。
  - **规范化与有效条目筛选**：键采用与`GTBox.Core.Runtime.RuntimeDictionary.Normalize`一致的NFKC+Unicode空白折叠为单空格+trim；先跳过`Excluded=True`/`Failed=True`（无论旧译文是否非空），再跳过原文/译文空白或去边后相等；相同规范化键同译文去重保留首次并计duplicate；同键不同译文**整键排除**（fail-closed，真实样本0冲突，自检覆盖）。译文本身保留原字符（不NFKC改写）。
  - **原生wire约束（与GTBox规范化差异边界）**：只输出规范化键与原始`Original`逐字节相同的条目（真实样本180条规范化后才命中的条目被跳过，因为native桥目前精确比较raw `Label::set_text`，不规范化输入，不虚报命中）。再拒绝UTF-8原文>127B/译文>255B（真实from_too_long476条、无to_too_long）、控制字符/换行、原文或译文含`=>`、原文以`#`开头、译文首尾ASCII空格/tab（injector trim会改义，真实543条）。富文本`[b]…`原样保留不解析/不剥离（真实项目78条含方括号原文只作为普通Label文本）。无法在不改文字前提下转义换行，故跳过并计数，不使用`\n`替换冒充原文。
  - **精确空白/多行转义 map marker（Round323/324/326；1.89.12/1.89.13）**：C# `GodotNativeMap` 在 `--preserve-raw-keys` 选中 key 首尾含 ASCII 空格/tab 时输出首行 `# gtbox-map-exact=1`（stats `exact_whitespace_marker=true`）；injector 与 `GodotNativeSession.StartupMapFileProblem` 识别后不 trim from/to（`Start` 与 `Start ` 可共存）。1.89.13 起新增 `--escape-line-breaks`：允许 CR/LF（其他控制符、`=>`、超长限制仍拒），选中条目含 CR/LF 时输出 `# gtbox-map-exact=2`（同时精确空白）并对同文件字段转义 `\\\\`/`\\n`/`\\r`，injector/C# 预检解码后校验；多行 raw 键需同时 `--preserve-raw-keys`。无 CR/LF 时 map 与旧版逐字节一致；>127B 仍未解决。
  - **容量**：M12起共享内存表 `GTBOX_MAP_MAX=64`（历史M10/M11为8）；真实项目即使通过wire过滤仍有6890个唯一可用键，整项目仍不能直接装载；`--capture`只选实际观察到项目键，未观察到不凑数；>64个命中按捕获频次取前64并在统计键`omitted_due_to_bridge_cap`报告截断（M12重命名，旧`omitted_due_to_8_entry_bridge_cap`为M10/M10b/M11历史证据字段）。自检`python -m unittest -v test_project_to_map` **6 tests**：规范化/换行/控制字符/长度/`=>`/`#`/边缘空白/重复/冲突/富文本、**64满/65超限/70捕获排序/127与255恰好边界**、capture排序、CLI无BOM原子写/错误返回、Excluded/Failed非空旧译排除/同键正常保留/空译计数。
- **真实M10验证（Mobhent4.7.2，真实GTBox项目`7449be18…project.json`，测试译文带`【中】汉化测试文本：`前缀）**：8849项目条目→8693语义有效→wire候选6890唯一键→observed-ranked map **1条** `SYSTEM=>【中】汉化测试文本：SYSTEM`（45B UTF-8无BOM LF，SHA-256 `1A8648…075BC`）。真实controller运行：126捕获/103非空/22唯一→**applied1/1**（SYSTEM）、drop0/bad0/clean；真实UI点击Continue/tap/Skip后PrintWindow+RapidOCR：基线底栏`SYSTEM`0.85→映射同位置`【中】汉化测试.`0.85（4×裁剪读`【中】汉化测试`0.81，长译文被Label宽度截断）。默认first8真实运行58捕获/39非空/applied0，证明不能盲装整项目前8。
- **最小产品接线建议（本轮不写产品代码）**：
  1. 默认关闭的显式实验开关；仅`EngineId=godot`且`verify_bucket`识别四精确桶之一（Justan需相邻pck原样副本）时尝试，不支持的哈希/版本直接回退普通GTBox/不启动native桥，不改exe/pck。
  2. 由GTBox宿主用隔离run-copy启动（不启动原件）；第一阶段controller无映射观察基线并正常stop；第二阶段`project_to_map.py --project --capture 基线 --out 本次会话map --report stats`，再由新controller实例启动映射（Justan自动early，其余suspended）；游戏退出/用户关闭时`stop()`，不默认开启/不绕过用户同意。
  3. 回退与异常：无有效map/0条命中可继续无映射观测或直接回退旧路径，不把空表当失败DLL；BridgeError/health failed/degraded如实上报，超时可重试，目标早退/强杀injector按M8报告需终止/重建目标，绝不伪造clean；不联网、不自动上传项目/截图/捕获。
  4. 长期需扩共享表容量/增加native规范化或Gettext资源路径才能覆盖更多条目；当前只支持Label::set_text单行精确文本，RichText/Font/非Label标题未覆盖，OCR/捕获文字可能被控件宽度截断，不能承诺全项目翻译率。

## M11 单命令两阶段编排 `run_project.py`

> 已重新加载并遵循`ponytail`：仅新增一个标准库Python编排脚本+自检，复用`GodotBridgeController`与`project_to_map.generate`；不改DLL/injector/controller/主产品/版本，不加服务/UI自动化框架。

- `python experimental\godot_bridge\run_project.py --project <id>.project.json --game <隔离game.exe> --output-dir <fresh-dir> [--baseline <已有真实capture.jsonl>] [--observe-seconds 12] [--game-args "--windowed --resolution 1024x576"]`
  - 输入/坏项目预检：创建fresh输出目录前拒绝非空/文件；只读项目先用`project_to_map.generate`验证schema/JSON并计算eligible；坏JSON/schema→exit2；项目仅Excluded/Failed/无wire候选→exit3 `no_eligible_entries`，**不启动任何controller/游戏**。
  - **阶段1无映射基线**：新controller实例+新`output_dir/baseline`状态目录启动（controller自行verify四桶/选择Justan early或其它suspended），有限`--observe-seconds`（默认12）后调用`stop()`安全卸载；捕获路径`baseline/capture.jsonl`。可传`--baseline`复用已有真实基线，跳过阶段1且**不会启动基线游戏**。基线`BridgeError`/不安全停止→exit1 `baseline_failed`，不生成/不启动阶段2；异常时即使controller.start已抛错也再次请求`stop()`清理仍存活的自有子进程（M11首次真实基线超时暴露的清理空档已补，单测覆盖）。
  - **阶段2生成map**：调`project_to_map.generate(project, baseline_capture)`（已修Excluded/Failed），原子写`generated.map`与`map-report.json`。若`map_entries<1`→exit3 `no_observed_matches`，**不创建/启动live controller**，不冒充成功。
  - **阶段3新实例应用**：仅map≥1才创建新controller实例+新空`output_dir/live`目录+`map_file=generated.map`启动，观察同样秒数后stop。汇总`summary.json`含project_info/baseline/map/live/totals/errors/status/exit_code/ok；live报告/捕获保存在`live/`。
- **退出码明确**：`0=ok`（map≥1、live干净停止且applied>0且produced==consumed）；`1=runtime_failed`（baseline/live BridgeError、计数不一致等，`ok=false`）；`2=input_error`（参数/坏项目/缺文件/非空输出目录）；`3=no_map`（`no_eligible_entries`或`no_observed_matches`，live未启动）；`4=no_applied`（live已clean但applied==0，不算成功）。CLI最后一行打印紧凑JSON摘要，退出码同流程。
- **边界/shortcut**：阶段1仅时间观察窗，不自动驱动游戏菜单/点击；需要更丰富基线可外部驱动isolated窗口（或复用M10已有真实基线）。Orchestrator不杀用户其它进程；只管理自己启动的controller子进程，按M8风险若injector自身被强杀仍可能目标残留需宿主终止/重建。输出目录必须fresh且不覆盖旧证据；每次运行真实创建/清理自己的目标/injector。未接产品/真实Provider/网络；工具/映射边界同M10/M10b（容量8、只Label raw精确、长译文控件宽度可能截断）。
- **自检**：`python -m unittest -v test_run_project`（9 tests：两阶段成功且实例/目录/映射/摘要正确、坏JSON/schema不启动、Excluded/Failed-only不启动、0命中停止基线且不启动live、复用baseline仅启live、baseline/live start/stop BridgeError不冒充成功、start失败仍清理存活子进程、live Applied0=exit4、非空输出目录不覆盖及非法秒数/缺文件）；全套`test_run_project+test_project_to_map+test_controller`=**24 tests OK**。
- **M11真实Mobhent验证**：真实只读Mobhent项目8849条→eligible6890→自动phase1基线捕获39非空事件/18唯一→生成observed map仍1条`SYSTEM=>【中】汉化测试文本：SYSTEM`45B/SHA `1A8648…075BC`→新实例live捕获64/64、applied1/1、drop0、clean，exit0（pid15316基线/pid22768 live）。另一路复用M10真实UI基线并新实例live+外部Continue/tap/Skip：捕获90/90、applied1（完整中文回执）、drop0、clean；新M11 PrintWindow截图RapidOCR底栏同位置`【中】汉化测试..`0.77、4×裁剪`【中】汉化测试`0.838（长译文被控件宽度截断）；基线M10同位置SYSTEM0.85。首次自动尝试遇到一次瞬时suspended远程LoadLibrary超时（remote exit259/module_loaded=false），工具如实exit1 `baseline_failed`未启动live/未冒充成功；随后重试自动两阶段成功；该失败也促成上述异常清理加固（真实失败原报告归档）。详见`docs/evidence/godot-native-bridge-m11-2026-12-22.md`。

## M12 map容量8→64（共享头布局version3）

> 已重新加载并遵循`ponytail`：改少量真实边界/静态缓冲并同步单一真值与测试，不改主产品/不扩协议框架。

- `src/shm_ring.h`：**`GTBOX_SHM_VERSION=3`**（旧version2/8槽/4KiB配对fail-closed，不混用）；`GTBOX_SHM_HEADER_SIZE=32768`；**`GTBOX_MAP_MAX=64`**；`GtMapping`仍400B（from128+to256+16头部），表64×400=25,600B；`GtRingHeader`固定104+table25,600+reserved7,064=32,768B；ring slots1024×576=589,824B从header之后开始，总计32768+589824=622,592B <1MiB总映射，余425,984B。新增`static_assert(header+slots<=SHM_SIZE)`与原有sizeof/mapping断言编译通过。magic仍`GTB3`，version3防旧新混用。
- `src/bridge.cpp`：`g_pinned_data/g_pinned_hash`本已按`GTBOX_MAP_MAX`参数化，自动64槽；`kRetiredMax=GTBOX_MAP_MAX*16=1024`（原64在64槽多次整表热替换可能溢出；1024为有界16次整表替换指针BSS8KiB，仍有限，超限计原overflow且不错误free）；`maps_copy[GTBOX_MAP_MAX]`去掉无效`{}`零初始化，仅snapshot复制`count`条且循环只用前count条；最坏栈上25.6KiB（仅数组调整，实测20/35槽正常；Windows线程默认栈通常1MiB仍为实验风险边界）。pinned引用/retired归还逻辑/热重载seqlock算法未改。
- `src/injector.cpp`：两处map文件/CLI限制已用`GTBOX_MAP_MAX`宏，无需写死改；`memset(g_ring->maps,sizeof)`自动新表；report `shm_layout_version=3`；热重载同20条已验证。
- `project_to_map.py`：`MAX_MAP_ENTRIES/MAX_FROM_BYTES/MAX_TO_BYTES`从`src/shm_ring.h`正则解析单一真值（64/127/255），统计`omitted_due_to_bridge_cap`；run_project/controller读取统计不硬编码容量，未改controller/run_project代码。
- **验证摘要**：25项Python测试OK；四桶verify exit0；真实injector加载65条map文件**exit64、无report/capture、不启动游戏**；真实Mobhent+20条合成映射（来自真实观察标签，另2条原文>127B按规则跳过）`run_project`新实例：83捕获/非空61/唯一21，**applied58/58、distinct18目标、map_index0..17**，drop0/bad0/write0，pinned allocations18/reuses40/release_decremented18/zero_freed2/left_to_engine16，clean；新截图OCR识别 `[M12]` **聊天/画廊/动态/章节/存档/社区/商城/系统/游戏/关系** + 时钟`上午`、`4G`等10+中文标签。真实Justan+35条合成map（early）：100捕获/47非空全部命中**applied47/47、35唯一键全中、map_index0..34**，drop0/bad0、pinned alloc35/reuses12/release35/left_engine35、QPC均值10.106µs/最大48.3µs、clean；OCR主菜单 **`[M12] 开始/读取/画廊/设置/退出`五项中文**。真实Mobhent20条热重载：旧译11事件→改20条新译→新译10事件、generation2/attempts1/success1/errors0、index0..17、alloc18/release18/clean。详见`docs/evidence/godot-native-bridge-m12-2026-12-22.md`。
- **边界**：容量64仍不是全项目；from≤127B/to≤255B长度限制、raw精确/规范化差异、仅Label、长译文控件截断仍存在；64槽满载真实游戏未逐槽全部命中，合成map64/65与70排序测试覆盖边界；全64槽热替换多代未压测（1024 retired上限）。真实Mobhent全程性能均值31.73µs/最大160.8µs（20条map；仍为远低于毫秒级实验值，非产品SLA）。Justan一次run_project默认ready_timeout20s在慢启动30s时fail-closed `live_failed`（未冒充成功），重试直接controller ready_timeout60s成功；未改controller默认超时。

## M13 64槽稳定性/热更新/安全矩阵（发现并修复retired饱和泄漏）

> 已重新加载并遵循`ponytail`：优先真实矩阵找bug；仅最小修2处并加诊断计数，不加产品抽象/服务。

- **bridge.cpp修复**：原`kRetiredMax=1024`饱和（第1025个旧缓冲驱逐）只计overflow并丢弃旧指针，桥自己的初始引用永不归还→进程存活期间内存泄漏。最小重构`release_pinned_one()`供正常卸载与饱和路径共用：当retired槽满时**立即递减桥持有的旧缓冲引用**（引擎仍持有则before>1安全保留，仅桥最后引用则free），不再丢失。`hook_stats`新增诊断`retired_total`（累计入retire路径旧缓冲）、`retired_overflow`（已饱和条目数，同时立即归还数）、`map_snapshot_retries`；原alloc/reuse/release计数继续。正常路径不溢出时行为与M12一致。
- **injector.cpp修复**：raw hand-written map热更新此前接受重复key（隐式first-wins）、目标含第二个`=>`或控制字节。`encode_maps_utf8`（启动+热更新共用）现拒绝：from/to含`=>`、含<0x20/0x7f控制字节、重复原始from键；原长度/总数/空/坏UTF8校验保留。真实的project_to_map生成物不受影响。
- **真实矩阵摘要**：
  - Justan全64条合成map（35真实观察标签+29 filler）early长稳45s：捕获100/100、非空47全部**applied47/47**、35个唯一目标、map_index0..34、drop0/bad0/write0；pinned alloc35/reuses12/release35/left_engine35；QPC均值11.106µs/最大37.3µs；retired0/overflow0；clean存活无残留（最终前一构建，bridge源码与最终相同）。
  - Mobhent全64条合成map（20真实观察+filler）高频热更新长跑：**248.61秒、784捕获、765/765 applied、694/694 次整表热更新成功(errors0,generation1388)、drop0/bad0/write0、clean**；`pinned_allocations300,pinned_reuses465,release_decremented300,zero_freed282,left_engine18,retired_total282,retired_overflow0,map_snapshot_retries0`。**24+轮>16验证通过**；282未达到1024边界，真实饱和未触发。长跑第600次写临时文件时测试host遇一次Windows `PermissionError`退出，未自动stop；人工写`stop.control`后injector正常clean/报告完整（无残留）。这属于测试脚本写文件健壮性问题，非桥崩溃；重试加固未及跑满，饱和修复仅经代码审查/编译，未实证触发overflow。
  - Mobhent真实**10类畸形热更新**（最终二进制）：坏UTF8/缺=>/目标含额外`=>`/重复key/65条超限/from128B/to256B/空文件/仅注释/缺失文件——每类`map_reload_errors`各+1、共10次拒绝，health持续running，每类后旧译继续各+3 applied（8→38），无崩溃/新译误生效；最后写回有效新表自动恢复（attempts11/success1/errors10/generation2），新译+3生效、总计41applied、drop0/bad0、pinned alloc5/reuses36/release5/zero2/left3/retired2、clean。重复key与额外`=>`拒绝由M13 injector修复后实证。
  - 25项Python测试仍OK；四桶verify exit0；最终二进制`gtbox_godot_bridge.dll` `567D88B6…CC3F`、injector `6E58CCD4…C1D2`（修后重建；长跑数值来自前一构建，bridge源码相同；畸形矩阵用最终构建）。
- **未达边界**：真实长跑retired_total282远小于1024，未实证overflow路径；未达到1024因而不能声称实际饱和后free计数已实测，只完成代码修复/编译/逻辑审查。`retired_total`≤applied事件且受映射槽更新频率限制（长跑约1.1/s），要自然饱和需更久（按此速率约15分钟）或专门注入压力接口（本轮不加测试后门）。报告详`docs/evidence/godot-native-bridge-m13-2026-12-22.md`。

- `src/shm_ring.h`：自有共享内存布局（magic `GTB3`，1024×576B 有界无锁环，**M12 header32768B/64条UTF-8映射配置/version3**，总映射1MiB），注入器与 DLL 共用，`static_assert` 锁布局。
- `src/bridge.cpp`：x64 DLL。`DllMain` 只创建工作线程；生命周期/环境/模块/`hook_stats` 仍写 receipt JSONL，**文本事件不再写文件**。注入器提供自有共享内存 `GTBOX_GODOT_SHM` 时按 **exe名 + 运行时映像大小** 分桶（未知组合 fail-closed）：
  - **Godot 4.6.0 x64 / `pone.exe`（映像 105,877,504 B）** 安装以下 4 个入口（与 M3 相同）：
  - `RichTextLabel::add_text` RVA `0x17c1070`（搬迁 19 B）
  - `RichTextLabel::append_text` RVA `0x17d88d0`（搬迁 19 B）
  - `RichTextLabel::set_text` RVA `0x17e1ed0`（搬迁 14 B）
  - `Label::set_text` RVA `0x170be30`（搬迁 19 B）
- **Godot 4.7.2.stable.official x64 / `Mobhent.exe`（映像 110,854,144 B，SHA-256 6908C8C7…8CE5）** 安装 `Label::set_text` RVA `0x18911d0`（搬迁14 B），已验证真实72~315次捕获和可见中文回填。**Round310/311**：通过类绑定 LEA + `.pdata` 函数起点校验定位并新增 `RichTextLabel::add_text` RVA `0x1969900`（stolen19）、`append_text` `0x196a550`（19）、`set_text` `0x1974550`（16，4.7.x ABI 变化）；H1.89.8 动态注入 hooks_installed 含三 rich_* RVA、无 skipped、卸载三字段 true；30s 基线中 RT47 三方法调用计数均为 0。**Round312** 在 Justan 4.7.0 序章真实 UI 触发 RT set_text153/append_text69/add_text54（非空149）并回填 `add_text` 1条（【中】好冷！）；**Round313** Mobhent 7轮真实UI到达手机CHAT/Notes仍RT0，静态94处RichTextLabel全为引擎内建（样本不使用RichTextLabel，钩子安全休眠）。
  - **Godot 4.4.1.stable.official x64 / `GoingFlat.exe`（映像 98,934,784 B，SHA-256 6E1B3B97…A23A）** 安装 Label `set_text` RVA `0x1621f90`（搬迁17B，`text` 偏移 `this+0x968`）及 RichTextLabel `add_text` `0x16b6a60`、`append_text` `0x16c53d0`、`set_text` `0x16cd600`（静态定位并安装；真实样本启动阶段命中 Label32次、RichText三钩子0次）。**4.4.1 String/CowData 为旧布局**（ref@ptr-16,size@ptr-8,data@ptr），DLL 按版本选择 `g_string_abi`；不可用4.6/4.7的 size@ptr-16，否则只会按引用计数截出短前缀。
  - **M9第四桶 Godot 4.7.stable.official x64 / `JustanNPC_0.2.exe`（文件109,387,776 B，映像110,964,736 B，SHA-256 `5AD34BCF…D723`，旁边`JustanNPC_0.2.pck` SHA-256 `37247EB0…C1C3`）**：clean-room独立定位 `Label::_bind_methods` RVA `0x18880a0`；成员指针lea`0x1888457`→**`Label::set_text` RVA `0x188d1c0`**，查字符串RVA`0x5340b22`，`this+0x860`为text字段；入口前14B `41 57 41 56 57 56 53 48 83 ec 40 48 89 cb`，现代CowData ABI（`string_abi=0`），函数区间`0x188d1c0..0x188d3fb` size0x23b。该地址不是4.7.2 Mobhent的`0x18911d0`，仅字节/结构类似，已独立验证。仅安装Label（第10槽）；未安装其RichText/Font。真实100/100捕获、47非空/35唯一；5条主菜单映射applied7次、真实窗口OCR识别五个中文菜单，详见M9报告。
- 四个替换入口使用自研最短 14 字节绝对跳转 `FF 25 00 00 00 00 <addr64>` + NOP；目标入口前若干条无 RIP 相对寻址的序言搬到独立 RWX 跳板，末尾 `FF 25` 绝对跳回原函数。没有引入 MinHook/Detours/Textractor 等第三方代码。
- **M3 捕获**：游戏线程在 `capture_prepare` 中只做 `VirtualQuery` 校验/UTF-32→UTF-8、CAS 占槽、memcpy、发布 seq、原子计数；无文件 I/O、无等待消费者。消费由注入器独立 `std::thread` 完成并写 JSONL。
- **M4 回填（默认关闭，缓存/释放优化）**：仅当注入器 `--map` 或 `--map-file` 预装映射且原文 UTF-8 完全匹配时，构造独立 Godot `String`（`CowData<char32_t>`：32B头 refcount=1/capacity/size含NUL，后接UTF-32数据），把栈上指向它的临时 String 指针作为 `rdx` 传给原跳板；原参数对象不改，未命中原样转发。
  - **每个映射槽只分配1个缓冲区并复用**（M4 压力：315 次调用/271次应用，`pinned_allocations=2, pinned_reuses=269`），修复 M3 每次命中都 pinned 泄漏。
  - 卸载停止世界阶段（其他线程挂起、入口已恢复）**归还本桥持有的那份初始引用**：原子减 `CowData` refcount；若减后仍>0（Label仍持有）由引擎最后引用释放，若减到0由本桥 `free(base)`。实测 Mobhent 两缓冲区 `release_decremented=2,left_to_engine=2,zero_freed=0`；pone回归 `1/1/0`。**未调用引擎内部 String 构造/析构符号**（二进制无导出符号；手动布局仍属 POC 风险边界），未做>315次长稳/多文本并发。
- **M4 本地映射文件**：`--map-file <utf8.txt>` 每行 `原文=>译文`，`#`注释，BOM支持，最多`GTBOX_MAP_MAX`条（M12起64，历史8）；注入器读入后写入自有共享内存配置表。M4仅启动加载，M5已升级运行中热重载（见下）；仍无真实 Provider/网络。
- **M5 运行中热重载**：共享头升级 version2，映射表加偶数稳定/奇数写入中的 `map_generation` seqlock；注入器消费者线程每约100ms检查被监视 `--map-file` 的 size+LastWriteTime，变化即重建/校验整表并经共享内存发布（无效文件保留旧表）。DLL 无锁快照，按目标译文 FNV-1a 校验缓存，改译文时旧缓冲区移入 retired、新缓冲区生效；卸载时统一归还桥引用（先释放已无引擎引用的旧缓冲）。仅 `--map-file` 监视，纯 `--map` 命令行不热改。
- **M9四桶 / Round311 4.7.x RichTextLabel**：`verify_bucket.py`现支持pone4.6、Mobhent4.7.2、GoingFlat4.4.1、JustanNPC4.7.0四个精确哈希桶；`bridge.cpp` `kHookCount=16`和injector`hook_names[16]`；Justan 4.7.0/Mobhent 4.7.2 各安装 `Label::set_text`+`RichTextLabel::add_text/append_text/set_text` 四钩子，DLL hook_stats 新增 `justan_rt_add/set/append_calls` 与 `mobhent_rt_add/set/append_calls`。Round311 H1.89.8 动态：Justan exit0/Label calls100/captured100/applied14、Mobhent exit0/Label calls117/captured117/applied1，均 `hooks_installed` 含 rich_* RVA、无 skipped、module_unloaded/alive_after_unload/unload_worker_clean true；RT47 计数均0（基线未调用 RichTextLabel）。旧桶 pone/GoingFlat 未改、verify 仍 exit0。
- **M3 安装/卸载安全**：推荐注入器 `--suspended-inject`（`CREATE_SUSPENDED`→LoadLibrary→等 `hooks_installed`→ResumeThread）；卸载先等 `g_in_hook`（覆盖整个 detour 含原函数执行期）归零，再挂起同进程其它线程复核、恢复原入口字节并 Flush、恢复线程，之后 `FreeLibrary`。仍为实验级停止世界，不是产品级主线程消息派发。
- `src/injector.cpp`：自研 x64 注入器。`CreateProcessW` 启动隔离样本，`OpenProcess` + `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread(LoadLibraryW)`，Toolhelp32 读模块。M3 新增 `--suspended-inject`、`--map`、共享内存创建与独立消费者线程、回执/性能报告。`--capture <jsonl>` 开启通道；`--args`、`--graceful-unload`、`--report` 沿用；`--keep-running` 仍保留供人工检查（会先停消费者）。**M6：`--control-file <path>`**——观察期每50ms轮询，该文件出现或游戏提前退出即结束观察并走正常安全卸载；控制器 `stop()` 即写此文件。控制文件路径由控制器保证启动前不存在。
- `src/host_stub.cpp`：无害占位宿主，自测 DLL 生命周期，不参与真实样本实验。
- `build.ps1`：使用本机已有 llvm-mingw 编译。
- `out/`：M3 编译产物（可复现重建；不属于主产品发布物）。

边界：只针对用户本机的单机离线样本副本；不改 exe/pck；不联网；不涉及保护进程。报告见
`docs/evidence/godot-native-bridge-m12-2026-12-22.md`（M12容量64/真实验证）；`docs/evidence/godot-native-bridge-m11-2026-12-22.md`（M11两阶段编排）；`docs/evidence/godot-native-bridge-m10b-2026-12-22.md`（M10b P1修复）；`docs/evidence/godot-native-bridge-m10-2026-12-22.md`（M10初版，旧cap8/旧Excluded语义以M12/M10b为准）；历史 M3–M9 报告在 `docs/evidence/godot-native-bridge-*.md`。辅助脚本/证据在 `tools/compat-godot-native/`（M12证据在`evidence/m12`）。

已知限制（详见 M3 报告）：仍只验证该 4.6.0 x64 样本的 `Label::set_text` 路径；映射是启动前硬编码假翻译，不是真实 Provider；自建 String 的 pinned 分配/释放只做了每轮1次命中，未做高频/多标签压力；卸载采用全进程挂起，无 FPS/长稳数据；未实现 127.0.0.1 回环网络（用的是仅本地内存共享环），未接入主产品。
