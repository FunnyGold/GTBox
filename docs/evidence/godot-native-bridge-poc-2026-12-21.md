# GTBox Godot 4.6 原生桥 POC 阶段报告（2026-12-21）

> 任务：`task-76`（子智能体 `godot-native-bridge-dev`）。范围仅为隔离真实单机样本上的 clean-room 可行性验证；**不改主产品/默认构建/版本，不 commit/push/Release/签名，不联网上传，不碰原游戏数据、联机、反作弊、DRM/反规避或加密绕过**。
>
> 本轮只新增/修改：`experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告。实验运行副本与回执原件在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\`（仓库外）。

## 0. 结论先行

| 里程碑 | 状态 | 证据 |
|---|---|---|
| **M1 自研 x64 注入器加载自研 DLL、回调、回执、正常卸载、样本存活** | **通过** | 真实 Godot 4.6.0 `pone.exe` 副本；`CreateRemoteThread(LoadLibraryW)` 成功；DLL 在独立工作线程写回执；远程调用导出探针返回 1；请求卸载+`FreeLibrary` 后模块消失、进程存活。[里程碑1原始注入报告](../../tools/compat-godot-native/evidence/milestone1/injection.json)、[回执](../../tools/compat-godot-native/evidence/milestone1/receipt.jsonl) |
| **M2 在真实 Godot 4.6 x64 上定位并安装自研 detour，捕获真实游戏文本** | **通过（观测模式）** | 静态从 `ClassDB::bind_method` 绑定点定位 `Label::set_text` RVA `0x170be30` 及 RichTextLabel 三个入口；实机安装四钩子；**`Label::set_text` 命中 182 次**，182/182 可读，100 条非空、44 种唯一文本，含真实对白 **“Ah, I do hope you saved some energy for round two, dear!”** 与多行角色状态文本。[最终回执](../../tools/compat-godot-native/evidence/final-capture/capture.jsonl)、[汇总](../../tools/compat-godot-native/evidence/final-capture/summary.json) |
| **M3 回传通道/回填** | **未完成** | 当前只有进程内同步写本地 JSONL 回执；**尚未实现** 127.0.0.1 回环或共享内存异步通道，也未做译文回填/字体。捕获原文是只读观测，原函数无条件收到原始参数。下一步见 §7。 |

**一句话**：不是“仅仅注入成功”，而是已在真实 Godot 4.6.0 样本上由自研 DLL 成功挂住 `Label::set_text` 并抓到真实对白与 UI 文本；但该样本没有走 RichTextLabel 路径，且尚未完成实时 IPC、译文替换和中文字体。**不能把本轮结果表述为“翻译注入已生效”。**

---

## 1. 样本、隔离与合规边界

### 1.1 隔离副本与哈希

从已有兼容样本目录复制到**独立实验目录** `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\poc-pone\`，未与 `godot-compat-dev` 共用运行目录，未写原件。

| 文件 | 大小（字节） | SHA-256 |
|---|---:|---|
| 隔离副本 `poc-pone\pone.exe` | 104,437,248 | `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8` |
| 隔离副本 `poc-pone\pone.pck` | 26,745,440 | `098947F4D47FF52680EE042A288CB9C5DED6850A2F7797A632979F3855DD6BE4` |
| 自研 `gtbox_godot_bridge.dll`（最终） | 18,944 | `0B368EFB934C96074379113ACDB8F8F4FE244DC7CE25D89FEF4CC13C15ADD92B` |
| 自研 `gtbox_inject64.exe`（最终） | 357,888 | `6D675CE45F0BC8AA6ABE6B93494CFCDCB6CB735F0A3B60639136D210A199B0B4` |

- `pone.exe` 副本与原游戏目录 `E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe` 的 SHA-256 一致；原件只读哈希，未修改。
- 样本标识：**Godot Engine v4.6.stable.official.89cea1439，PCK format v3 / 4.6.0，Windows x86-64 GUI release 模板**。此前开工包说明与已有 `godot\out\baseline-pone\stdout.txt` 的引擎启动行一致。
- PCK/EXE **未打补丁、未重打包、未加密/解壳**；只把样本启动参数设为 `--windowed --resolution 1024x576` 以方便截屏和输入。运行期间把子进程 `APPDATA/LOCALAPPDATA` 指向实验根目录下的隔离目录。
- 为判断控件类型，本轮对**已正常解包出的** `.gdc` 用本机已有 `zstandard` 做只读解压并查标识符；目的仅限 UI 类识别，不涉及任何密钥/DRM/脚本保护绕过。公开 Godot `4.6-stable` 源码仅用于核对方法名称、签名和行为（Godot 为 MIT）；仓库中未引入公开源码全文或任何第三方 hook 库。

### 1.2 参考边界

- 只读了 `docs/evidence/reference-hook-analysis-2026-12-21.md` 的公开可见结论（版本桶、主线程、RichTextLabel/Font 思路）。
- **没有加载、复制、反编译、转发或调用 MTool/RenpyThief/Textractor/MinHook/Detours 的任何代码或二进制**；所有注入、跳板、入口校验、钩子、解码都是本轮独立实现。
- 只对用户本机单人离线样本运行；无联网、无上传、无联机/反作弊/DRM 目标。

### 1.3 运行环境与权限

| 项 | 实测 |
|---|---|
| 当前用户 / 权限 | `M910X\Administrator`；`WindowsPrincipal.IsInRole(Administrator)=True`（已提升） |
| 操作系统 | Windows 10.0.22621，build 22621，64 位原生 |
| 注入器 | x64，`injector_is_wow64=false`，Session 1 |
| 目标 | `target_is_wow64=false`，Session 1；x64 原生 |
| 注入障碍 | 本轮同用户、未受保护样本：`OpenProcess`、`VirtualAllocEx`、`WriteProcessMemory`、`CreateRemoteThread`、`FreeLibrary` 均成功；未观察到杀软拦截或弹窗。**不外推到受保护/反作弊/其他机器。** |

---

## 2. 交付物

| 路径 | 说明 |
|---|---|
| [experimental/godot_bridge/README.md](../../experimental/godot_bridge/README.md) | POC 设计、边界、限制 |
| [experimental/godot_bridge/src/bridge.cpp](../../experimental/godot_bridge/src/bridge.cpp) | x64 DLL：生命周期回执、导出探针、自研 14 B 绝对跳转 detour/跳板、四入口校验与安装/恢复、String 只读解码 |
| [experimental/godot_bridge/src/injector.cpp](../../experimental/godot_bridge/src/injector.cpp) | x64 外部注入器：启动、注入、模块读回、远程探针/卸载、报告 |
| [experimental/godot_bridge/src/host_stub.cpp](../../experimental/godot_bridge/src/host_stub.cpp)、[build.ps1](../../experimental/godot_bridge/build.ps1) | 无害自测宿主、llvm-mingw 构建脚本 |
| `experimental/godot_bridge/out/` | 本轮自编 DLL/注入器/自测宿主（不是产品发布物） |
| [tools/compat-godot-native/README.md](../../tools/compat-godot-native/README.md) | 工具用法、复现命令 |
| [verify_bucket.py](../../tools/compat-godot-native/verify_bucket.py) | 只读校验样本哈希、PE 头、四个入口原始字节 |
| [analyze_capture.py](../../tools/compat-godot-native/analyze_capture.py) | 汇总 `text_captured` 回执 |
| [drive_window.py](../../tools/compat-godot-native/drive_window.py)、[capture_window.ps1](../../tools/compat-godot-native/capture_window.ps1) | 隔离实验窗口截屏/前台输入驱动（仅测试辅助） |
| [tools/compat-godot-native/evidence/static-anchors.txt](../../tools/compat-godot-native/evidence/static-anchors.txt) | 绑定调用与入口的反汇编锚点原文 |
| `tools/compat-godot-native/evidence/milestone1/`、`final-capture/` | 本轮原始回执/报告/截屏副本 |

构建：`& E:\Downloads\DeepSeek\GTBox\experimental\godot_bridge\build.ps1`（已有 `locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64`，未下载新依赖）。最终构建 exit 0、无警告。

---

## 3. 里程碑 1：注入、回调、回执与卸载

### 3.1 实现

- 注入器：`CreateProcessW` 启动隔离副本 → 等待可见窗口（默认）或 `--early-inject` 立即注入 → `OpenProcess(PROCESS_CREATE_THREAD|QUERY_INFORMATION|VM_OPERATION|VM_WRITE|VM_READ|SYNCHRONIZE)` → `VirtualAllocEx`/`WriteProcessMemory` 写入 DLL UTF-16 路径 → `CreateRemoteThread(LoadLibraryW)` → Toolhelp32 按模块名读回基址/大小。
- DLL：`DllMain(PROCESS_ATTACH)` 仅做极少量初始化并 `CreateThread`，重活（快照模块、PEB/环境、钩子安装）在工作线程；工作线程写 JSONL 回执：`worker_started`、`environment`、`module`（至多 48 项）、`callback_heartbeat`、`hook_stats`、`worker_stopping`、`dll_detached`；导出 `GodotBridgeProbe` 追加 `export_callback` 并返回计数，`GodotBridgeGetProbeCalls` 读回，`GodotBridgeRequestUnload` 恢复入口并停工作线程。
- 注入器在本地用 `LoadLibraryExW(DONT_RESOLVE_DLL_REFERENCES)` 取导出 RVA，再加运行时模块基址，经 `CreateRemoteThread` 调远程导出；以 Toolhelp32 确认模块是否还在。

### 3.2 无害占位宿主自测

`host_stub.exe` 上先验证：模块加载、工作线程回执、远程探针返回 1 / 调用数 1、worker 有序退出、`FreeLibrary` 后模块消失、宿主仍存活；结果 `selftest_exit=0`（外部工作目录 `godot-native\evidence\selftest*.json*`）。首轮真实样本在未改 `wsprintfW` 时出现 `0xC0000005`，定位为 `wsprintfW` 不支持 `%llu` 造成缓冲/栈异常；改 `swprintf` 后无害宿主与真实样本均通过生命周期测试。这是本轮实际排除的注入/钩子外故障。

### 3.3 首次真实样本成功运行（最终版与首轮一致）

以最终版 `final-capture` 为例（`target_pid=25200`）：

| 字段 | 实测值 |
|---|---|
| 启动后窗口可见性 | `--early-inject`：`window_seen_before_injection=false`（主动在窗口出现前注入，便于抓初始化）；默认模式另见 `window_seen_before_injection=true` 的成功记录 m1/m2f |
| 加载前模块存在 | `was_loaded_before=false` |
| 远程线程写路径 | `write_process_memory_bytes=162`，`virtual_alloc_ex=true` |
| `CreateRemoteThread(LoadLibraryW)` | 返回成功；`remote_loadlibrary_thread_ok=true`，退出码 `0x32F60000`（DWORD 截断，与模块基址低 32 位一致） |
| DLL 运行时基址/大小 | `module_base=0x7FFE32F60000`，`module_size=36864`（0x9000；Toolhelp 读回），`module_loaded=true` |
| 主镜像基址 / 映像大小 | `0x7FF7CD430000` / `105877504`（0x64F9000），与静态 PE `SizeOfImage` 一致 |
| PEB / 位数 | 最终回执 `peb=0x852A82E000`，`pointer_bytes=8`，`native_arch=9`（AMD64） |
| 线程 | 工作线程 `tid=25708`（含环境/钩子回执）；远程探针调用线程 `tid=24728`；捕获回调全在 `tid=26584`（游戏侧调用线程） |
| 远程导出探针 | `remote_probe_ok=true`，`remote_probe_return=1`，`remote_probe_calls=1` |
| 模块枚举 | 回执 `module` 记录 48 个已加载模块，含 `pone.exe`、`ntdll.dll`、`KERNEL32.DLL`、`USER32.dll` 等 |
| 观察期间游戏存活 | `alive_after_observe=true`（约 24 秒；期间实际发送键鼠并捕获 182 次 Label 调用） |
| 有序卸载 | `unload_worker_clean=true`，`freelibrary_exit=1`，`module_unloaded=true`，`alive_after_unload=true`，`alive_after_unload_before_cleanup=true` |
| 收尾 | `terminated_by_test_harness=true`：卸载后确认存活，再由测试器结束，**不声称游戏自然退出** |

原始：[最终注入报告](../../tools/compat-godot-native/evidence/final-capture/injection.json)、[最终回执（含 hook_stats）](../../tools/compat-godot-native/evidence/final-capture/receipt.jsonl)。首轮纯生命周期（无捕获）同样成功：[m1 报告](../../tools/compat-godot-native/evidence/milestone1/injection.json)、[m1 回执](../../tools/compat-godot-native/evidence/milestone1/receipt.jsonl)（模块基址 `0x7FFE23090000`，54 行）。

---

## 4. 里程碑 2（静态）：在无符号 4.6.0 x64 release 中定位真实入口

### 4.1 方法（可复核）

1. 自写只读 PE 解析：`.text` RVA `0x1000`↔raw `0x400`；`.rdata` RVA `0x4CCA000`↔raw `0x4CC8400`。分清 raw 文件偏移与 RVA 是定位成功的关键。
2. `.rdata` 中存在按类绑定的连续字符串（例如 `get_parsed_text\0add_text\0set_text\0...`）；求其 RVA。
3. 用 Capstone 只读反汇编/扫描 RIP-relative `LEA` 找到引用这些字符串的代码，借 `.pdata` 的 `RUNTIME_FUNCTION`（158,161 项）确定函数边界，避免从中间字节误反汇编。
4. 找到 `ClassDB::bind_method` 的模板实例/内联点：调用前后可观察到“把成员函数地址写入 `MethodBind+0x48`，把 `"名称"` 地址放入参数寄存器/栈，再调用实例化辅助或 `ClassDB::bind_methodfi`”。写出的目标 RVA 即成员函数。
5. 对照公开 Godot 4.6 `label.cpp`/`rich_text_label.cpp` 的方法名、参数、行为确认候选；最终以实机命中和卸载稳定作动态验证。锚点原文见 [static-anchors.txt](../../tools/compat-godot-native/evidence/static-anchors.txt)。

### 4.2 解析结果

| 所属 | 绑定函数 RVA | 字符串 RVA | 绑定调用锚点 | 解出的成员函数 RVA |
|---|---|---|---|---:|
| RichTextLabel | `_bind_methods` `0x17af840`（至 `0x17ba2f7`） | `"add_text"` `0x4f89ae0` | `0x17afc32 lea r11->0x17c1070`；`0x17afc3c rcx="add_text"`；`0x17afc57 call 0x17a31a0` | **`0x17c1070`** `add_text` |
| RichTextLabel | 同上 | `"set_text"` `0x4f89ae9` | `0x17afc5c lea r11->0x17e1ed0`；`0x17afc66 rcx="set_text"`；`0x17afc81` 同辅助 | **`0x17e1ed0`** `set_text` |
| RichTextLabel | 同上 | `"append_text"` `0x4f8a114` | `0x17b2cc2 lea rax->0x17d88d0`；`0x17b2ccc rcx="append_text"`；`0x17b2ce7 call 0x17a31a0` | **`0x17d88d0`** `append_text` |
| Label | `_bind_methods` `0x1706710`（至 `0x170be2b`，size `0x571b`，内联构造 `MethodBindT`） | `"set_text"` `0x4f7e182` | `0x1706aa6 lea rax->0x170be30`；`0x1706aad mov [rdi+0x48],rax`；`0x1706af5 r9="set_text"`；`0x1706b05 call 0x142d83d40`（`ClassDB::bind_methodfi`） | **`0x170be30`** `set_text` |

辅助函数 `0x17a31a0` 的开头 `mov rbp,[rdx]; mov rdi,[rdx+8]; ... mov [rbx+0x48],rbp; mov [rbx+0x50],rdi` 显示它从 16 字节成员函数指针临时量复制到 `MethodBind`；因此 `r11`/`rax` 写出的值是 C++ 成员函数入口地址，而非哈希或 thunk 数据。`Label::_bind_methods` 中的内联路径直接写 `[rdi+0x48]`，同理。

### 4.3 入口序言与版本桶门禁

四个入口的开头均为不含 RIP 相对寻址的完整指令序列，可整段搬到跳板：

| 函数 | RVA | 搬迁字节数 | 期望原始入口字节（hex） |
|---|---:|---:|---|
| `RichTextLabel::add_text` | `0x17c1070` | 19 | `4157415641554154555756534881ecc8000000` |
| `RichTextLabel::append_text` | `0x17d88d0` | 19 | `4157415641554154555756534881ecf8020000` |
| `RichTextLabel::set_text` | `0x17e1ed0` | 14 | `534883ec304989d0488b124889cb` |
| `Label::set_text` | `0x170be30` | 19 | `41565756534883ec484889cb488d89d8070000` |

`python tools/compat-godot-native/verify_bucket.py <隔离副本\pone.exe>` 实测：SHA-256、machine `0x8664`、PE32+ magic `0x020b`、`SizeOfImage=0x64F9000`、四入口字节全部 `matches_bucket=True`，退出码 0。

`Label::set_text` 入口反汇编先取 `[this+0x7d8]` 与参数字符串比较，与公开源码 `if (text == p_string) { return; }` 一致；随后会做引用计数/拷贝、`atr()`、标脏与重绘。

---

## 5. 里程碑 2（动态）：自研观测钩子与真实文本捕获

### 5.1 自研 detour（无第三方 hook 代码）

- 仅当进程主模块名为 `pone.exe`、Toolhelp 读回映像大小等于 `105,877,504` 且四个入口的原始字节逐一匹配时启用；任一不符或 `VirtualAlloc` 跳板失败则回滚，保持原样（fail-closed）。
- 无捕获参数时完全不装钩子（纯生命周期模式 m1 已验证）。传 `--capture` 时由 DLL 工作线程在启动阶段安装。
- 跳板：`VirtualAlloc` 一页 RWX，把每个入口的 14/19 字节序言原样复制到页内槽（0/0x100/0x200/0x300），后接 `FF 25 00 00 00 00 <target+stolen 的 64 位地址>`。
- 目标入口：`VirtualProtect` 成 RWX，写 14 字节绝对跳转 `FF 25 00 00 00 00 <detour 64 位地址>`，剩余至 14/19 字节补 `0x90` NOP，`FlushInstructionCache`，恢复原保护。
- 替换入口 `HookRichTextAdd/Append/Set`、`HookLabelSetText`：先 `capture_text_probe`（thread-local/原子防重入、读参数），再调用跳板原函数，返回 void。**原始参数、寄存器 ABI、原函数返回值与绘制均不改。**
- 卸载：`GodotBridgeRequestUnload` 先清除 `installed` 标志并等待正在执行的 detour 计数归零（最多 500 ms），`VirtualProtect` 后恢复 14/19 字节原序言、刷指令缓存，再通知工作线程写 `hook_stats` 退出；注入器再 `FreeLibrary`。回收后入口字节恢复，游戏继续运行。
- **线程模型限制**：安装/卸载不在 Godot 主线程派发，而由 DLL 工作线程/注入器远程线程执行；实机多轮未崩，但存在并发执行窗口，只能算 POC，不可直接作为产品级安装策略（见 §6）。

### 5.2 String 参数 ABI（本轮实测确认）

Godot 4.6 `String` 对象首 qword 为 `CowData<char32_t>::_ptr`（空串为 `nullptr`），指向 UTF-32 码元；指针前头布局经原始探针窗口确认：

```
[data-32] refcount (u64)   [data-24] capacity (u64)   [data-16] size (u64)   [data-8] hash/其他   [data] char32_t[size]
```

例：第二次 m2g 调用原始窗口为 `refcount=3, capacity=6, size=5, data='hide'`。最终解码器只读 `size<=512` 且 `VirtualQuery` 确认可读的对象/数据区，按 UTF-32→UTF-16 转码（支持代理对），JSON 转义后写 `text_captured`。若对象不可读或 size 异常，只记 `readable=false`，不抛异常；最终回执 182/182 `readable=true`。

### 5.3 最终实测统计（`final-capture`）

注入时序（tick ms）：`worker_started` 29200312 → `hooks_installed` 29200343 → `export_callback` 29200375 → `hook_stats` 29224578（观察 24,235 ms）→ `worker_stopping` → `dll_detached`。`hook_stats` 原文（回执中）：

```json
{"event":"hook_stats","pid":25200,"x64_pe":true,"capture_events":182,"hooks_installed":0,"add_text_calls":0,"append_text_calls":0,"set_text_calls":0,"label_set_text_calls":182,"hook_guard":0}
```

- **四钩子安装成功**：`hooks_installed` 含 `bucket="godot_4_6_0_x64"`, `add_rva="0x17c1070"`, `append_rva="0x17d88d0"`, `set_rva="0x17e1ed0"`, `label_set_rva="0x170be30"`。
- **命中分布**：`RichTextLabel::{add_text,append_text,set_text}` 各 0 次；`Label::set_text` **182 次**；全部捕获回调在 `tid=26584`（同一游戏侧调用线程）；`hook_guard=0`；最终卸载后 `hooks_installed=0`。
- **可读性/去重**：总事件 182，bad/其他事件 0，`readable=true` 182，空串事件 82，非空事件 100，唯一非空文本 44。原始 182 条逐条 JSONL 见 [capture.jsonl](../../tools/compat-godot-native/evidence/final-capture/capture.jsonl)，统计见 [summary.json](../../tools/compat-godot-native/evidence/final-capture/summary.json)。

**真实捕获样例（均来自上述实机回执，非合成）**：

| call_index | Label 文本 | 性质 |
|---:|---|---|
| 2…等 | `hide`（共 54 次） | 控件隐藏/初始化过程中设置的文本 |
| 30 | `Auto` | 自动模式 UI |
| 33/38/41/44/47/50/53 | `Back` / `Slow` / `Slow+` / `Med.` / `Med.+` / `Fast` / `Fast+` | 速度档位 UI |
| 55–72 | `speed` `force` `ratio` `curve` `Stroke` `Manual` `(Hold and Drag)` `Depth` `Force` | 手动参数面板 UI |
| 95–128 | `human` `tone` `lightness` `opacity` `Npc Opacity` `Master Volume` `BGM Volume` `SFX Volume` `Voice Volume` `Fullscreen` `Ask Pen Type` `Tooltips` `Monoc. NPCs` | 设置菜单 UI |
| **134** | **`Ah, I do hope you saved some energy for round two, dear!`**（length=57） | **真实游戏对白文本** |
| 141–180 | `insert` `npc` `toy` `ctrl` `auto` `any` 等 + 多行角色状态 Label | 操作提示/状态统计 UI（设置变更触发重算） |

对白原始记录（`this` 为 Label 实例地址，`object` 为传入的 `String` 对象地址，`tick_ms` 相对系统启动）：

```json
{"schema":1,"event":"text_captured","hook":"label_set_text","call_index":134,"pid":25200,"tid":26584,"tick_ms":29204140,"this":"0x2201CC5BFA0","object":"0x852B1FE488","readable":true,"length":57,"text":"Ah, I do hope you saved some energy for round two, dear!"}
```

### 5.4 交互过程与截屏

最终实验在注入 2.5 s 后由 `drive_window.py` 把隔离窗口切到前台（`GetForegroundWindow==hwnd`，窗口矩形 `440,221,1480,836`），发送 `enter → space → enter → 点击窗口内约 (520,340) → space → enter`，期间捕获到标题/设置/对话/状态 Label。归档的原始截屏：[screenshot-title.png](../../tools/compat-godot-native/evidence/final-capture/screenshot-title.png)、[screenshot-running.png](../../tools/compat-godot-native/evidence/final-capture/screenshot-running.png)（仅作运行时存在性/操作阶段取证；本轮最终判断以 JSONL 回执为准）。

### 5.5 为什么不是 RichTextLabel

- `pone.pck` 已解包脚本中 84 个 `.gdc` 用 zstd 只读解压后检索原始字节：**无 `RichTextLabel`、`add_text`、`append_text`、`set_text` 标识符**；仅 `scripts/gui/gui.gdc` 含 `Label` 标识符。反汇编的 class 注册全局名表里虽然存在 RichTextLabel（引擎内建类），但游戏脚本未使用它。
- 动态侧一致：RichTextLabel 三个入口安装后 0 次命中，`Label::set_text` 182 次命中并解码成功，说明不是“钩子没装上”，而是该样本走 Label setter 路径。
- 中途一次早期自定义原始探针轮次（m2g）已首次命中 `hide`/`Auto`/`Back` 等；最终版仅修正了 hook 名称宽字符输出与正式 `text_captured` 解码结构，提升可读文本、无坏行。

---

## 6. 未验证项、风险与诚实的阻塞

1. **未做实时回传网络/共享内存**：当前 `text_captured` 由游戏线程在替换入口内同步 `CreateFile(OPEN_ALWAYS)+WriteFile+CloseFile` 写本地 JSONL。不是 127.0.0.1 TCP/WS、也不是共享内存/命名管道；没有令牌、异步队列、背压、重连、心跳。若每帧文本变化频繁，同步文件 I/O 可能拖慢帧；下一轮应改为循环缓冲+工作线程/共享内存或仅本机回环。
2. **未做译文回填/显示替换/中文字体**：观测钩子无条件转发原始 `String`。已证明能读出原文，但未证明替换后 Label 布局、重绘、字体回退、BBCode/占位符、自动换行、截断、中文缺字；更未证明“游戏里看到中文”。不能把本报告当作翻译注入已解决。
3. **覆盖范围**：只测 `pone.exe` 4.6.0 x64 单个 EXE 哈希。四入口 RVA 硬编码为该 release 模板版本桶；不同补丁/编译选项/4.5/4.7 需重定位并校验。未知版本 fail-closed，不影响游戏，但也不会抓文本。
4. **仅 `Label::set_text` 命中**：直接用 Label 内部字段/绘制更新、非 setter 路径改 text、自绘 `Font::draw_string*` / `Label::_notification(NOTIFICATION_DRAW)` 内直接排版的自定义文本尚未覆盖；RichTextLabel 的三个钩子只证明可安装、在本样本 0 调用，未能在其他游戏/测试工程上验证捕获。本样本的真实对白走 set_text，所以已抓到；但动态拼接/逐字显示可能绕过 setter。
5. **主线程与稳定性**：钩子由 DLL 工作线程在启动早期安装（此时游戏尚在初始化），卸载由外部线程触发；虽然加了 `g_in_hook` 活动计数等待和失败回滚，但不是 Godot 主线程派发，未做暂停所有线程的原子 patch；存在竞态/崩溃理论风险。只跑了数轮短时（最长约 36 s）未崩，不能替代长时间跑图、存档/读档、切场景、退出重进压力测试。
6. **安全/产品边界**：不适用于受保护进程；本 POC 的注入器未对反作弊/内核保护做完整预检，不可直接投放。未实现代码签名，未改产品，未提交/推送/Release。
7. **反汇编证据边界**：定位来自对当前样本的静态绑定点核对 + 动态命中互证；`verify_bucket.py` 只验证入口字节/哈希，不自动重建完整方法发现算法；`static-anchors.txt` 是文本节选而非完整反汇编。清理/其他 LLVM 优化下函数体可能变，入口匹配会 fail-closed。
8. **工具脚本状态**：`drive_window.py` 仅测试用前台输入，依赖 Pillow；`analyze_capture.py`/`verify_bucket.py` 仅标准库；`capture_window.ps1` 曾在早期截屏取到不完整 GPU 帧，最终取证改用前台截屏并由 `drive_window.py` 输出。它们不是产品运行时依赖。

---

## 7. 下一轮最小可执行计划

按风险从低到高，下一轮（同一 `task-76` 继续，不改主产品先行）：

1. **轻量回传通道（补 M3）**：先在 `experimental/godot_bridge` 内实现自有布局的**进程内环形缓冲** + 注入器/宿主侧只读内存映射（或命名共享内存+事件，名称带每会话随机后缀，不照搬参考命名）+ 本地 JSONL 落盘，捕获回调只拷贝小结构/计数、不打开文件；或使用 GTBox 启动的 `127.0.0.1` 临时端口+随机会话令牌（仅环回绑定、长度上限、超时、Origin/令牌校验、只传 pid/tick/seq/hook/length/UTF-8 text）。完成“游戏线程捕获 → 宿主实时收到”的无阻塞链路与断线/退出清理测试，再考虑接现有本地翻译服务。
2. **主线程安全化**：启动时 `CREATE_SUSPENDED` → 远程注入 → 恢复主线程前装钩子，或仅通过 Godot 主线程消息泵/任务队列安装与卸载；为 patch 加挂起同进程其它线程或只写对齐入口的并发保护；补回滚/异常日志。保留 fail-closed 字节校验与未知版本拒绝。
3. **扩展观测面**：先在同一 `pone.exe` 上增加对 `Label` 文本属性和 `Font::draw_string`/`draw_multiline_string` 的观测（用公开 Godot 4.6 源码/ClassDB 签名 + 本报告静态绑定法，运行时 probe 字符串校准 ABI，先只读日志不改绘制）；比较 `Label::set_text` 与 Font 绘制覆盖，补充测试工程场景（Label/RichTextLabel/Button/自绘 Control）验证通用性；对 4.5/4.6.3/4.7 重新生成桶并核验。
4. **译文回填最小闭环**：仅在观测稳定的测试工程/该样本上，对已捕获 Label 实现白名单式替换：后台把原文送本地假翻译，结果按 Label 实例+原文版本缓存；下一帧在该 Label 的原绘制线程用合法 Godot `String`（调用引擎 `String::utf8`/等价拷贝构造）经原 trampoline 设置译文，或通过受控脚本调用 `set_text`；验证重绘、自动换行、`visible_characters`、字库缺字、切回原文不残留。中文字体仅用系统已安装字体/用户配置路径，先不自动下载。
5. **回执/可观测性**：暴露实际安装钩子、命中/回退计数、最后错误、进程退出清理状态；产品接入前仍需多场景长稳、杀软误报/签名与用户显式开关门禁。按用户新方向：先修“是否真能抓到/回填”，不扩新功能。

---

## 8. 关键回执字段速查

| 文件 | 用途 |
|---|---|
| [final-capture/injection.json](../../tools/compat-godot-native/evidence/final-capture/injection.json) | 最终进程 x64/权限/加载基址/远程探针/卸载/存活字段 |
| [final-capture/receipt.jsonl](../../tools/compat-godot-native/evidence/final-capture/receipt.jsonl) | 最终 worker/environment/48 模块/hooks_installed/hook_stats/worker_stopping/dll_detached |
| [final-capture/capture.jsonl](../../tools/compat-godot-native/evidence/final-capture/capture.jsonl) | 182 条 `Label::set_text` 真实文本回执（UTF-8 JSONL） |
| [final-capture/summary.json](../../tools/compat-godot-native/evidence/final-capture/summary.json) | 自动汇总 44 种唯一非空文本、调用序号/tick/实例 |
| [static-anchors.txt](../../tools/compat-godot-native/evidence/static-anchors.txt) | RichTextLabel/Label 绑定点与入口序言反汇编 |
| [milestone1/injection.json](../../tools/compat-godot-native/evidence/milestone1/injection.json) | 纯生命周期/无捕获轮次，证明加载卸载与文本捕获解耦 |

> 复现时请使用 `tools/compat-godot-native/verify_bucket.py` 先核对样本哈希；其他样本不会满足该桶门禁。报告只声称上述单样本、单版本、约 24–40 秒、观测模式的结果。
