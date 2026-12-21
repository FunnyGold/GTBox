# GTBox Godot 原生桥 POC M5 报告：第三版本桶 4.4.1 捕获/中文回填 + 映射运行中热重载 + RichTextLabel 路径探索（2026-12-21/22）

> 任务 `task-104`（`godot-native-bridge-dev`，承接 [M4 报告](godot-native-bridge-m4-2026-12-21.md)）。仅修改 `experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告；未改主产品/默认构建/版本，未 commit/push/Release/签名，未联网上传，未复制商业/GPL 代码，未启动/修改原游戏。样本仅在外部隔离根运行，未放入仓库。

## 0. 结论先行

| M5 目标 | 状态 | 实测摘要 |
|---|---|---|
| ① **第三版本桶：GoingFlat Godot 4.4.1** | **通过（Label::set_text 完整捕获 + 可见中文回填）** | 确认 `GoingFlat.exe` 为 **v4.4.1.stable.official x64**（682,295,936 B，SHA-256 `6E1B3B97…A23A`）→外部隔离副本。clean-room定位 `Label::set_text` RVA `0x1621f90`（`text` 偏移 `this+0x968`），加第三桶并实机命中 **32次、32可读**，修复4.4旧 CowData 布局后得到完整文本（`GOING\nFLAT`、`Are you 18 or older?`、`Going Flat is an adult story with explicit content.` 等）。 |
| ① 可见中文回填（4.4.1） | **通过（OCR同位置中英替换）** | 将年龄确认 Label `Are you 18 or older?` 回填为 `[GTBOX-441] 你是否已年满18周岁？`；RapidOCR：基线识别英文（0.90），回填版8帧均识别出 `[GTBOX-441]`（~0.85）与 `你是否已年满18周岁`（0.91）；其余英文说明、Yes/No保持原样。32捕获/32消费、applied1/1、丢包0、存活/干净卸载。 |
| ② **RichTextLabel / Font 探索** | **RichTextLabel 4.4.1 已静态定位/已装/只读观测0命中；Font未做** | 4.4.1 RichTextLabel 仍用直接绑定helper，解出 `add_text` `0x16b6a60`、`append_text` `0x16c53d0`、`set_text` `0x16cd600`，与Label一并安装；真实 GoingFlat启动阶段 `flat_rt_add_calls=0, flat_rt_append_calls=0, flat_rt_set_calls=0`，仅Label32次。未做Font::draw_string*，未在其它游戏验证RichText命中/回填。 |
| ③ **`--map-file` 运行中热重载** | **通过（最终二进制，Mobhent4.7.2真实时钟压力）** | 注入器消费者线程每~100ms轮询 `--map-file` size+mtime，变化后重建映射表并经共享内存 `map_generation` seqlock 发布给正在运行的游戏；DLL无锁快照并校验缓存。实测同轮先旧译后改文件→自动切新译：旧译 `08:00 旧译`×29 + `9月1日 旧日期`×14 =43；新译 `08:00 新译`×22 + `9月1日 新日期`×11=33，总applied76；`map_reload_attempts=1,success=1,errors=0,map_generation=2`；捕获120/120、应用76/76、drop0、坏0、存活/卸载后存活。旧缓冲2个自动归还并释放（`zero_freed=2`），当前2个仍由Label持有（`left_to_engine=2`）。 |

**边界**：本轮使 Label::set_text 跨 **3个精确版本/构建桶**（4.4.1、4.6.0、4.7.2）有真实捕获，4.4.1/4.6.0/4.7.2均有可见中文回填OCR证据。仍不是通用版本支持，未接真实Provider/网络，未做产品接线；热重载只对启动时传入的 `--map-file` 生效，纯 `--map` 不监视，文本覆盖仍仅Label路径。

---

## 1. 产物与哈希

最终二进制（`experimental/godot_bridge/out/`）：

| 文件 | 大小 | SHA-256 |
|---|---:|---|
| `gtbox_godot_bridge.dll` | 26,624 | `8ED1E111E491BFFE35B741B31EE94839305D60D1C79CB27128C047FEAE14AB35` |
| `gtbox_inject64.exe` | 420,352 | `A001E6D2C11808CF4A029CC1DB4D22838FAA7F0EDA8636234703EEEF4001B0B8` |

第三样本：`E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` →外部隔离副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\m5-goingflat\GoingFlat.exe`（682,295,936 B，SHA-256 `6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A`）；APPDATA/LOCALAPPDATA隔离，未修改原件/嵌入PCK。PE AMD64、SizeOfImage `0x5E5A000`（98,934,784 B），两处版本串 `Godot Engine v4.4.1.stable.official`。  
样本较小备选 JustanNPC0.2仅只读版本扫描（`Godot Engine v4.7.stable.official`），未注入/未修改；BDCC3.6.2未做。未复制任何游戏二进制进仓库。

改动：
- `src/bridge.cpp`：新增第6~9槽（4.4.1 RichText add/append/set + Label set），三桶选择（exe名+映像大小+入口原字节），`g_string_abi`（4.4 legacy vs 4.6/4.7），`mobhent/flat_*`统计；映射表seqlock快照、按译文hash校验缓存、热更新旧缓冲retired；共享头version2。
- `src/shm_ring.h`：`GTBOX_SHM_VERSION=2`；头增加 `volatile LONG64 map_generation`，静态尺寸布局更新（仍4096B header）。
- `src/injector.cpp`：map-file size+mtime热监视（~100ms）、重建/验证/共享内存seqlock发布、热重载统计与错误保留旧表；`--map-file`仍启动时初始加载+BOM/注释/格式拒绝。
- `tools/compat-godot-native/verify_bucket.py`：新增 `godot_4_4_1_goingflat_x64`（4入口校验）。
- `tools/compat-godot-native/examples/m5-441-onboard-zh.map`：GoingFlat中文回填映射。
- 证据索引：[evidence/m5](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5)。

`verify_bucket.py` 对 GoingFlat：`bucket=godot_4_4_1_goingflat_x64 known_bucket=True header_matches=True`；Label::set_text `rva=0x1621f90 stolen=17 bytes=4154555756534883ec40488db968090000 matches=True`；RichText三入口均 matches=True。

---

## 2. 第三版本桶：Godot 4.4.1 静态定位与 ABI 差异

### 2.1 定位

PE：`.text` RVA0x1000↔raw0x400，`.rdata` RVA0x4aa0000↔raw0x4a9de00（差0x2200）；`.pdata` raw0x58a1600 size0x1d0a00。
- `.rdata`中 `"set_label_settings"` RVA`0x4d00e2c`、同类 `"set_text"` RVA`0x4d00e1a`；Xref `0x1622e9b/0x1622da3`，同属 `.pdata`函数`0x1622b40..0x1626c6d`（`Label::_bind_methods`）。该版本绑定用helper（rax=成员函数指针，rcx/r9=名称）：
  - `0x1622d57 lea rax,[rip-0xdce]`→**0x1621f90**；`0x1622d85 [rsp+0x40]=rax,[rsp+0x48]=0`（this调整0）；`0x1622d93 call 0x143753370`（构造MethodBind）；`0x1622da3 lea r9 -> "set_text"`；`call 0x142ac0980`（绑定）。
  - `.pdata`函数 **`0x1621f90..0x1622156`** size0x1c6；入口 `push r12,rbp,rdi,rsi,rbx; sub rsp,0x40; lea rdi,[rcx+0x968]; mov rbx,rcx; mov rsi,rdx; ...`，先比较 [this+0x968] 文本；Text偏移 **+0x968**。
  - 前17字节完整无RIP相对：`41 54 55 57 56 53 48 83 ec 40 48 8d b9 68 09 00 00`，搬迁17B。
- **RichTextLabel 4.4.1**：绑定函数 `.pdata` `0x16b94c0..0x16c4fa5`；helper位于`0x1416b7930`（rax=target, rcx=name）：`add_text`目标`0x16b6a60`（入口搬迁19B，`...sub rsp,0x88`），`set_text`目标`0x16cd600`（搬迁19B，入口`push rdi,rsi,rbx; sub rsp,0x20; ...`），`append_text`目标`0x16c53d0`（搬迁19B，`...sub rsp,0x2f8`）；`get_parsed_text`解析到`0x16a6ac0`（未安装）。完整反汇编上下文见 [goingflat-label-binding-context-441.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5/goingflat-label-binding-context-441.txt)、[goingflat-richtext-binding-context-441.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5/goingflat-richtext-binding-context-441.txt)。
- 4.4.1入口字节/地址与4.6/4.7均不同；版本选择仍严格按 exe名`GoingFlat.exe`+映像大小98,934,784+入口字节，不跨桶复用。

### 2.2 4.4 CowData/String ABI 差异与修复（本轮关键阻塞）

- 首轮用4.6/4.7解码器（size在data-16）在GoingFlat上只得到 `ON T/WAIT/GOI/Six /BEF/Are y/Going/Yes, I/No` 等短前缀，而画面OCR显示完整句子。保留为排障证据（外部 `m5-goingflat/evidence/smoke-441`、`baseline-441`，未归档为主证据）。
- 核对公开 Godot `4.4-stable/core/templates/cowdata.h`：4.4布局为 `refcount@base+0, size@base+8, data@base+DATA_OFFSET`，`DATA_OFFSET=16`；而4.6/4.7布局为 `refcount@+0, capacity@+8, size@+16, data@+32`。旧解码器读到的“长度”其实是refcount（3/4/5），所以只取前几码点。
- 修复：`g_string_abi=1`用于4.4桶：解码读 `data-8` size；自建回填String头16B（refcount=1,size含NUL,data=base+16），不写capacity；卸载归还偏移16。4.6/4.7保持abi0/偏移32。修复后同一样本真实输出完整9种非空文本：`ON THE RIG`、`WAITING ON THE PHONE`、`GOING\nFLAT`、`Six months. One phone.`、`BEFORE WE START`、`Are you 18 or older?`、`Going Flat is an adult story with explicit content.`、`Yes, I'm 18 or older`、`No`。

### 2.3 GoingFlat 实机捕获

最终修复解码后的基线轮 `goingflat-441-baseline/injection.json`（外部完整路径 `m5-goingflat/evidence/baseline-441-v2`）：pid51856，bucket `godot_4_4_1_goingflat_x64`，Hook stats `string_abi:1, capture_events:32, flat_label_set_text_calls:32, flat_rt_add_calls:0, flat_rt_append_calls:0, flat_rt_set_calls:0, dropped_full:0, pinned_allocations:0`；32捕获/32消费、alive/unload后存活。RichTextLabel三钩子安装成功但该游戏启动阶段0调用，不能宣称4.4 RichText实机验证；Label是实际路径。

---

## 3. 4.4.1 GoingFlat 可见中文回填 OCR

- 外部映射文件示例 `m5-441-onboard-zh.map`：`Are you 18 or older?=>[GTBOX-441] 你是否已年满18周岁？`。
- `goingflat-441-map-zh/injection.json`（外部 `m5-goingflat/evidence/map-441-zh`）：pid35208，`translation_maps_configured`正确含中文；`ring_produced_captured=32, consumed=32`，`produced_applied=1, consumed=1`，drop/unconsumed/bad/writeerr全0；Hook关键路径均值8.27µs/最大42.0µs；`alive_after_observe=true, unload_worker_clean=true, module_unloaded=true, alive_after_unload=true`。
- `text_applied`：
```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":26,"hook":"Label::set_text","pid":35208,"tid":37924,"tick_ms":92123093,"this":"0x21ED72B8060","arg_object":"0x61FDDFC108","map_index":0,"applied":true,"length":41,"text":"[GTBOX-441] 你是否已年满18周岁？"}
```
- 窗口截图 `563×1011`（竖屏），RapidOCR本地离线，完整记录 [goingflat-441-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5/goingflat-441-ocr.json)：

| 行 | 基线（`goingflat-441-baseline/baseline-window.png`） | 回填后（`goingflat-441-map-zh/f000-00000ms.png` 及f001..f007） |
|---|---|---|
| 年龄确认标题行 | **`Are you i8 or older?`**（OCR把18略误读i8）score0.90 | **`[GTBOX-441]`** score0.85 + **`你是否已年满18周岁`** score0.91（8帧稳定重复，个别score0.84） |
| 其他界面 | `Going Flat`,`BEFORE WE START`,`Going Flat is an adult story with explicit content.`,`Yes, I'm 18 or older`,`No`等 | 这些英文均**仍原样识别**，说明只替换命中的Label，中文由游戏字体正常渲染。 |

原始截图：[基线](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5/goingflat-441-baseline/baseline-window.png)、[回填帧](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m5/goingflat-441-map-zh/f000-00000ms.png)。**结论：4.4.1桶在真实运行的GoingFlat上把屏幕上的英文年龄确认文字替换成中文标记，并由OCR读到；不是仅回执。**

---

## 4. 映射热重载/本地更新（最终二进制）

### 4.1 机制

- 共享内存头升级version2：`map_generation` 起始0（偶）；注入器为唯一写者。发布时 `gen→奇数`，写`maps[]/map_count/translate_enabled`，屏障后 `gen→偶数`。读取端游戏线程 `snapshot_maps` 用seqlock（读gen偶→拷8条→复读同偶）；若遇写入只短暂重试，超过64次本次原样透传不阻塞、不读撕裂表。
- 注入器消费者线程每~100ms `GetFileAttributesExW` 检查每个 `--map-file` 的 size+LastWriteTime；有变化则重新从 CLI映射+当前所有监视文件构建、UTF-8校验（不合法保留旧表计`reload_errors`），有效则 `write_maps_table(...first=false)` 发布新代数并更新 `g_maps_utf8`。热更新仍只本地文件/共享内存，无网络。
- DLL映射缓存：旧实现只按槽缓存会返回过时译文；M5按目标 `to` 的FNV-1a哈希校验。若译文改变，分配新String，旧缓存移入 `g_retired_data[64]`；下次对应Label set_text持有新译文后旧缓冲区只剩桥引用。卸载停止世界阶段归还当前+retired所有桥初始引用：已无引擎引用的直接free，仍被Label持有的留给引擎之后释放。
- 无热更新的 `--map` CLI映射保持静态；没有实现额外命名管道/RPC热更新命令。未测热更新无效文件/超64次替换，不宣称。

### 4.2 同轮旧译→新译真实证据（`mobhent-472-hot-reload`）

- 目标：Mobhent4.7.2（最终 version2 二进制）。外部 `m5-hot-reload-v3/live.map` 初值：
```
# GTBox M5 hot reload
08:00=>08:00 旧译
Monday, 1 September · morning=>9月1日 旧日期
```
运行19秒后由测试host覆写同一文件（UTC8 01:09:49），新值：
```
# GTBox M5 hot reload v2
08:00=>08:00 新译
Monday, 1 September · morning=>9月1日 新日期
```
（归档 `live.initial.map` 与最终 `live.map` 可复核；初始加载编码UTF-8无BOM）。
- `injector.err`: `[injector] map hot reload applied: version=2 maps=2 (attempts=1)`。
- `injection.json`（pid24348）：`map_hot_reload_enabled=true, map_reload_attempts=1, map_reload_success=1, map_reload_errors=0, map_generation=2`；最终 `translation_maps_configured`为两个新译文。捕获120/120、应用76/76、非空97/唯一22；`dropped_full=0, unconsumed=0, bad=0, write_errors=0`；Hook关键路径均值18.59µs/最大160.7µs；`alive_after_observe=true, unload_worker_clean=true, module_unloaded=true, alive_after_unload=true`。
- `capture.jsonl` 逐事件顺序：
  - `08:00 旧译`：**29次**，seq32..127，首tick94088796，末tick94101984；
  - `9月1日 旧日期`：**14次**，seq43..129，首tick94088812，末tick94101984；
  - 随后 **第一次新译** `08:00 新译` seq131 tick94102984；`9月1日 新日期` seq135 tick94102984；
  - `08:00 新译`：**22次**，seq131..193，末tick94112984；
  - `9月1日 新日期`：**11次**，seq135..195，末tick94112984。
  - 即旧译43次→改文件→下一轮时钟更新即变成新译共33次，**同进程同轮真实切换**，不需要重启游戏。
- `hook_stats`（pid24348）：`pinned_allocations:4, pinned_reuses:72, pinned_release_decremented:4, pinned_release_zero_freed:2, pinned_release_left_to_engine:2`。解释：初始2缓冲区、热更新后新2缓冲区共分配4；76应用=4首次分配+72复用；卸载时2个旧retired缓冲已无Label引用，桥减到0并free；当前2个新缓冲仍被Label持有，桥减后余1交引擎。证明热更新旧缓冲被正确回收，而非无界增长。

---

## 5. 未完成/风险边界

1. **三桶但非通用**：仅4.4.1 GoingFlat、4.6.0 pone、4.7.2 Mobhent精确哈希/入口字节。未做BDCC3.6.2（Godot3 ABI更不同）、JustanNPC只有只读版本扫描，不声称支持。其他构建/优化可能不匹配。
2. **仅Label::set_text实际生效**：GoingFlat4.4.1的RichText三钩子仅“静态定位+成功安装+只读0命中”，未证明RichText捕获/回填；4.7.2 RichText闭包注册未解；Font::draw_string*未定位/未hook。Mobhent/GoingFlat部分英文按钮由非Label控件绘制，本轮未覆盖。
3. **4.4旧String ABI手动布局**：回填成功/OCR/卸载存活，但只命中1次；旧布局无capacity字段，回退还依赖refcount原子语义；新4.4.1证据轮早于最终热重载代码版本（同ABI代码），最终二进制只重新实测了4.7.2热更新；未重跑4.4.1/4.6.0全回归。最终二进制哈希已列，下一轮应补三桶回归矩阵。
4. **热更新边界**：仅监视 `--map-file`，轮询~100ms依赖文件mtime/大小变化；不响应文件内容变化但mtime/size不变的极端写入；无效文件保留旧表未实测；热更新测试只更新两次值、未满64 retired/数十次更新压力；seqlock快照重试未做高并发统计。`--map` CLI不热更。
5. **仍是实验线程方案**：CREATE_SUSPENDED安装、SuspendThread卸载（GoingFlat约51~52线程，Mobhent约70）；未做产品化Godot主线程派发/签名/杀软/受保护进程/长稳FPS。未接真实Provider/产品UI，未commit/push。
6. **截图/OCR**：RapidOCR仅本地离线取证依赖；GoingFlat竖屏截图564x1011，另有并行窗口曾抢占前台所以只用仍显示目标游戏的帧。结果受OCR字形误读影响，但替换前后同区文字差异明确。

## 6. 下一步建议

1. 三桶回归矩阵/自动测试；将最终热重载二进制重跑GoingFlat和pone映射与卸载；补Font::draw_string*只读观测以覆盖非Label按钮（先4.6/4.4公开绑定定位+ABI探针），再做RichText4.4测试工程命中验证；不继续盲扩未知版本。
2. 热更新工程化：可加入明确的 `updated_tick/generation/applied_generation` 回执，无效文件错误可观测，retired溢出诊断，多文件原子替换；再设计供GTBox宿主调用的稳定helper/API（启动/注入/安装映射/热更新/停用/回读状态），仍保留实验开关。
3. 产品化生命周期：引擎String语义/内存压力硬化，主线程安全派发替代SuspendThread，本地假Provider→真实本地翻译服务（仅回环）与用户显式授权/回退；本轮不做。

## 7. 证据索引（`tools/compat-godot-native/evidence/m5/`）

| 路径 | 用途 |
|---|---|
| `goingflat-441-baseline/` | 4.4.1修复ABI后的纯捕获：32/32、完整9种非空文本、报告/回执/摘要；`baseline-window.png`基线截图 |
| `goingflat-441-map-zh/` | 4.4.1 Age gate中文回填：32捕获+1应用、报告/回执/摘要、f000/f004截图、RapidOCR文字框JSON |
| `goingflat-441-ocr.json` | 基线+回填OCR合并（英文→中文标记证据） |
| `goingflat-label-binding-context-441.txt`、`goingflat-richtext-binding-context-441.txt` | 4.4.1静态绑定反汇编锚点 |
| `mobhent-472-hot-reload/` | 最终二进制热重载v3：旧译切换新译的120捕获+76应用原回执、报告、injector.err、初始/最终映射文件 |

示例复跑（文件热重载：运行中覆写live.map，约100ms后消费者线程发布）：
```powershell
& "$out\gtbox_inject64.exe" --exe "$env:GTBOX_M4_MOBHENT\Mobhent.exe" --dll "$out\gtbox_godot_bridge.dll" `
  --receipt "$ev\receipt.jsonl" --capture "$ev\capture.jsonl" --report "$ev\injection.json" `
  --observe-ms 30000 --suspended-inject --graceful-unload --map-file "$ev\live.map" `
  --args "--windowed --resolution 1024x576" --env "APPDATA=$base\appdata" --env "LOCALAPPDATA=$base\localappdata"
# 游戏开始输出译文后，由host本地覆写 $ev\live.map（UTF-8，原文=>新译文），再观察 text_applied 变为新译文。
```

> 所有结论限于上述单机离线副本、列明时间/次数/版本；未实测项不宣称完成。
