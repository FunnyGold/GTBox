# GTBox Godot 原生桥 M12 报告：实验 map 容量 8→64、共享布局 version3、多标签真实 OCR 与热重载验证（2026-12-22）

> 任务 `task-157`（子智能体 `godot-native-bridge-dev`，承接 [M11 报告](godot-native-bridge-m11-2026-12-22.md)）。**已重新加载并遵循 `ponytail` skill**：先只读评估全容量链路，再只改必要常量/有界静态缓冲/工具单一真值/测试；不加服务、框架、选项或无关抽象。仅改 `experimental/godot_bridge/`、`tools/compat-godot-native/evidence/m12`、README、本报告；**不改主产品/版本/csproj**，未commit/push/Release/签名，未碰原件/H真实数据/未联网/未复制商业或GPL；外部副本/项目未放大入仓库（仓库只收工具、小型合成测试map/项目/回执/截图OCR）。

## 0. 结论先行

| 目标 | 结果 |
|---|---|
| ① 只读容量评估 | **8→64安全、可最小落地**。原`g_pinned_data/g_pinned_hash/injector limits`已按`GTBOX_MAP_MAX`参数化；只需升共享头布局版本/尺寸/宏，并处理桥内两处真实容量相关：栈上快照数组无谓零初始化、retired旧缓冲数组64不足以覆盖64槽多轮热替换。 |
| ② 容量提升实现 | **完成**：`GTBOX_MAP_MAX=64`、`GTBOX_SHM_VERSION=3`、`GTBOX_SHM_HEADER_SIZE=32768`；GtMapping仍400B；总使用32768+589824=622592B <1MiB，余425984B；`kRetiredMax=1024`；`project_to_map`从`src/shm_ring.h`解析64/127/255单一真值，统计键改`omitted_due_to_bridge_cap`。新DLL/injector重编；controller/run_project无硬编码容量，未改。 |
| ③ 合成/单测/边界 | **25项Python测试OK**：新增64满/65超限/70观察排序取64/from127B+to255B恰好接受与128/256拒绝；原64以下筛选、Excluded/Failed、冲突/重复/富文本/capture排序/CLI等全过。四桶verify exit0。真实injector读65条map文件**exit64、无report/capture、不启动游戏**。 |
| ④ 真实Mobhent多标签 | **通过**：真实观察标签构造22条合成测试项目（非H/非真实用户译文）→project_to_map wire后**20条map**（2条原文>127B跳过）。`run_project`新实例：83捕获/非空61/唯一21、**applied58/58、18个不同目标/map_index0..17**，drop0/bad0/write0、pinned平衡、clean。新截图RapidOCR识别**聊天/画廊/动态/章节/存档/社区/商城/系统/游戏/关系**等10+中文标签及`[M12] 4G`、`08:00上午`。 |
| ④ 真实Justan四桶 | **通过**：35条真实观察标签合成map，early模式真实：100捕获、非空47事件全命中**applied47/47、35唯一键全中、map_index0..34**，drop0/bad0/write0、pinned35alloc/12reuse/release35/left_engine35、QPC均值10.106µs/最大48.3µs、clean；OCR主菜单**`[M12] 开始/读取/画廊/设置/退出`五项中文**全部识别。 |
| ④ 20条热重载 | **通过**：真实Mobhent初始20条旧译(map`[M12-OLD]`)运行→原子替换同20条新译(`[M12-NEW]`)→旧译11事件停止/新译10事件生效（first_new_seq35>last_old_seq32），`map_reload_attempts=1,success=1,errors=0,map_generation=2`，distinct map_index0..17；pinned alloc18/release18/left_engine18/zero0，drop0/bad0/write0 clean，未崩溃。 |
| 失败边界 | 一次Justan `run_project`默认`ready_timeout=20s`在慢启动（worker约30s后才hooks_installed）误期→`exit1 live_failed`未冒充成功；未改默认超时，重试直接controller `ready_timeout_s=60`成功。保留失败回执。 |

**一句话**：64槽落地实际让Mobhent同一次真实运行从旧cap8最多8个目标/旧M11 map1 applied1，提升到20条映射下applied58、18个不同目标；Justan 35条真实观察标签全部命中applied47；热重载20条旧→新和边界/失败回滚均可复现。仍只是实验原生桥，不是全项目支持。

---

## 1. 容量链路只读评估

### 1.1 原布局与约束

- [shm_ring.h](../../experimental/godot_bridge/src/shm_ring.h)：`GTBOX_SHM_MAGIC='GTB3'`, version2, total1MiB, header4096B, slots1024×576B=589824B, `GTBOX_MAP_MAX=8`, `GtMapping`400B（uint32 enabled/from_len/to_len/reserved16 + from128 + to256）。
- `GtRingHeader`固定字段到maps前104B，原maps8×400=3200B，reserved792B=header4096。slots偏移=header_size（`gtbox_slots`按h+header_size），injector setup写`g_ring->header_size`；bridge open_shm校验magic/version/slot_count/header_size，不符fail-closed。
- injector：`load_map_file` `maps.size()>=GTBOX_MAP_MAX`拒绝；CLI `--map`同限；`encode_maps_utf8` size>MAX拒绝；`write_maps_table`按`sizeof(g_ring->maps)`清零/写；report/错误文本用宏，无第二份map数量硬编码。
- bridge：`g_pinned_data[GTBOX_MAP_MAX]`、`g_pinned_hash[GTBOX_MAP_MAX]`已参数化，每个slot缓存一个合法Godot String指针与目标hash；快照`maps_copy[GTBOX_MAP_MAX]`；retired指针数组`kRetiredMax=64`；热重载seqlock generation、每槽pinned缓存/retired/卸载归还逻辑均按slot索引`i`，无按8固定的分支。
- project_to_map是唯一Python容量硬编码：`MAX_MAP_ENTRIES=8`及统计名`omitted_due_to_8_entry_bridge_cap`；controller/run_project只透传map文件/消费统计，不硬编码8。
- 文本缓冲未变：from buffer128含NUL→有效≤127B；to256含NUL→≤255B；GtSlot text512B，事件/drop计数/ring大小不受map容量影响。协议ring event格式不含map副本，map只在header；增加槽位不扩事件记录。

### 1.2 64选择/内存安全核算

- **版本3**：布局与version2不兼容，必须升`GTBOX_SHM_VERSION=3`；新injector+DLL同步重编配对，若唯一环境变量连到旧版本会open_shm校验失败→hooks_skipped/无捕获，不误解码错位memory。version2历史证据保留历史。
- **header32768B**：104+64×400=25704B，reserved7064B（对齐64）；slots偏移32768，总使用32768+589824=622592B <1048576，余425984B。编译时`static_assert(sizeof(GtMapping)==400)`, header≤32768, header+slots≤1MiB通过；build exit0。
- **bridge pinned/hash**：各64×8B=512B BSS，不再越界。实际Mobhent最多18不同目标、Justan35全部命中，分配/释放计数平衡。
- **bridge栈快照**：`GtMapping maps_copy[64]`=25600B。去掉`{}`零初始化，因为snapshot只复制`count`条且后续只访问`0..count-1`；避免每次Label调用清零25KB。仍占调用线程栈最高25.6KiB；本次真实20/35槽正常运行，未声称无限栈安全，Windows x64普通1MiB线程栈属于可接受实验边界（若未来128/256或特殊小栈线程需改结构/堆/TLS或分块）。
- **retired旧缓冲**：原`kRetiredMax=64`对64槽一次全替换刚好，但多次整表替换会溢出并遗留桥初始引用到进程退出。改为`GTBOX_MAP_MAX*16=1024`，8KiB BSS；覆盖16次满64槽替换指针，仍有限；溢出原计数机制保留、不free不确定引用的旧缓冲。超过16代满表替换未压测，是明确上限。
- **热更新一致性**：writer仍单写者seqlock，odd期间memset/写64×400≈25.6KB，even发布；reader拷贝count条再验generation；25KB写入窗口比8槽大，极端重试失败会按原语义本次透传，不读撕裂。实际20条热更新1次成功、无drop/bad。
- **时间/空间结果**：64槽满载真实游戏未逐槽全部命中；20/35槽真实运行QPC均值约31.73µs(Mobhent20)/10.106µs(Justan35)，最大160.8/48.3µs（含调度噪声），比旧map1的M11均值16.1µs有上升但仍是微秒级，drop0。不能外推为产品SLA。

## 2. 实现改动

1. **[shm_ring.h](../../experimental/godot_bridge/src/shm_ring.h)**：version3、header32768、MAP_MAX64；新增header+slots总容量static_assert。`SHA 55D99031…E9A8`。
2. **[bridge.cpp](../../experimental/godot_bridge/src/bridge.cpp)**：`kRetiredMax=GTBOX_MAP_MAX*16`；`GtMapping maps_copy[GTBOX_MAP_MAX];`注释仅前count条使用避免每调用零初始化25KiB；其他逻辑未改。`SHA 120F14A4…FF0E`。
3. **injector.cpp**：无需改容量硬编码，随头重编；shm/report layout version3。DLL/injector最终哈希见§6。
4. **[project_to_map.py](../../experimental/godot_bridge/project_to_map.py)**：`_header_uint(name)`读取同目录`src/shm_ring.h`的u32常量；`MAX_MAP_ENTRIES=_header_uint("GTBOX_MAP_MAX")`、`MAX_FROM_BYTES=...-1`、`MAX_TO_BYTES=...-1`；`wire_limits`报告64/127/255；截断统计改名`omitted_due_to_bridge_cap`（M10/M10b/M11旧证据字段为历史名；run_project不引用该字段）。SHA `EA905FE2…B3475`。
5. **[test_project_to_map.py](../../experimental/godot_bridge/test_project_to_map.py)**：原筛选fixture11条安全键现全选（旧cap8仅8）；新增`test_capacity_64_read_from_header_full_overflow_and_long_edges`；6项生成器测试。controller/run_project未改。
6. README同步当前64/布局/限制/证据；旧M10/M10b/M11报告与真实回执保留历史不改写（其cap8统计属当时版本）。

## 3. 合成/单测/边界证据

- `python -m unittest -v test_run_project test_project_to_map test_controller` → **25 tests OK**（run_project9 + project_to_map6 + controller10；归档[unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/tests/unit-tests.txt)）。
- 新增容量测试覆盖：
  - `MAX_MAP_ENTRIES==64`, `MAX_FROM_BYTES==127`, `MAX_TO_BYTES==255`；
  - 64个普通有效条目→64行map，eligible64,map64,omitted0；加第65条→eligible65,map64,omitted1且Key64不输出；
  - 原文127 ASCII字节+译文255 ASCII字节恰好接受并输出；128字节原文→`from_too_long`拒绝；256字节→`to_too_long`拒绝；
  - 70个observed键按捕获频次排序，仅最高64选中（Key00..Key63），omitted6；
  - 原测试仍覆盖0有效/Excluded、冲突整键排除、相同重复去重、规范化变化、控制符/换行、`=>`、`#`、边缘空白、富文本、capture排序、坏项目/CLI。
- 实际injector边界：合成[capacity64.map](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/maps/capacity64.map)（64条/1920B）与[capacity65-over.map](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/maps/capacity65-over.map)（65条/1950B）写于外部证据；最终`gtbox_inject64.exe`读取65条map文件→**exit code64**、`report_exists=False,capture_exists=False`，加载map前拒绝、不启动游戏（[tests/injector-65-reject.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/tests/injector-65-reject.txt)）。64条完整原生游戏满载未单独运行；真实20/35条>旧8已证。
- 四桶verify全部exit0（[four-bucket-verify.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/tests/four-bucket-verify.txt)）：pone4.6/Mobhent4.7.2/GoingFlat4.4.1/Justan4.7.0 known_bucket/header匹配，DLL入口字节未变。真实回归：Mobhent、Justan均最终新版本成功；pone/GoingFlat本轮仅verify，未重跑原生。M11曾真实pone/GoingFlat旧二进制，不冒充M12新布局已逐桶游戏测。

## 4. 真实 Mobhent 容量验证（20条真实观察标签合成测试项目）

### 4.1 合成测试项目与map

- 为验证多槽真实应用，从M10真实Mobhent长会话已捕获的**22个唯一非空Label原文**构造小型合成GTBox项目[ synthetic-observed.project.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/maps/synthetic-observed.project.json)（7219B；明确标记`synthetic observed-label stress project (not H/real user data)`，是我方为测试写的假译文，不是外部真实项目/H数据/商业译文）。
- 经最终`project_to_map.py --capture M10真实observed capture`：项目22条→语义有效22→**wire eligible20、map20条**（`[M12] 08:00 上午`等，775B，SHA `CA088F74C94A7C2A5BF62975F969696B2F43ACBF67DD41855FBAB9A796F0FB06`）；另2条原文>127B被规则跳过（from_too_long2）。捕获统计：22个非空唯一、103事件；匹配项目20键/101事件→selected覆盖101/103=98.06%（2条过长原文未映射）。旧cap8只能选前8键（观察事件约89），现实际生成20条。
- 真实运行入口`run_project.py --project synthetic... --baseline M10 observed capture --game Mobhent.exe --output-dir m12-mobhent-ui --observe-seconds38`；正常生成`generated.map`与合成map哈希相同，live新实例。

### 4.2 真实结果/OCR

证据[runs/mobhent-capacity-live](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/mobhent-capacity-live)（外部`m12-mobhent-ui`）：

- summary：`ok=true,status=ok,exit_code=0,map_entries=20,live_applied=58,live_stopped_clean=true`；totals project_segments22,eligible20,map20,captured83,consumed83,applied58,dropped0。
- live target_pid11548，requested_suspended=true,bootstrap/resumed=true，shm_layout_version3，mobhent bucket；捕获产生=消费**83**、非空事件**61**、empty22、唯一非空21；**applied产生=消费58**、**不同目标18个**、`map_index`集合`0..17`；drop0/unconsumed0/bad0/write0；QPC均值**31.73µs**/最大**160.8µs**；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload/terminated_by_test_harness=true`，无残留。
- `hook_stats`：`mobhent_label_set_text_calls83,justan_label_set_text_calls0,string_abi0,restore_threads_suspended69,restore_quiesce_attempts1`；`pinned_allocations18,pinned_reuses40,pinned_release_decremented18,pinned_release_zero_freed2,pinned_release_left_to_engine16`（18+40=58应用；18不同目标缓冲分配；卸载归还18份桥引用，2个已无引擎引用free、16个仍被Label引擎持有）。未发生索引越界/崩溃/泄漏迹象。
- 实际applied目标计数（capture逐事件统计）：`[M12] 08:00 上午`36、`[M12] 9月1日 星期一 上午`5、`[M12] 点击任意处或上滑`2，其余各1：`拖动图标叠放可创建文件夹`、`聊天`、`画廊`、`动态`、`章节`、`存档`、`社区`、`商城`、`系统`、`游戏`、`关系`、`一`、`打开应用`、`尚未打开任何应用`、`4G`。合计58事件/18目标。相对旧M10/M11真实项目observed map1/applied1：本次真实运行多17个不同目标、多57次applied；相对旧cap8同日同观察最多8键，本次20键、18实际命中。**容量确实解除8槽上限；覆盖率取决于可映射标签数量与词典，64本身不弥补项目全量覆盖。**
- 未命中非空事件：3个唯一`System`、`SETTINGS`、`NOTES`不在合成项目（21唯一里命中18，唯一文本覆盖18/21=85.7%；非空事件58/61=95.08%）；空串22不译。此为合成项目选择的结果，不代表真实Mobhent项目全量翻译率。
- 新真实UI：外部驱动Continue→点击锁屏→Skip教程后用已有PrintWindow抓目标1616×939，[m12-after-skip.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/mobhent-capacity-live/m12-after-skip.png)。RapidOCR结果[m12-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/mobhent-capacity-live/m12-ocr.json)：
  - 整图识别：`[M12] 4G`0.81、`[M12]08:00上午`0.86、`[M12]聊天`0.78、`【M12]画廊`0.71、`【M12]动态`0.74、`【M12]存档`0.76、`[M12】章节`0.73、`【M12】社区`0.74、`【M12]商城`0.76、`【M12]系统`0.69、`【M12]游戏`0.76、`[M12]关系`0.81；另有装饰角标被识别为`[M12]`片段。OCR方括号/装饰字体有误识，但中文标签名和M12标记可见。
  - 3×分区裁剪top-tabs/middle-menu/bottom-menu更清楚识别 `[M12] 聊天`0.79、`[M12] 动态`0.75、`[M12] 章节`0.726、`[M12] 存档`0.724、`[M12] 社区`0.754、`[M12]商城`0.766、`[M12]系统`0.737、`[M12] 游戏`0.708；全图识别 `关系`。主标题/未映射3项英文仍保留。**多项真实可见中文OCR成功，不再仅SYSTEM一条。**长译文个别可能被控件宽度截断，不宣称全列完整显示。

## 5. 真实 Justan 容量验证（35条真实观察标签）+ 热重载

### 5.1 Justan 4.7.0 early / 35槽 / OCR

- 从M9真实Justan early捕获35个唯一非空Label（47事件）构造[ synthetic-justan.project.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/maps/synthetic-justan.project.json)（11568B，我方合成测试译文`[M12] …`，非H数据）；`project_to_map --capture M9真实raw early capture`→**35条map全部eligible**（1749B SHA `C0EEDB16FAA60C9A31B5FD315E1F5836DA927694AE3AF0927A6AA6E60C4615B6`），捕获统计35唯一/47事件，matched35/47，覆盖率100%；包含主菜单中文与Changelog/settings等假译文。旧cap8只能带8条，现在35条全部装入。
- 运行方式：真实controller对Justan桶自动`--early-inject`（未改），最终新version3 DLL/injector；一次`run_project.py`重试因默认`ready_timeout_s=20`误期失败（见§5.2），随后直接controller `ready_timeout_s=60`、新目录/map35重试成功。证据[runs/justan-capacity-live](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/justan-capacity-live)（外部`m12-justan-ui2`）：
  - target_pid25320，shm_layout_version3，requested_suspended=false（early运行注入）；`ring_produced_captured=100=consumed`，非空47事件/35唯一全部命中→**produced_applied=47=consumed_applied**，drop0/unconsumed0/bad0/write0；`map_index`覆盖0..34全部35槽；QPC均值**10.106µs**/最大**48.3µs**（100样本）。
  - `hook_stats`: `justan_label_set_text_calls=100,string_abi0,restore_threads_suspended54,restore_quiesce_attempts1`；`pinned_allocations=35,pinned_reuses=12,pinned_release_decremented=35,pinned_release_zero_freed=0,pinned_release_left_to_engine=35`（35个不同目标各分配一次+12复用=47应用；桥归还35份后引擎仍持有35，无越界/崩溃/误free）；clean/卸载后存活/无残留。
  - 真实PrintWindow截图[m12-justan-after.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/justan-capacity-live/m12-justan-after.png)，OCR [m12-justan-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/justan-capacity-live/m12-justan-ocr.json)：整图识别 **`[M12] 开始`0.80、`[M12】读取`0.73、`[M12]画廊`0.81、`[M12】设置`0.70、`[M12]退出`0.82**；主标题`JustanNPC/Just an NPC`保留。2×菜单裁剪分别识别`开始/读取/画廊/设置/退出`及`[M12]/[M12】`标记。主菜单五个Label中文全部可见，证明第四桶early+新64布局正常。

### 5.2 Justan 一次 ready 超时（环境慢启动，不冒充成功）

- 证据[runs/justan-readytimeout-failure](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/justan-readytimeout-failure)：首次通过`run_project.py`直接对Justan synthetic map跑live，`summary={ok:false,status:"live_failed",exit_code:1, errors:["live BridgeError: bridge not ready within 20.0s:"], live.controller_started:true,stopped_clean:false}`，未启动完成、未算成功。
- 底层迟到报告：target_pid23256,module_loaded=true,module_unloaded=true,remote线程成功；receipt worker_started tick32213078/hook_stats32213296，而injector shm/launch tick约32182968→约30s后DLL工作线程才运行；hooks_installed实际已写，但controller20s超时已触发stop并卸载，capture0/justan calls0、pinned0。不是新版本内存错误；是本次机器负载下Justan启动慢于默认ready_timeout。`run_project`按M11设计不自动重试，exit1 fail-closed并清理。未修改controller默认20s（避免顺手扩大范围）；重试直接controller ready_timeout60成功见§5.1。这是待产品化解决的超时配置/重试边界，不宣称任何机器20s足够。

### 5.3 真实20条热重载（seqlock + pinned/retired）

- 证据[runs/hot-reload-20](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12/runs/hot-reload-20)：使用最终controller/injector/DLL、真实Mobhent、合成map20条。初始文件`initial.map`每行译文前缀`[M12-OLD] `，启动后轮询到旧译applied≥8（实际观测11事件、不同index[3..13]）再原子替换`live.map`为`final.map`（同20键译文前缀`[M12-NEW] `），等新译applied≥8后稍停并clean stop。
- 事件：before `captured22,applied_total11,old11,new0`；after `captured40,applied_total21,old11,new10`,distinct map_index union**0..17**；`last_old_seq=32 < first_new_seq=35`，更新后不再有旧译、新译10事件生效（本次新译命中7个不同目标，其余旧目标本观察窗口未再触发新set）。
- 报告pid8448：`shm_layout_version3,map_reload_attempts1,map_reload_success1,map_reload_errors0,map_generation2`，captured40/40,applied21/21,drop0/unconsumed0/bad0/write0，QPC均值11.715µs/最大50.1µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，无残留；injector.err `map hot reload applied: version=3 maps=20 (attempts=1)`。
- `hook_stats`：`pinned_allocations18,pinned_reuses3,pinned_release_decremented18,pinned_release_zero_freed0,pinned_release_left_to_engine18`。解释：旧11目标+新7目标共18个不同缓存分配（新目标用新槽/新buffer，旧buffer移入retired）；18=释放递减总数，卸载后18个缓存/retired仍被引擎引用，桥只归还自己的引用，没有对仍可能被Label持有的缓冲错误free。`kRetiredMax1024`足够本次11，未溢出。证明64槽布局多槽index>7热更新、seqlock新表20条读写、pinned/retired路径正常稳定；未测64满多代热点替换/溢出。

## 6. 交付物/哈希

| 文件 | SHA-256/大小 |
|---|---|
| `out/gtbox_godot_bridge.dll` | `1D7DD349336374099FD1883C2C3C14D6124D652265750EA7B20DCE12DE0853FA`，27,648B |
| `out/gtbox_inject64.exe` | `3A2EC463EC4AAE38B26CFE859BD5ED1EABB85F0966F5F0E494CEDD988318084E`，421,376B |
| `project_to_map.py` | `EA905FE2A2B0ABA6C1D01EF1C3E47E38534409FA3181FA65211CDF3A526BD475` |
| `test_project_to_map.py` | `16E4F01A437736F893FCEE478B9C3FA1F3B666CA70CDB917B27C0032AFE28B9D` |
| `src/shm_ring.h` | `55D99031677E9D10ABBF9649E34D021FF897E5B8BEE2594108FB65403680E9A8` |
| `src/bridge.cpp` | `120F14A42A2D4AC236486B80BE066F410449B09593AF04A50C9E9805452CFF0E` |
| `run_project.py`/`controller.py`/`verify_bucket.py` | 未改（run_project仍`E7DF74D1…3879A`） |
| synthetic-observed.map/project | map `CA088F74…FB06`(775B,20条)；project `5DCAFECA…5EF`(7219B) |
| synthetic-justan.map/project | map `C0EEDB16…15B6`(1749B,35条)；项目为合成测试数据未复制外部真实项目 |
| capacity64 / capacity65-over map | `1BEA438B…2787A`(1920B) / `34AC423F…4F926`(1950B) |

证据总目录 [evidence/m12](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m12)：`maps/`合成项目、生成map与报告；`runs/mobhent-capacity-live/`20条真实运行/回执/截图OCR；`runs/justan-capacity-live/`35条真实运行/回执/截图OCR；`runs/hot-reload-20/`初始/最终map/回执/统计；`runs/justan-readytimeout-failure/`真实失败；`tests/`25项单测/四桶verify/65拒绝。只归档小测试项目/证据，外部原始真实项目和游戏副本仍在外部不入仓库。

## 7. 风险/未做

1. 64容量只解决槽数；真实项目原生支持仍受from127B/to255B、raw精确/规范化差异、仅Label::set_text、运行UI宽度截断、词典覆盖影响。Mobhent真实项目observed map仍只1条SYSTEM；本报告多标签中文来自**我方合成测试映射**，不能冒充真实项目翻译率/真实H译文。
2. 64满载所有槽真实命中的单次游戏未做；真实测20/35条，单元测64满/65超/70排序/长度边界，injector65实测exit64。Mobhent/Justan最终版本真机通过；pone/GoingFlat本轮仅verify exit0，未重跑真机。
3. 栈上maps_copy最坏25.6KiB为实验边界，未测极小栈/深调用线程；移除零初始化只复制count条，20/35槽真实正常，QPC微秒级；不宣称产品性能SLA。
4. `kRetiredMax=1024`有界，超16次满64槽仍引擎持有旧缓冲的全替换可能溢出并保留桥引用到进程退出（有overflow计数）；未压测。一次20条替换只11 retired，释放计数平衡。
5. Justan慢启动30s超过controller默认ready_timeout20s一次失败已记录；未改controller默认/未给run_project新增timeout参数，重试直接controller60成功。生产接线需处理启动等待/有限重试并在超时fail-closed。
6. M12只改实验shared布局version3，history M1–M11证据对应旧二进制/哈希不能混用；新版本仅与同次重编injector/DLL配对。未接主产品/版本/csproj/真实Provider/网络、无commit/push。

> 回执：本轮已重新加载并遵循`ponytail`，先评估再最小改布局/有界缓冲/单一真值/测试；64已真实验证解除8槽瓶颈，合成字典边界与未做项均已明确，不把合成多标签OCR说成真实项目全量支持。
