# GTBox Godot 原生桥 POC M3 报告：本地异步通道 + 安全安装/卸载 + 最小 Label 译文回填（2026-12-21）

> 任务：`task-78`（子智能体 `godot-native-bridge-dev`）。承接 `task-76` 的 M1/M2（见 [阶段报告](godot-native-bridge-poc-2026-12-21.md)）。作用域仅 `experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告；未改主产品/默认构建/版本/原件/真实用户数据，未 commit/push/Release/签名，未复制商业或 GPL 代码，未上传数据。实验仍只在隔离 `pone.exe` 4.6.0 x64 单机离线副本上。

## 0. 结论先行

| M3 目标 | 状态 | 实测依据 |
|---|---|---|
| ① 游戏线程不阻塞的本地异步通道，独立线程/注入器读取、不丢回执 | **通过（本地共享内存环形槽）** | 游戏线程只做 CAS 占槽 + 拷贝 + 发布 seq；注入器独立 `std::thread` 轮询消费写 JSONL。纯捕获 182 产生/182 消费；30 秒连续运行并 18 次点击 UI：185 产生/185 消费，`dropped_full=0`、`unconsumed=0`、`bad=0`、`write_errors=0`，游戏持续存活。均值约 8.20 µs、最大 108.4 µs（仅 Hook 关键路径，不含原函数）。 |
| ② 主线程安全安装/卸载 | **通过（暂停主线程装钩、停止世界恢复；非长期产品化方案）** | `CREATE_SUSPENDED` → 远程加载 DLL → 等回执 `hooks_installed` → `ResumeThread`（报告 `hooks_bootstrap_seen_before_resume=true`、`resume_previous_suspend_count=1`）；卸载先等 detour 活动计数归零，再挂起目标其余 54 个线程复核，恢复原入口字节后恢复线程，再 `FreeLibrary`；`module_unloaded=true`、`alive_after_unload=true`。 |
| ③④ 最小 `Label::set_text` 英文→中文回填闭环 + 真实画面验证 | **通过（内置假翻译映射，自动设置项 `Auto→自动档`）** | 无映射基线 vs 映射后相同阶段截图：RapidOCR 基线识别 `Auto`（置信度 0.77，框 `[881,195,954,221]`），映射后**同一位置识别为 `自动档`**（0.73，框 `[871,194,963,229]`）；`Slow/Slow+/Med./.../hide` 均保持原样；像素差分在该标签矩形内稳定 1813 像素变化（bbox `[875,194,958,225]`）。回执 `text_applied` 1 条：`Auto → 自动档`，进程持续运行、卸载存活。 |
| 附：真实对白对象级中文替换 | **已达对象回填，未完成画面可见性确证** | 对白原文映射为 `[GTBOX-ZH] 啊，我真希望你还留了些精力来应付第二轮呢，亲爱的！`，`text_applied` 1 条（seq134, length=86 UTF-8）；测试期间进程存活、卸载正常。本地 OCR 在对应帧未定位到对白 UI 区域，故**不声称画面已显示该中文对白**；可见回填证据是 `Auto→自动档`。 |

**边界一句话**：这不是接真实翻译 Provider 的实时字幕产品，而是已实证的“自研 DLL 在真实 Godot 4.6 游戏线程观测 `Label::set_text` → 无文件 I/O 写入自有共享内存环 → 注入器独立线程回读 JSONL；命中内置假翻译时，用自建合法 Godot `String` 替换本次调用参数 → 真实画面由 Auto 变成自动档且游戏不崩、可安全卸载”。RichTextLabel 三钩子本轮仍安装但该样本不调用；Font 绘制未做。

---

## 1. 代码/产物与版本

| 路径 | M3 变化 |
|---|---|
| [src/shm_ring.h](../../experimental/godot_bridge/src/shm_ring.h) | **新增**：GTBox 自有共享内存头/槽/映射配置布局（magic `GTB3`, version1, slots1024, slot 576 B, header4096 B, mapping8×400 B, 总映射 1 MiB） |
| [src/bridge.cpp](../../experimental/godot_bridge/src/bridge.cpp) | 移除游戏线程写 JSONL；改为 SHM 无锁有界槽；保留四入口校验/跳板；新增 UTF-8/UTF-32 编解码、自建 pinned Godot String、共享配置映射、QPC 关键路径计时、活动 detour 全程计数、卸载时冻结其它线程+复核；`g_in_hook` 覆盖整个 detour（含原函数执行期间） |
| [src/injector.cpp](../../experimental/godot_bridge/src/injector.cpp) | 创建/初始化共享内存与映射配置；独立消费者线程异步写 `text_captured`/`text_applied` JSONL；`--suspended-inject`/`CREATE_SUSPENDED` 启动时序；`--map "原文=>译文"`；报告新增通道/丢包/延迟/QPC/恢复统计 |
| [src/host_stub.cpp](../../experimental/godot_bridge/src/host_stub.cpp)、[build.ps1](../../experimental/godot_bridge/build.ps1) | 沿用；新版无害宿主生命周期自测通过 |
| [tools/compat-godot-native/analyze_capture.py](../../tools/compat-godot-native/analyze_capture.py) | 兼容 `text_captured` + `text_applied`，汇总映射应用事件 |
| [tools/compat-godot-native/sample_window.py](../../tools/compat-godot-native/sample_window.py) | **新增**：隔离实验窗口前台定时截帧（之后用本地 OCR 比对），仅取证 |
| [tools/compat-godot-native/evidence/m3/](../../tools/compat-godot-native/evidence/m3/) | 本轮原始报告/回执/捕获/截帧/OCR 汇总/像素差分 |

最终自编二进制（均在 `experimental/godot_bridge/out/`，非产品发布物）：

| 文件 | 大小（字节） | SHA-256 |
|---|---:|---|
| `gtbox_godot_bridge.dll` | 22,528 | `B4C6E10AB2A41DEBE1AAAD528BBEEBB588CD332E3AA07C6E7B964D23F6EC709D` |
| `gtbox_inject64.exe` | 404,480 | `487A49508AFB0A2CEA2DE696090BB74E8E4B6B3B32CAC69205D83911EA9970AE` |

样本仍为隔离副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\poc-pone\pone.exe`（Godot 4.6.0 x64 release，SHA-256 `5DC964CB…718BB8`）；`verify_bucket.py` 四入口字节校验通过。编译器为本机已有 llvm-mingw clang++；最终构建 exit0、无警告。未新增任何运行时第三方依赖；RapidOCR 只为离线取证临时安装，不是产品/桥依赖。

---

## 2. ① 本地异步通道（共享内存无锁环）

### 2.1 设计

- **不是网络服务**：注入器 `CreateFileMappingW(INVALID_HANDLE_VALUE, PAGE_READWRITE, …, "Local\\GTBoxGodotBridge_<injectorpid>_<tick>")` 创建匿名后备的本地命名共享内存（仅当前会话、随机后缀），`MapViewOfFile` 1 MiB；环境变量 `GTBOX_GODOT_SHM` 把名字交给自研 DLL，DLL `OpenFileMappingW`/`MapViewOfFile` 映射同一对象。不发外网、不监听端口。
- 头部 `GtRingHeader`：`magic=0x33425447('GTB3')`、version1、slot_count1024、header_size4096、`head/tail`、produced_captured/applied、dropped_full、translate_enabled、QPC统计、8 条映射 `{enabled,from_len,to_len,from[128],to[256]}` UTF-8。槽 `GtSlot` 576 B：`seq/type/length/tick_ms/pid/tid/map_index/flags(object等)/object/arg_object/text[512]`。注入器与 DLL 共用 `src/shm_ring.h`，`static_assert` 锁定大小。
- **生产端（游戏线程）**：`publish_slot` 对 `tail` CAS 占位（同时检查 `tail-head<1024`，满则只 `dropped_full++` 返回，不等待）；等槽 `seq==pos`（由队列不变式应立即可见）；填槽、拷贝 UTF-8；`InterlockedExchange64(&seq,pos+1)` 发布；仅原子递增计数。**无 CreateFile/WriteFile、无锁等待、无堆分配（未命中映射时）、无系统调用（除 GetTickCount64/GetCurrentProcessId/GetCurrentThreadId 的可内联读取）**。若未来多线程同时进入，槽位由 MPMC 序号协议隔离；本轮观察全为同一游戏线程。
- **消费端（注入器进程独立线程）**：`std::thread consumer_loop` 每约 1 ms `drain_ring_once`：读取预期 `pos=head`，若 `slot.seq==pos+1` 则拷贝槽内容、组 JSON 行写本地文件、释放槽 `seq=pos+1024`、`InterlockedIncrement64(&head)`；重复直到无新槽。退出前 `stop=true` 后最后 `drain_ring_once` 再 join，`FlushFileBuffers`。`ring_unconsumed=tail-head` 应为0。
- 事件：
  - `text_captured`：原 `Label::set_text` 的原文，字段 `channel:"shm_ring",seq,hook,pid,tid,tick_ms,this,arg_object,length(UTF-8字节),text`。
  - `text_applied`：命中映射时追加一条，`map_index`、`applied:true`、`text` 为译文；原文 `text_captured` 仍保留在前一 seq。示例见 §5。
- **可选开关/回退**：不传 `--map` 时 `translate_enabled=0`，所有调用原样传原参数，仅捕获；传 `--map "from=>to"`（最多8条）才在共享内存配置段预装硬编码假翻译。未做任何真实 Provider/网络请求。

### 2.2 实测结果（异步/不丢）

| 运行（证据目录在 `tools/.../evidence/m3/`） | 时长/操作 | 捕获产生=消费 | 应用产生 | dropped_full | unconsumed/bad/write_errors | Hook关键路径均值/最大 | 消费者最大读取延迟 | 结果 |
|---|---|---:|---:|---:|---|---:|---:|---|
| [smoke-capture](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/smoke-capture/injection.json) `pid22032` | 10 s 静置（含启动 182 次调用） | 182=182 | 0 | 0 | 0/0/0 | 8.43 µs / 92.5 µs | 16 ms | alive；卸载后存活 |
| [soak-30s](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/soak-30s/injection.json) `pid28740` | **30 s**，进入设置界面后连续 **18 次**点击不同 UI 按钮（每秒约3次）+ 3 张截屏 | **185=185** | 0 | 0 | 0/0/0 | **8.20 µs / 108.4 µs** | **15 ms** | 游戏持续响应/存活；卸载后存活；新捕获 `Toggle auto-advance`×3 等 |
| [baseline](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/baseline/injection.json) `pid2236` | 23 s 观察+定时截帧，无映射（回退原文） | 182=182 | 0 | 0 | 0/0/0 | 8.07 µs / 92.6 µs | 16 ms | 存活/卸载后存活；OCR见 Auto 原文 |
| [map-auto-zh](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/injection.json) `pid29188` | 15 s，映射 `Auto→自动档` | 182=182 | **1** | 0 | 0/0/0 | 14.21 µs / 381.0 µs | 16 ms | 存活/卸载后存活；画面中文见 §4 |
| [map-dialogue-zh](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-dialogue-zh/injection.json) `pid23992` | 23 s，映射真实对白→中文标记 | 182=182 | **1** | 0 | 0/0/0 | 8.03 µs / 91.5 µs | 16 ms | 存活/卸载后存活；对象回填见 §5 |

- `hook_path_*` 由 DLL 内部 `QueryPerformanceCounter` 测 `capture_prepare`（解码原文、UTF8 编码、环形发布、可选映射/自建 String、计时），**不包含原 `Label::set_text` 执行时间**；QPC 频率实测 10,000,000。映射轮最大 381 µs 含首次 `calloc`/构造；均值略高只在该轮。它不是完整帧耗时；本轮没有用 ETW/帧时间 API 测 FPS，不声称精确帧率无抖动。
- `soak-30s/receipt.jsonl` 的 `hook_stats` 原文含：`capture_events:185, shm_attached:1, produced_applied:0, dropped_full:0, qpc_total:15162, qpc_max:1084, qpc_samples:185, label_set_text_calls:185`；`soak-30s/capture.jsonl` 185 行、输出汇总 `unique=45`。`before-input.png`、`after-8.png`、`after-17.png` 留存；连续 30 秒游戏未退出、截屏/输入正常、卸载正常。
- 原因是旧版在游戏线程每事件 `CreateFile+WriteFile+CloseFile`；新版该路径已删除，Hook 路径没有文件 API。消费者是独立线程，不在游戏线程组内。

---

## 3. ② 主线程安全的安装/卸载

### 3.1 安装（先冻结主线程，后让游戏跑）

1. 注入器解析 `--capture/--map` 后先创建并初始化共享内存/映射，再 `CreateProcessW(..., CREATE_UNICODE_ENVIRONMENT | CREATE_SUSPENDED, ...)`。目标主线程在创建后处于挂起状态，尚未执行游戏代码/初始化 RichTextLabel/Label。
2. `OpenProcess` → 写 DLL 路径 → `CreateRemoteThread(LoadLibraryW)`。DLL 工作线程执行环境记录、入口字节只读校验和四钩子安装，并写 `hooks_installed`。
3. 注入器轮询 receipt 等 `hooks_installed` 或 `hooks_skipped`（最多6秒）；即使失败/超时也恢复主线程以免挂死。所有成功轮次报告：`hooks_bootstrap_seen_before_resume=true`、`primary_thread_resumed=true`、`resume_previous_suspend_count=1`（此前挂起计数为1，ResumeThread 递减并恢复运行）。
4. 随后才让游戏执行从入口到 UI 初始化；观测/回填均发生在游戏自己的 `Label::set_text` 调用线程（`tid` 见捕获事件，各进程值不同；同轮全部事件同一游戏线程）。

**安全论证**：安装发生在任何游戏代码能执行目标函数之前，因此不存在“主线程正在执行/即将执行入口而我方正改字节”的竞争；这是暂停主线程装钩的验证型方案，不是将安装任务投递到 Godot 主线程消息队列，也未尝试在线热插拔。旧的非挂起 `--early-inject` 仍保留但本轮证明不使用它。

### 3.2 卸载（等 detour 完全退出 + 停止世界复核）

- 替换入口每个 Hook：进入即 `InterlockedIncrement(&g_in_hook)`，执行 `capture_prepare` 并调用原 trampoline，**原函数返回后才 decrement**。因此 `g_in_hook>0` 不仅覆盖捕获代码，也覆盖线程仍在原函数体内、返回地址位于我方 DLL 的整个期间；避免旧版只保护捕获段、原函数执行中 DLL 被卸的隐患。
- `GodotBridgeRequestUnload`（远程线程）调用 `uninstall_all_hooks()`：先轮询等 `g_in_hook==0`（最多500 ms）；再 `CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD)` 枚举同 PID 其它线程（跳过当前卸载线程），`OpenThread`+`SuspendThread`；挂起后复核 `g_in_hook==0` 才继续，否则全部恢复、Sleep1ms 重试（最多50次）。成功后逐个 `VirtualProtect` 恢复14/19字节原始入口、`FlushInstructionCache`、恢复保护，再 `ResumeThread` 全部并关闭句柄；然后通知 DLL 工作线程写 `hook_stats` 停止。若无法 quiesce 返回 FALSE、保持模块不卸（fail-closed）。
- 实测 `hook_stats` 含 `restore_threads_suspended:54, restore_quiesce_attempts:1, hooks_installed:0`；随后注入器远程 `FreeLibrary` 退出码1，Toolhelp 快照确认模块消失，`alive_after_unload=true`；正常轮 `terminated_by_test_harness=true` 是确认存活后的测试器清理。`dll_detached` 最后写入。
- 证据：[map-auto-zh/receipt.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/receipt.jsonl)、[soak-30s/receipt.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/soak-30s/receipt.jsonl)、各 `injection.json`。

**限制**：SuspendThread 全进程暂停是一种取证/实验级停止世界，暂停时长未做硬实时预算，也没在游戏高负载/多人线程高峰压测；不是产品最终方案。产品化应改为 Godot 主线程消息泵/任务队列执行安装与停用，并保留安全超时/降级，不在任意热路径上强行 overhaul。

---

## 4. ③④ 最小 Label 回填闭环与真实画面/OCR证据

### 4.1 回填实现（仅在命中映射时）

- 原始参数 `const String&` (`rdx`) 永不修改。`capture_prepare` 先捕获原文环形发布；若 `translate_enabled` 且某条 `from` UTF-8 与原文完全相等，则将该条 `to` UTF-8 解码成 UTF-32，调用 `make_pinned_godot_string_utf8`：
  - 实测 Godot 4.6 `String` 对象首 qword 为 `CowData<char32_t>::_ptr`；指针头部 `[ptr-32]=refcount,[ptr-24]=capacity,[ptr-16]=size(含末尾 NUL),[ptr-8]=padding,[ptr]=char32_t[]`。例：`hide` 原始头 `refcount=3,capacity=6,size=5,data=h i d e \0`。
  - `calloc(1,32+(count+2)*4)`；写 `refcount=1, capacity=count+2, size=count+1`；复制 UTF-32码点并写 NUL；返回数据指针。不使用任何引擎私有写屏障或改原对象。
  - 替换入口在栈上有 `ULONG_PTR custom = data_ptr;`，调用原跳板时 `rdx = &custom`（即指向值为数据指针的临时 String 对象）。原 `Label::set_text` 的 `text = p_string` 会对 `refcount` 原子增到2并持有；渲染读取 UTF-32数据。
  - 依据公开源码：Godot release 下 `Memory::alloc_static(p_bytes,false)` 就是 `malloc`；`CowData` 释放通过 `free(ptr-32)`。我方使用 UCRT `calloc` 分配相同布局/相同进程堆；引擎现有引用计数逻辑可直接管理。**POC 故意保留初始引用不 decrement（pinned），使每个成功命中的映射有约数百字节常驻开销**，避免自建对象析构/清理路径；本轮每轮只命中1次，未做高频重复回填内存压力。下一轮应改用引擎 `String::utf8/append_utf32` API构造与正常释放。
- `text_applied` 在调用原函数前发布到环；随后原函数完成重绘，画面更新。若不命中映射，`custom=0`，原样传原始 `arg`，与 M2 观测模式一致（基线运行验证）。

### 4.2 最终视觉证据：`Auto → 自动档`

- 映射配置（`map-auto-zh/injection.json`）：`{"from":"Auto","to":"自动档"}`，`translation_maps_enabled=true`；`text_applied` 原始记录：

```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":30,"hook":"Label::set_text","pid":29188,"tid":27264,"tick_ms":33442640,"this":"0x25386C89310","arg_object":"0x6C30FFE518","map_index":0,"applied":true,"length":9,"text":"自动档"}
```

- 设置界面自动档位标签位于游戏窗口右上约 x881–954,y195–221。两次独立运行均采用相同启动参数 `--windowed --resolution 1024x576`、同样 `--suspended-inject` 时序、同脚本每300ms前台截屏；第一次不传 `--map`（[baseline](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/baseline)），第二次 `--map "Auto=>自动档"`（[map-auto-zh](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh)）。
- 本地 **RapidOCR**（仅离线取证；见 `m3/ocr-rapidocr.json`）对 f006/f012/f015 三帧结果一致：

| 标签区域 | 基线帧 `f006-01800ms.png` | 回填帧 `f006-01800ms.png` |
|---|---|---|
| 原 Auto 位置 | **`Auto`**，score 0.7697，box `[881,195,954,221]` | **`自动档`**，score 0.7343，box `[871,194,963,229]` |
| 其余同屏 UI | `Slow, Slow+, Med., Med.+, Fast, Fast+, hide`（另窗口标题 `Pone`） | **文字均原样保持**：`Slow, Slow+, Med., Med.+, Fast, Fast+, hide`（仅部分 OCR score 轻微波动） |

基线/回填原图：[baseline/frames-f006-01800ms.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/baseline/frames-f006-01800ms.png)、[map-auto-zh/frames-f006-01800ms.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/frames-f006-01800ms.png)；其余帧 f012/f015 同样结果。**画面确凿可见：原来的英文 Auto 已实际变成中文自动档，且中文字形被渲染并被 OCR 认出，说明该游戏自带字体可显示本轮中文，无需额外字体覆盖。**

- 像素差分佐证（`m3/auto-region-diff.json`）：限定原标签区域 x850..1010,y170..245，阈值15时三帧均有 **1813 个像素**稳定变化，变化 bbox `[875,194,958,225]`，正覆盖 OCR 框；其他文本位置未替换。两次独立运行背景动画会带来少量全屏差异（3548–5058/639600像素），故用 OCR + 区域差分组合，而非仅凭总像素差。
- 运行存活：该轮 15s，`ring_produced_captured=182, ring_consumed_captured=182, ring_produced_applied=1, ring_consumed_applied=1, dropped_full=0, unconsumed=0`；`alive_after_observe=true, unload_worker_clean=true, module_unloaded=true, alive_after_unload=true`。
- 证据原始：[capture.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/capture.jsonl)、[injection.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/injection.json)、[summary.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/map-auto-zh/summary.json)、[OCR JSON](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3/ocr-rapidocr.json)。注：此前 `m3-map-auto` 的无害 ASCII 标记 `[GTBox] AutoOK` 也完成 `applied=1` 且游戏存活，未归档到本目录。

### 4.3 真实对白对象级中文替换（未声称画面可见）

- 对白原文：`Ah, I do hope you saved some energy for round two, dear!`（捕获 length56 UTF-8字节，`this=Label实例`）。
- 映射：`[GTBOX-ZH] 啊，我真希望你还留了些精力来应付第二轮呢，亲爱的！`。`map-dialogue-zh/capture.jsonl` 原文 `text_captured seq133` 仍存在，随后：

```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":134,"hook":"Label::set_text","pid":23992,"tid":28016,"tick_ms":32845437,"this":"0x286BA81E4F0","arg_object":"0xA2D19FE788","map_index":0,"applied":true,"length":86,"text":"[GTBOX-ZH] 啊，我真希望你还留了些精力来应付第二轮呢，亲爱的！"}
```

- 该轮 23s，182 capture/consumed、applied1/consumed1、drop0、alive true、卸载正常。**证据仅到对象级调用替换+进程稳定；** RapidOCR/Windows OCR 在截帧未识别到该对白文本位置（该 Label 可能在本轮 UI 状态中不可见/非最终绘制路径），所以不把该条当作画面成功证据；真实画面成功证据是 §4.2 的 `自动档`。这也提示后续应对对白实际可见性/绘制时机单独验证。

---

## 5. M3 证据索引

所有归档位于 [tools/compat-godot-native/evidence/m3](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m3)：

| 路径 | 内容 |
|---|---|
| `selftest/injection.json` | 新版 DLL 在无害 `host_stub.exe` 上模块加载/探针/卸载存活 |
| `smoke-capture/` | 纯异步捕获 182=182；`injection.json`(含SHM/性能/延迟)、`receipt.jsonl`(hook_stats)、`capture.jsonl`、`summary.json` |
| `soak-30s/` | 30s+18次UI点击：185=185、unique45；报告/原始回执/捕获/3张截屏 |
| `baseline/` | 无映射原文基线 182=182、自动标签 OCR `Auto` 的 f006 截图与报告 |
| `map-auto-zh/` | 可见回填 `Auto→自动档`：报告、接收/应用回执、3张截图；OCR `自动档` |
| `map-dialogue-zh/` | 真实对白中文对象替换 applied1 的报告/回执/捕获；不声称画面 |
| `ocr-rapidocr.json` | baseline/mapped_auto/mapped_dialogue 各3帧 OCR文字+score+box（本地离线推理） |
| `auto-region-diff.json` | 三次帧在 Auto 标签区域的像素差分：1813像素、bbox |

复现命令（示意，`$root` 为仓库根目录；`--observe-ms`/输入可按需）：

```powershell
$out = "$root\experimental\godot_bridge\out"
$base = "E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native"
& "$out\gtbox_inject64.exe" --exe "$base\poc-pone\pone.exe" --dll "$out\gtbox_godot_bridge.dll" `
  --receipt "$base\evidence\rerun\receipt.jsonl" --capture "$base\evidence\rerun\capture.jsonl" `
  --report "$base\evidence\rerun\injection.json" --observe-ms 15000 `
  --suspended-inject --graceful-unload --map "Auto=>自动档" `
  --args "--windowed --resolution 1024x576" `
  --env "APPDATA=$base\appdata" --env "LOCALAPPDATA=$base\localappdata"
```

`RapidOCR` 仅用于离线读取截图（`pip install rapidocr_onnxruntime` 到分析 Python，非桥构建/产品运行依赖；证据推理未上传图像）。`sample_window.py <pid> <framesdir> 16 300 --activate` 可在注入器观察窗口内截帧；注入器 `--report`/`capture.jsonl` 为运行时事实来源。

---

## 6. 未解决风险与明确未宣称项

1. **仍单版本单样本**：`pone.exe` Godot4.6.0 x64 release SHA-256 `5DC9…`，四入口 RVA/字节硬编码；其他版本需重新定位并校验，未知桶 fail-closed。`RichTextLabel` 三钩子本轮0命中（样本走Label），未验证其它游戏。
2. **假翻译映射为静态硬编码**：`--map` 由注入器启动前写入共享内存配置表，最多8条、`from<=127B`、`to<=255B`，精确字节匹配；不是在线 RPC/真实 Provider/异步翻译结果回传。所谓“闭环”=捕获→本地共享内存通道→内置映射命中→真实 Label 文本替换→画面可见；未接 H2/网络/术语/重试/缓存。
3. **回填仅 `Label::set_text` 这一路径**：自定义绘制/Font::draw_string/逐字显示绕过 setter、RichText、Button、LineEdit 等都未验证。`Auto` 是可见 UI 文本；真实对白替换对象层面成功但画面可见性未确证。
4. **自建 Godot String 的分配/生命周期为 POC 级**：依赖实测 CowData 布局/引擎 release malloc/free兼容及固定 pinned 初始引用；每次命中映射故意泄漏小缓冲区，未做多标签/多次/长文本/高并发/退出时释放压力；字号/自动换行/按钮宽度/富文本/BBCode/颜色标签等均未处理（Auto→自动档更宽，OCR仍正常，但布局变化未专门评估）。生产需改用引擎自身字符串构造/赋值 API 或完整托管引用计数并长稳验证。
5. **线程方案是实验级**：安装靠 `CREATE_SUSPENDED`，卸载靠 `SuspendThread` 其它54线程；未量化暂停时长，未在高负载/大量线程/反作弊环境验证；不是产品集成方案。没有实现 Godot 主循环消息派发；不对受保护进程使用。
6. **未测 FPS/逐帧抖动**：已测 Hook 内部关键路径 QPC 约 8–14µs均值、最大108–381µs（映射分配轮峰值381µs），独立消费者最多滞后16ms，30s内响应点击/截屏/存活；不足以声称任何机器/任何负载下绝对不卡顿。需 FrameTime/ETW/长时间多场景（存档、切换、退出重进）测试。
7. **文本容量/编码**：原文解码最多512码点，环形槽 UTF-8最多511字节（超出截断可能影响映射）；映射仅精确 UTF-8匹配；JSONL 由消费者写。本轮所有182/185事件无丢/无坏/写错误0，未做满环背压/消费者暂停故障注入；满环设计为丢新事件并计数，不阻塞游戏。
8. **未改主产品**：没有把原生桥接入 GTBox UI/启动器/Provider/默认构建/安装器；无 commit/push/Release/签名。RC/集成门禁前仍需签名、用户显式开关、受保护进程拒绝、长稳、回滚与产品 UI 状态回执。

## 7. 下一步建议（按优先级）

1. **把回填从固定 pinned 改为引擎 String 构造/正常释放**：定位并调用 `String::append_utf32`/`String::utf8`（公开 API）或安全引用计数策略；加多次替换/多标签/自动换行与内存泄漏测试；补对白可见性截图/OCR，加固文本长度/溢出。
2. **真实本地 Provider 通道**：在现有仅本地内存通道外增加可选 `127.0.0.1` 回环（GTBox 现有本地翻译服务/假 Provider），随机令牌/长度上限/超时/取消；游戏线程只发布事件并原样显示原文，后台线程读环、去重缓存、请求翻译，结果仅作为映射表数据回写；下一帧 Label setter 命中时替换；离线预热/命中率/回退原文字状态机。
3. **主线程安全产品化**：以 Godot 主线程消息泵/任务队列替代全进程 SuspendThread 和早期挂起注入；在真实 UI 负载下测暂停/恢复耗时与崩溃率；继续入口字节/签名校验 fail-closed。
4. **覆盖扩展**：按需加入 Font::draw_string* 观测/overlay 或 Label 绘制层兜底，验证 RichTextLabel 样本，扩充版本桶与测试工程，保留非注入 PCK/OCR 回退。
5. **证据硬化**：加入自动集成测试（产生/消费/丢包/写错/QPC/OCR/截图差异）及长时间运行；本轮仅要求 POC，先保持实验目录，不扩产品功能。
