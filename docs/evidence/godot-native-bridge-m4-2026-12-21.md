# GTBox Godot 原生桥 POC M4 报告：跨版本桶 4.7.2 捕获/中文回填 + 高频缓存释放 + 本地映射文件（2026-12-21）

> 任务 `task-99`（子智能体 `godot-native-bridge-dev`，承接 M3 [报告](godot-native-bridge-m3-2026-12-21.md)）。仅修改 `experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告；未改主产品/版本，未 commit/push/Release/签名，未联网上传、未复制商业/GPL 代码、未碰原件/H 数据。样本只从用户本机单机游戏复制到外部隔离根。

## 0. 结论先行

| M4 目标 | 状态 | 实测摘要 |
|---|---|---|
| ① **跨版本桶：Godot 4.7.2 Mobhent** | **通过（Label::set_text 捕获 + 可见中文回填）** | 隔离复制 `Mobhent.exe`（477,538,104 B，**v4.7.2.stable.official**，SHA-256 `6908C8C7…8CE5`，内嵌 PCK 未拆/未改）。clean-room 静态定位 `Label::set_text` **RVA `0x18911d0`**；双桶 DLL 实机安装后命中 **72~315 次**，读到 `CHAT/GALLERY/FEED/SAVES/…` 与免责声明等真实 UI 文本。 |
| ① 可见回填中文（4.7.2） | **通过（OCR 同位置中英替换）** | 把免责声明中 `All characters are fictional and 18 years of age or older. Any resemblance to real people is coincidental.` 替换为 `[GTBOX-472] 所有角色均为虚构且已成年。如有雷同，纯属巧合。`。基线 OCR 认出英文两行；回填后同区域 OCR 认出 `[GTBOX-472]` + 整句中文，其余英文原样；回执 `applied=1`、游戏存活、安全卸载。 |
| ② **高频替换/内存安全** | **已做缓存复用+卸载归还，95 秒真实压力通过；未调用引擎 String 符号** | 从 M3 每命中一次 pinned 泄漏改为**每映射槽只构造一个缓冲区并复用**；停止世界卸载阶段归还本桥初始引用。95 秒 Mobhent 时钟/日期真实更新：**315 次调用、271 次回填**，`pinned_allocations=2`、`pinned_reuses=269`、`released_decremented=2`、`left_to_engine=2`，`dropped_full=0`、游戏持续运行、卸载后存活。 |
| ③ **外部本地映射文件** | **通过（启动时加载，非在线热重载）** | `--map-file <utf8>` 每行 `原文=>译文`、#注释、BOM，最多8条；注入器读取后写入自有共享内存配置表。95秒压力正是由 `m4-472-clock-zh.map` 驱动；最终二进制同时回归 Godot4.6 `pone`（同一 map-file `Auto=>自动档`，applied=1、存活）。 |
| Font::draw_string* / 4.7 RichTextLabel 新路径 | **未完成，不宣称** | 4.7.2 RichTextLabel 的注册改用闭包/vtable 与不同 helper，未取得直接成员函数指针；本桶只安装经锚点核验的 Label::set_text，不把4.6 RichText RVA硬套4.7.2。Font 未定位/未hook。 |

**能说什么**：自研原生桥已不再只对单个4.6.0游戏有效：对另一个真实 Godot **4.7.2** 大型嵌入包游戏，命中 Label::set_text、异步回读真实 UI 文本、实际把屏幕上一段英文替换为可被 OCR 识别的中文并保持进程存活、恢复原入口并干净卸载；同时修复了“每次替换都泄漏一个 pinned String”的实现，并通过真实每秒刷新标签做了数百次回填压力。  
**不能说什么**：不是通用全版本方案（目前两个精确版本桶，仍靠已知偏移/字节+精确 exe 名/映像大小），未做 Font 覆盖、未接真实翻译 Provider、未做运行时热更新/产品集成，未证明长时间任意负载零泄漏。

---

## 1. 产物、哈希与隔离样例

最终自编二进制（`experimental/godot_bridge/out/`，非产品发布物）：

| 文件 | 大小 | SHA-256 |
|---|---:|---|
| `gtbox_godot_bridge.dll` | 24,064 | `68AED992F4A9D906322EDCE3A42B274A6F9DD81C9ADF09239C5421DD47CEFF8D` |
| `gtbox_inject64.exe` | 411,136 | `5983C4852FC034AC6616596E5EB7EFF1A9AF1252376CD64A59D37AC3217E3952` |
| `host_stub.exe` | 9,216 | 无害生命周期自测宿主 |

新样本：原路径 `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe` → **外部隔离副本** `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\m4-mobhent\Mobhent.exe`；原件未启动、未写。APPDATA/LOCALAPPDATA 指向该隔离根；未把数百MB游戏二进制放仓库。Mobhent PE `TimeDateStamp=2026-08-17`、AMD64、SizeOfImage `0x69B8000`（110,854,144 B）、`.text` 约83MB、`.rdata` 约20MB，`.pck` 节嵌入约368MB。版本字符串两处 `Godot Engine v4.7.2.stable.official`。M3 `pone.exe`（Godot4.6.0，SHA `5DC9…`）继续用于回归。

代码变更：
- `src/bridge.cpp`：新增 `kHookCount=5` 的第5槽（4.7.2 Label）、exe名+映像大小双桶选择、4.7.2入口字节校验、`HookMobhentLabelSetText`；**pinned 缓存复用与卸载引用归还**；`hook_stats` 新增 `mobhent_label_set_text_calls/pinned_*`。
- `src/injector.cpp`：`--map-file` UTF-8 本地映射加载（BOM/注释/trim/格式错误拒绝/上限），消费端允许 hook index4；配置仍经共享内存传给 DLL。
- `tools/compat-godot-native/verify_bucket.py`：支持两个样本桶的只读校验（4.6.0 四入口；4.7.2 Mobhent 一入口）。
- `tools/compat-godot-native/examples/m4-472-clock-zh.map`、`m4-460-auto-zh.map`：外部本地映射文件示例。
- 证据副本：[tools/compat-godot-native/evidence/m4](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4)。

`verify_bucket.py` 对隔离 Mobhent 实测：`bucket=godot_4_7_2_mobhent_x64 known_bucket=True header_matches=True`；`Label::set_text rva=0x18911d0 raw=0x18905d0 stolen=14 bytes=415741565756534883ec404889cb matches_bucket=True`，exit0。对 pone 仍四入口全部匹配 exit0。

---

## 2. 跨版本桶静态定位（Mobhent 4.7.2 x64）

### 2.1 方法（可复核）

1. PE映射：`.text` RVA `0x1000`↔raw `0x400`；`.rdata` RVA `0x5061000`↔raw `0x505F600`（差 `0x1A00`）；`.pdata` raw `0x63CE200`、1,968,128 B，逐12B解析 `RUNTIME_FUNCTION` 得函数边界。
2. 在 `.rdata` 搜 `b"set_label_settings\0"` raw `0x5356654`→RVA `0x5358054`；`b"set_text\0"` raw `0x5356642`→**RVA `0x5358042`**（该类绑定用的字面量）。
3. 用 Capstone 线性反汇编 `.text`，筛选 RIP-relative `LEA` 引用该RVA；命中 `0x188e557` 与 `0x188c4aa`，均在 `.pdata` 函数 `0x188c0a0..0x18911cd`（size `0x512d`）。
4. 反汇编 Label 绑定函数：`0x188c445..0x188c4ba` 内联构造 `MethodBindT`：
   - `0x188c457 lea rax,[rip+0x4d72]` → **`rax=0x18911d0`**
   - `0x188c45e mov [rsi+0x48],rax; 0x188c462 mov [rsi+0x50],0`：写入16B成员函数指针（入口、this调整0）
   - `0x188c4aa lea r9,[rip+...]` → `0x5358042 "set_text"`；`0x188c4ba call 0x142facd40`（`ClassDB::bind_methodfi` 同类调用）。
5. `.pdata` 确认 **`Label::set_text` 函数 `0x18911d0..0x189140b`**（size `0x23b`）。入口反汇编：`push r15,r14; push rdi,rsi,rbx; sub rsp,0x40; mov rbx,rcx; lea rcx,[rcx+0x860]; mov rsi,rdx; call ...`；随后 `mov rax,[rsi]; cmp [rbx+0x860],rax`。与4.6.0相比 `String text` 成员偏移由 `+0x7d8` 变为 `+0x860`、多用寄存器保护，函数行为仍是比较/赋值/atr/标脏/重绘。因此不能用4.6的字节/RVA套4.7。

反汇编原文摘要归档：[mobhent-binding-context-472.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-binding-context-472.txt)；`verify_bucket.py` 的期望字节即由此得出。全程只读静态二进制，未执行参考软件、未使用其DLL/GDScript。

### 2.2 4.7.2 RichTextLabel 观察（未安装）

`RichTextLabel` 绑定函数 `.pdata` `0x19406e0..0x194cd88`（约50KB）。`get_parsed_text` 等仍在 `0x1940b65` 附近直接用 `"name"`；`add_text/append_text/set_text` 则出现 `lea rax,[rip+...]` 指向 `0x1969900/0x1974550/0x196a550` 等闭包体，存 `[rsp+0x200]` 后调用 `0x141931f30`（与 Label 的 `bind_methodfi` 不同）；`set_text` 另一处 `0x1945358` 是属性/辅助代码而非成员指针绑定。未继续逆向闭包注册器，**不安装/不声称4.7 RichTextLabel捕获**，因此本桶继续优先 Label/Font 路线。

### 2.3 双桶门禁

`bridge.cpp` 启动阶段读主模块名与 Toolhelp 映像大小：`pone.exe` + 105,877,504 B→bucket0（四入口）；`Mobhent.exe` + 110,854,144 B→bucket1（只 Label `0x18911d0`，期望14B `415741565756534883ec404889cb`，搬迁14B正好完整指令边界）；其他一律 `hooks_skipped` fail-closed。实测 `hooks_installed`：`bucket=godot_4_7_2_mobhent_x64,label_set_rva=0x18911d0,image_size=110854144`。共享内存/SHM/String 解码沿用 M3，4.7.2 实测仍为 `CowData` 首指针+`[ptr-16]=size` 布局，无需改解码器。

---

## 3. M4 实机结果（四轮 Mobhent + pone 回归）

原始证据均在 [evidence/m4](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4)，下表路径简写 `m4/<dir>/injection.json`。

| 运行/目录 | 版本/二进制 | 映射与操作 | 捕获 产生=消费 | 应用 产生=消费 | dropped/unconsumed/bad/writeerr | Hook关键路径均值/最大 | 游戏存活/模块卸载后存活 |
|---|---|---|---:|---:|---|---:|---|
| [mobhent-smoke-472](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-smoke-472/injection.json) `pid50000` | 4.7.2，首版双桶 | 无映射，纯观测 15s | 72=72 | 0=0 | 全0 | 21.81µs /173.6µs | true/true |
| [mobhent-baseline-472](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-baseline-472/injection.json) `pid48748` | 4.7.2，首版双桶 | 无映射，基线截图+持续更新87次 | 87=87 | 0=0 | 全0 | 17.45µs /68.1µs | true/true |
| [mobhent-map-472-zh](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-map-472-zh/injection.json) `pid50544` | 4.7.2，首版双桶 | 免责声明中文标记（**可见回填证据**） | 81=81 | **1=1** | 全0 | 11.72µs /44.2µs | true/true |
| [mobhent-stress-472-clock](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-stress-472-clock/injection.json) `pid45844` | 4.7.2，**最终缓存版** | `--map-file` 时钟/日期两映射，95秒持续每秒刷新 | **315=315** | **271=271** | 全0 | **13.86µs /62.9µs** | true/true |
| [pone4.6-regress-mapfile](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/pone4.6-regress-mapfile/injection.json) `pid46052` | 4.6.0，**最终缓存版** | `--map-file` `Auto=>自动档`，8s | 182=182 | **1=1** | 全0 | 8.31µs /99.8µs | true/true |

- 全部 Mobhent 轮：`requested_suspended_injection=true`、`hooks_bootstrap_seen_before_resume=true`、`primary_thread_resumed=true`、`resume_previous_suspend_count=1`；`module_base` 例如 `0x7FFE32220000`，DLL映像0x9000/Toolhelp size45056。消费者最大读取滞后均16ms，QPC频率10MHz，关键路径不含原函数。
- 卸载：Mobhent 轮 `restore_threads_suspended=70`（免责声明/基线）/`64`（压力），`restore_quiesce_attempts=1`；pone回归 `54/1`。`hooks_installed=0`、`unload_worker_clean=true`、`freelibrary_exit=1`、`module_unloaded=true`、`alive_after_unload=true`。随后 `terminated_by_test_harness=true` 是验证存活后的清理，不称自然退出。
- Mobhent smoke捕获例子：`Drag icons around. Drop one on another to make a folder.`、`CHAT`、`GALLERY`、`FEED`、`CHAPTERS`、`SAVES`、`COMMUNITY`、`SHOPPING`、`SYSTEM`、`GAMES`、`RELATIONS`、`OPEN APPS`、`Nothing opened yet`、`4G`、`18+`、日期/时间。证明不是只读到空字符串或引擎日志，而是真实游戏 Label。
- 时钟压力中 `capture.jsonl` 含315条 `text_captured` +271条 `text_applied`；消费者汇总315捕获/271应用/0坏行。尾行均合法JSON，所有事件经共享环由独立线程写盘。

---

## 4. ① 4.7.2 可见中文回填 OCR 证据

### 4.1 映射与回执

首版双桶 DLL（未含缓存优化，但同一 `capture_prepare` 回填布局）启动 Mobhent，参数 `--windowed --resolution 1024x576`，隔离 AppData，16s级观察；映射：

```
All characters are fictional and 18 years of age or older. Any resemblance to real people is coincidental.
  => [GTBOX-472] 所有角色均为虚构且已成年。如有雷同，纯属巧合。
```

`mobhent-map-472-zh/capture.jsonl` 先保留原文 `text_captured`，再在原 `Label::set_text` 调用前发布：

```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":47,"hook":"Label::set_text","pid":50544,"tid":33124,"tick_ms":85120562,"this":"0x16EB6B06350","arg_object":"0x3C5AFFDA38","map_index":0,"applied":true,"length":81,"text":"[GTBOX-472] 所有角色均为虚构且已成年。如有雷同，纯属巧合。"}
```

81捕获/81消费、applied1/1、drop0、unconsumed0、bad0、write_error0；alive true、卸载后存活。

### 4.2 RapidOCR 对真实窗口截图

同样 `1512×939` 窗口前台截帧（`sample_window.py`，隔离副本窗口），用本地离线 **RapidOCR** 读取；完整文字/score/box 在 [mobhent-ocr-rapidocr-472.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-ocr-rapidocr-472.json)。

| 行位置/映射目标 | 无映射基线 `baseline-472/frames/f001-00426ms.png` | 回填后 `map-472-zh/frames/f000-00000ms.png` |
|---|---|---|
| 免责声明第二段（英文原文→中文） | **`All characters are fictional and 18 years of age or older.`** score0.921，box `[601,517,1014,539]`；下一行 **`Any resemblanceto real people is coincidental.`** score0.904，box `[631,543,983,561]` | **`[GTBOX-472]`** score0.903，box `[761,519,856,536]`；**`所有角色均为虚构且已成年。如有雷同，纯属巧合。`** score0.886，box `[630,542,975,563]` |
| 其余同屏文本 | `18+`、性内容/成人主题免责声明第一段多行、`I am 18 or older - continue`、`Exit` 等 | 第一段、继续按钮、Exit、18+ 等**仍原样识别为英文**，未被误替换；`[GTBOX-472]`与中文正好位于原声明第二段的 y≈517–563 区域 |

原始截图归档：[基线帧](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-baseline-472/frames-f001-00426ms.png)、[中文回填帧](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m4/mobhent-map-472-zh/frames-f000-00000ms.png)。**结论：在第二个真实 Godot 主版本 4.7.2 上，屏幕上的英文 Label 已实际变为中文标记并被OCR读到，其他标签保持，说明该版本桶和回填真实生效且游戏自带字体可显示中文。** 这比仅收到 `text_applied` 更强。

边界：免责声明属于游戏启动展示的 UI 文本，不涉及绕过/规避任何保护；截图采集期间另一个并行窗口曾抢占前台，基线只采用仍显示Mobhent的 f001–f011 有效帧，回填采用 f000 有效帧（OCR 与回执一致）。

---

## 5. ② 高频替换与自建 String 生命周期

### 5.1 发现与优化

- M3 每个命中映射都 `calloc` 一个新 `CowData<String>` 并故意保留初始引用 → 高频下无界泄漏；而且只让引擎最后 free 的风险在长跑中累积。
- M4 将每个映射槽对应缓冲区缓存到 `g_pinned_data[map_index]`：首次命中分配一个合法 String；之后相同映射复用同一缓冲区，**不增长堆**。因为一份缓冲区被多个 Label/多次赋值共享，引擎 `CowData::_ref` 原子增引用、写时复制；翻译目标在单次会话内不可变，故复用安全。若未来在线热改同一槽译文，需要使旧缓存失效/重新分配（本轮未做热改）。
- 卸载时在“其它线程仍挂起、原入口字节已恢复、活动 detour=0”窗口调用 `release_pinned_buffers_locked`：对每个缓存做一次 `refcount -= 1`，归还本桥的初始引用：
  - 若减前为1（无引擎持有）→ 本桥 `free(base)`；
  - 若减前>1（Label仍持有）→ 不 free，之后由引擎最后的 `_unref` 释放；这是 Label 自己持有引用的生命周期，不是桥的泄漏。
- **没有调用引擎内部的 String 构造/析构函数**：4.6/4.7 的 PE 只导出3个显卡/no-hotpatch符号，无 String 符号；内部地址虽可从调用点推断，但风险高。改以公开源码核对的固定布局+本轮实测的原子引用计数缓存策略实现有界分配。这一手动布局/引用归还仍是 POC 风险边界，不等于经过引擎官方 ABI 认证。

### 5.2 95 秒真实高频压力（最终缓存版）

- 目标：Mobhent 4.7.2。真实游戏每秒重设两个时钟 Label（`08:00`，两个实例）与日期 Label（`Monday, 1 September · morning`）。外部文件 [m4-472-clock-zh.map](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/examples/m4-472-clock-zh.map) 内容：

```
08:00=>08:00 上午
Monday, 1 September · morning=>9月1日 星期一 上午
```

- 启动参数 `--map-file … --observe-ms 95000 --suspended-inject --graceful-unload`。实测：
  - 315 次 `Label::set_text`（315条捕获，非空292、22种唯一文本）；**271 次命中映射并实际回填**。
  - 共享环 `315=315` 捕获、`271=271` 应用，`dropped_full=0`、`unconsumed=0`、`bad=0`、`write_errors=0`，最大读滞后16ms。
  - QPC关键路径：均值 **13.86 µs**、最大 **62.9 µs**（315样本；不含原函数）。  
  - `hook_stats` 原始关键字段：`pinned_allocations:2, pinned_reuses:269, pinned_release_decremented:2, pinned_release_left_to_engine:2, pinned_release_zero_freed:0`；`mobhent_label_set_text_calls:315`。即两次首次分配后其余269次全部复用，没有 per-hit 新分配；卸载归还2份桥引用，因两个Label仍存活，引擎保留余下引用负责最终释放。
  - `restore_threads_suspended=64, restore_quiesce_attempts=1, hooks_installed=0`；`alive_after_observe=true`、`module_unloaded=true`、`alive_after_unload=true`，无崩溃/无残留进程。
  - 运行中单点采样（`m4/mobhent-stress-472-clock/memory-observation.txt`）：进程 `WorkingSet64≈618.7MiB、PrivateMemorySize64≈727.6MiB`（此时 captured303/applied259）。这是包含引擎与资源缓存的整进程单点值，不能当作泄漏曲线；泄漏边界的主证据是每映射仅分配1次的计数与卸载归还计数。未做多千次/多进程RSS曲线。

### 5.3 Godot 4.6 最终二进制回归

- 用同一最终 DLL/注入器与 `--map-file examples/m4-460-auto-zh.map`（`Auto=>自动档`）重跑隔离 pone 4.6.0：182捕获/182消费、applied1/消费1、drop0/unconsumed0；`pinned_allocations=1,reuses=0,release_decremented=1,left_to_engine=1,zero_freed=0`；`label_set_text_calls=182,mobhent...=0`；`restore_threads_suspended=54,attempts1`；alive/unload后存活。证明双桶选择没有破坏 M3 的4.6路径；此前 M3 的 `Auto→自动档` OCR/像素证据仍为4.6可见回填依据（本次回归未重新截该帧）。

---

## 6. ③ 本地映射文件与配置边界

- 新增 `--map-file <utf8-file>` 可重复；每行 `原文=>译文`，`#`注释、空行忽略、UTF-8 BOM支持、两端ASCII空白trim；无效UTF-8/缺`=>`/空段/超长/总量>8条即报错退出（不启动/不注入）。与命令行 `--map` 共用同一解析后的映射向量，最终仍由注入器写入自有共享内存配置段，DLL热路径只读共享配置。
- 示例文件已放入 `tools/compat-godot-native/examples/`：
  - `m4-472-clock-zh.map`：上述时钟/日期两映射，95s压力即由该文件加载，报告 `translation_maps_configured` 正确含两条中文；
  - `m4-460-auto-zh.map`：`Auto=>自动档`，pone回归由该文件加载，报告配置正确。
- 当前语义：**启动时读取并下发**，不是监听文件变化的在线热重载，不是127.0.0.1服务/真实Provider；host可在启动前更新文件内容，或通过 `--map` 动态传本次假翻译；运行中改文件不会生效。未接入任何真实翻译模型/商业服务/上传。

---

## 7. 未验证项与风险边界

1. **仅两个精确桶**：4.6.0 pone 四入口 + 4.7.2 Mobhent 单 Label；仍依赖精确 exe 名+映像大小+入口字节。未知版本 fail-closed。4.7.2 其他构建（GDScript优化级别/编译器差异）可能不匹配。未尝试 BDCC3.6.2、GoingFlat、JustanNPC 等备选，不宣称其支持。
2. **仅 `Label::set_text`**：两个游戏都命中 Label；未做 Font::draw_string*、RichTextLabel4.7、Button/LineEdit/自绘文本。Mobhent免责声明按钮英文“English/Exit/I am 18 or older-continue”等由其他控件绘制，未替换，这是文本覆盖限制的直接证据。
3. **回填对象生命周期仍是手工 CowData 布局**：缓存复用锁定“每映射槽一个不可变译文”，不支持运行时修改同槽译文；卸载原子减引用只在停止世界窗口执行，零自由路径（无Label持有）本轮未实际触发（zero_freed=0）；若引擎未来改 refcount 宽度/布局或不使用同进程UCRT堆，会失效。需要更多轮次、Label销毁场景、多映射/多文本并发与内存指标验证，或改调用引擎内部构造/析构公开模式。
4. **高频压力只到315次调用/271应用/95秒**，纯游戏时钟标签，不是数千次多线程并发；未观测崩溃，但不足证明任意长时间无泄漏/无卡顿。QPC不含原函数绘制/帧耗时，无FPS数据。整进程内存单点观测不作泄漏结论。
5. **跨版本新可见证据是首版M4二进制**：`mobhent-map-472-zh` 的OCR中文证明在加入缓存优化前采集；加入缓存后的最终二进制在4.7.2上通过了315/271次真实压力与存活/卸载，在4.6上通过了map-file回填回归；未对最终二进制重拍4.7.2免责声明截图（逻辑同一，可复跑命令）。 
6. **本地映射文件非热更新**，无真实Provider、网络接口、超时重试或去重缓存；最多8条，from<=127B、to<=255B，原文UTF-8精确匹配；超出槽512B的原文截断可能不匹配。未测回填长文本换行/溢出（本次中文声明替换比原文更短，OCR显示正常）。
7. **线程/集成未产品化**：仍用 CREATE_SUSPENDED 与 SuspendThread 停止世界，Mobhent卸载挂起约64~70线程；未测高并发负载暂停时长、杀软/签名/产品UI/受保护进程；未改主产品任何文件/默认构建/版本，未commit/push/Release/签名，无联网上传。
8. **OCR证据工具**：RapidOCR为本地离线取证依赖（前轮已临时pip安装），不是桥/产品运行依赖；截图仅本机隔离实验窗口，未上传。Mobhent截帧可能受并行桌面窗口抢占，采用确认仍为Mobhent内容的基线帧与映射帧。

---

## 8. 下一步建议

1. **产品化安全边界**：优先改为 Godot 主线程消息泵派发安装/热拔，避免全进程挂起；对每版本建立签名/哈希/入口字节三重只读校验和显式用户开关；回填失败/非白名单原样回退。
2. **String 生命周期硬化**：收集引擎已有 `String::utf8/append_utf32` 与析构函数地址或实现一张明确的小缓冲池，补 zero_freed路径、Label销毁/场景切换/多次热更新、长时间千次级RSS/崩溃测试；当前缓存方案保留实验标记。
3. **真实本地翻译链路**：保留共享环→宿主后台消费者去重/查本地缓存→仅本机内存或127.0.0.1回写带版本号的映射表；先假Provider，不接商业；可支持在线替换同槽译文时刷新缓存。
4. **覆盖扩展**：Font::draw_string*/multiline 观测以覆盖 Button/自绘/4.7 RichText；先以测试工程验证ABI再扩真实游戏桶；增加4.6.3/4.7.0/4.4.1样本的独立锚点，禁止跨版本复用偏移。
5. **接入前门禁**：签名、回执状态可视、用户显式选择单机离线样本、异常恢复/退出清理、长稳及兼容非注入回退；继续不碰在线/反作弊/DRM。

---

## 9. M4 证据索引（均在 `tools/compat-godot-native/evidence/m4/`）

| 路径 | 用途 |
|---|---|
| `mobhent-smoke-472/` | 4.7.2首轮：报告、回执、72条捕获、summary |
| `mobhent-baseline-472/` | 4.7.2无映射基线87条、RapidOCR基线截图原始帧（`frames-f001-00426ms.png`） |
| `mobhent-map-472-zh/` | 4.7.2免责声明中文回填：报告、81捕获+1应用、summary、回填截图原始帧 |
| `mobhent-stress-472-clock/` | 4.7.2最终缓存版95秒：报告、315捕获+271应用、summary、`memory-observation.txt` |
| `pone4.6-regress-mapfile/` | 最终版4.6回归：本地map-file Auto→自动档，182捕获+1应用、summary |
| `mobhent-ocr-rapidocr-472.json` | 基线/回填帧全部OCR识别文字、score、box |
| `mobhent-binding-context-472.txt` | 4.7.2 Label绑定/RichText观察反汇编上下文 |
| `examples/m4-472-clock-zh.map`、`m4-460-auto-zh.map` | 外部本地映射文件（在 `tools/compat-godot-native/examples/`） |

复现关键命令（`$out`=`experimental/godot_bridge/out`，`$base`=外部m4-mobhent隔离目录；中文文件按UTF-8保存）：

```powershell
& "$out\gtbox_inject64.exe" --exe "$base\Mobhent.exe" --dll "$out\gtbox_godot_bridge.dll" `
  --receipt "$base\evidence\rerun\receipt.jsonl" --capture "$base\evidence\rerun\capture.jsonl" `
  --report "$base\evidence\rerun\injection.json" --observe-ms 95000 --suspended-inject --graceful-unload `
  --map-file "tools\compat-godot-native\examples\m4-472-clock-zh.map" `
  --args "--windowed --resolution 1024x576" --env "APPDATA=$base\appdata" --env "LOCALAPPDATA=$base\localappdata"
```

（报告仅声称上述两个隔离样本、列明运行时间/操作范围内的事实；所有关键原语皆为自研，未复制参考软件二进制或源码。）
