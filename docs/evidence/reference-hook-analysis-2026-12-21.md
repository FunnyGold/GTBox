# 参考软件 Godot/Ren'Py/Unity 文本钩子机制静态分析（2026-12-21）

> 任务：`task-72`（子智能体 `reference-hook-analyst`）。范围：只读静态分析本机 MTool 与「游戏一键汉化工具（RenpyThief）」的 loader/hook 二进制、版本资源、导出/导入/节表、明文与宽字符串、`settings.ini` 与 `injecthistory.db`；写成可落地但合规的 GTBox 技术路线。
> 约束遵守：**未加载/未执行/未联网调用任何参考软件或其 DLL/EXE；未登录/上传/绕授权；未修改参考目录或 GTBox 产品源码；仅新建本报告与短字符串证据节选 [reference-hook-strings-2026-12-21.md](reference-hook-strings-2026-12-21.md)；未 commit/push。** 数据库查询用临时只读副本；未记录令牌、用户名、口令散列、硬件标识、账号或游戏存档内容。

---

## 0. 结论先行

1. **MTool 的 Godot 方案不是单一“注入后改内存”，而是“三件套”**：
   - 通用 `GodotHook.dll` = **按 Godot 版本分桶的进程内调度器**（扫描 `GodotHook_*_*_*.dll`，写 `godot-hook-runtime.txt`/`godot-hook-status.txt`，按主/次/补丁版本选择桶）；
   - `GodotHook_3_0_0.dll` = **GDNative 1.0 原生库**（导出 `godot_gdnative_init/terminate/nativescript_init`）；`GodotHook_4_1_0.dll` = **GDExtension 入口**（导出 `mtool_gdextension_init`，且明确要求 Godot ≥4.1，注册 `MToolTranslateBridge` 类）；两者另有 `ProbeGodotVersion`/`StartGodotHook`/`StopGodotHook`；
   - 真正改文本/字体的是 **MinHook 内联钩子 + 嵌入式 GDScript + 引擎 class API**：Godot 4 桶明文可见 `MH_CreateHook(add_text)`、`MH_CreateHook(append_text)`、`RichTextLabel`、`Font::draw_string/draw_string_outline/draw_multiline_string*`、`TextServer` shaping、`TranslationServer`/translation-domain 状态读取，以及 `_mtool_native_rich_text` 元数据；Godot 3 桶用 GDNative + GDScript 替换 `Control` 的 `DynamicFont`（字体回退/中文字体）并钩 `RichTextLabel::add_text`。**静态证据充分，函数级数据流未反编译。**
2. **MTool 的通信是“本地回环 WebSocket + 每进程令牌”**：字符串含 `\\.\pipe\mtool-`、`ws://127.0.0.1:`、子协议/握手常量 `mtoolsocket2`、`mtool-native/1.0`、`okmtool`、首包 `{"id":2,"type":0,"target":0,"cmd":"getAuthToken","args":[]}` 与 `"cmd":"auth"`；端口从 MTool 安装目录的 `listenPort` 文件读取（实测 `15237`），令牌来自 `%LOCALAPPDATA%\MTool\wsConnectToken-<port>`（实测存在，长度 48 B；内容未读）。主程序向游戏侧下发命令名包括 `eval`、`callScript`、`startTrsWatcher`、`nativeRichText`、`nativeCanvasText`、`configureRichText`、`configureCanvasText`、`get*Status`、`getTranslationDomainStateStatus`、`findScriptEncryptionKey`。它是**主程序 ↔ 游戏内原生桥的 RPC/事件通道**，不是靠剪贴板或 OCR 给 Godot 喂译文。
3. **RenpyThief 的 Godot 路线与 MTool 不同**：
   - `trans\engines\godot\Godot_x64.dll` 是 **x64、被商业壳保护、伪装成 `winmm.dll` 的代理 DLL**：版本资源 `FileDescription=RenpyThief Godot Hook`、`OriginalFilename=winmm.dll`，导出 **176 个函数全部转发到 `C:\Windows\System32\winmm.*`**（REA 导出表已核对）。这种结构是**代理 DLL（DLL 搜索顺序劫持/侧载）**的典型形态：放到游戏 exe 同目录命名为 `winmm.dll`，游戏加载 winmm 时顺带执行钩子代码。`settings.ini` 的 `copySelfToGamePath=1`、`delayInjectSec=3` 与注入历史记录相互吻合；**但本次未观察到实际投放过程，内部 hook 点/协议因加壳未解壳而未知**。
   - `injectors\RenpyInject64/32.exe`（“Game Hook Injector”）是经典 **OpenProcess → VirtualAllocEx → WriteProcessMemory → CreateRemoteThread(LoadLibraryW)** 注入器（支持 `--test-mode`/`--ren-mode`、`--hook-dll`、`--game-type` 等），并通过 **`Global\RenpyThiefSharedData` 共享内存 + `Global\RenpyThiefSharedDataMutex_*` 互斥体 + 事件** 与 hook DLL 通信；`injector\x64\RenpyInjector-x64.exe`（Qt5 GUI）另有命名管道/共享内存/注入代码与 `injector.json`（`gameSHA1`→`hook`）。
   - `injector\x64\texthook.dll` / 根目录 `texthook.dll` 是 **Textractor 的改版**（保留 `Textractor x64 v261026 made by Artikash`、项目 URL、`TEXTRACTOR_HOOK`/`TEXTRACTOR_HOST` 管道），新增了 **Godot `RichTextLabel_add_text` / `RichTextLabel_set_text` 钩子**以及 Unity Mono/IL2CPP、Ren'Py CPython 内部函数等钩子。它证明 RenpyThief 存在“引擎文本 hook 抓原文”的通用路径，但该路径与 `Godot_x64.dll` 代理路径谁负责那次 `ponedec-pinkie` 成功，静态无法判定。
   - `trans\CLI.exe` 是 **RapidOCR-json v1.1.0**（PaddleOCR/ONNX Runtime/OpenCV），配合 `settings.ini` 的 `ocrHotKey=Ctrl+L`、`ocrRecognizeHotKey=Ctrl+Y`、`translateType=1`/`translateMode=1`/`gptRealTime=0` 等可知：**RenpyThief 是混合工具——引擎 hook/代理抓取或回填 + 本地 OCR 辅助 + 剪贴板/悬浮窗**，不是纯 OCR，也不是单一 GPT 实时。`gptRealTime=0` 表示该配置没有开启 GPT 实时模式；该次 `pone.exe` 注入是否实际用到 `Godot_x64.dll` 或 texthook，历史库无字段可证。
4. **对 GTBox 的最高性价比路线**：GTBox 已有自己的原生注入与 Rust detour 底座（`native\locale\hook\src\detour.rs`、`DllMain` 自研钩子、C# `CreateRemoteThread(LoadLibraryW)` 注入）以及本地 H2 翻译服务。不要复制参考二进制/代码；应做 **GTBox 自研的 x64 Godot 原生桥**（“GodotBridge”），复用 `native\locale` 的 Rust cdylib/注入/回执模式，钩点优先级为：`RichTextLabel::add_text/append_text`（控件文本，风险低、与两参考实现印证）→ `Label`/`Button` 等的公共绘制入口 `Font::draw_string*`/`TextServer`（覆盖最广、ABI 风险高）→ 注入 GDScript/自动加载做节点遍历、字体替换、`queue_redraw` 与 `TranslationServer` 观察（Godot 3 与 4 通用性更好）。协议用 GTBox 自己的本地回环 HTTP/WS 或命名管道 + 每次会话随机令牌（可参考现有 H2 `/h2/translate` 的 token/Origin/预算/缓存/取消设计），绝不照搬 MTool 的文件名、令牌布局或 RenpyThief 的 `Global\` 共享内存。
5. **合规红线**：MTool 的 DLL 是商业闭源；RenpyThief 的 `texthook.dll` 明显源自 **Textractor（GPL-3.0）**；GTBox 为 MIT。**不能复制/反编译搬运其代码、GDScript 片段或二进制**；只可借鉴公开事实、接口名称与独立重写。`RenpyHook*.dll/Godot_x64.dll` 有明显商业壳，规避保护/解壳/再分发风险高，不建议走这条路。只对用户自有、单机、无反作弊/DRM 的游戏提供显式可选注入，并保留 PCK/OCR 回退与一键停用。

---

## 1. 范围、方法与证据等级

### 1.1 已做（只读）

- 目录枚举与 `Get-Item` 元数据；`FileVersionInfo` 读取版本资源；PowerShell 只读 `settings.ini` 与 `.db` 临时副本；临时副本 SQLite `mode=ro` 查询。
- REA 工具：`inspect_native_exports`（对 `GodotHook.dll`、`GodotHook_3_0_0.dll`、`GodotHook_4_1_0.dll`、`Godot_x64.dll`）、`inspect_pe_imports`（`GodotHook.dll`）、`inspect_pe_load_config`（`GodotHook.dll`）。
- 自研只读 Python PE 解析脚本（stdlib `struct`，不执行目标）：节表/熵/导入(含 delay)/导出/调试目录/overlay/ASCII 与 UTF-16LE 字符串；Windows 下 Python 打开被拒的两个文件（`inject.exe`、`RenpyInject64.exe`）用 PowerShell `FileStream` 只读绕过并核对了原始字节/哈希/选项字符串（未修改文件）。
- 仓库只读：`LICENSE`、`docs\运行时宿主-Unity与Godot-2026-12-14.md`、`docs\设计决定-注入优先-作弊-OCR-2026-12-12.md`、`docs\当前优先级-2026-12-21.md`、`native\locale\hook\src\{lib.rs,detour.rs}`、`src\GTBox.Core\Engines\GodotAdapter.cs`、`src\GTBox.Core\NativeMemory\*`、`src\GTBox.App\RgssInjectionClient.cs` 等。

### 1.2 未做/限制（影响结论强度）

| 限制 | 影响 |
|---|---|
| **未运行参考软件/未注入真实游戏**，未做动态调试、API Monitor、Wireshark、内存转储 | 所有运行时行为（哪个函数被实际调用、帧时序、是否阻塞、是否回填游戏或仅悬浮显示）均为**静态推断**，需后续隔离原型验证 |
| REA 的 Ghidra 提供器因本机 JDK 21 自检在临时目录被拒（Win32 5）不可用；Hopper 不支持 win32；IDA/Kuna 未配置 | **没有反编译伪代码/反汇编**。函数级控制流、结构体布局、JSON schema 细节未恢复；结论限于导出/导入/节/字符串/版本资源 |
| `Godot_x64.dll`、`RenpyHook*`、`RPGMakerHook*`、`RenpyThief.exe`、`RenpyThiefLauncher.exe` 为商业壳/Enigma，未解壳 | 这些文件内部 hook 点、协议、IPC 细节未知；只能给出外层形态与强推断 |
| `E:\Other\Game\F95Zon\未玩\ponedec-pinkie` 与 `pone.exe` 当前不存在 | 未能核对成功样本目录中的 `winmm.dll`、日志、翻译缓存等落地痕迹；无法做样本级验证 |
| `MTool\Tool\loaders\loaderDLL` 是目录（非文件）；`inject.exe` 仅取哈希/头；未解析 `inject.bin`/`remoteOps.dll`（非标准 PE 头） | 不臆测这两者的内部内容；MTool 的通用注入器以 `PIDDLLInject64.exe` 导入为证据，`inject.exe` 仅列为未展开项 |
| 数据库中文路径在 PowerShell 控制台显示为乱码 | 以 SQLite 实际 UTF-8 存储为准，报告中按正确路径书写；不把乱码当内容 |

**证据等级约定**：`[观察]` 直接读自导出/版本资源/节表/明文；`[推断]` 由命名与结构组合得出（可信但未动态证实）；`[未决]` 壳内未知或需实测。

### 1.3 REA 证据 ID

- `GodotHook.dll` 导出：`ev_3e4ac65fe1960978e9d0f8cf75bee306fd02e163e34e06afb440d39e22c54513`（无导出）。
- `GodotHook.dll` 导入：`ev_c874dc1a9524d106c71fcfe56a20940532d2d8b8212a0d5cea510aa48f8f77ef`。
- `GodotHook.dll` load config：`ev_f39a31eb9aca25651c25be99ec1416a1b556f6862e9c8bc184b64f54fef66d6c`。
- `GodotHook_3_0_0.dll` 导出（6 个）：`ev_24c97d61170a5ae1323f00b79de201e230d90a0d0b545e575362b5732950e251`。
- `GodotHook_4_1_0.dll` 导出（4 个）：`ev_85b9032dcd664b05844971f489944716d4c81720ce1ea4ed80c96eed4840f4f8`。
- `Godot_x64.dll` 导出（176 个全部转发）：`ev_7a7261024e42fe2fed68577c91d6ae3695fd002df07a48a2d34040f0de1e1a54`。

样本 SHA-256、完整导出/导入列表与短字符串节选见 [reference-hook-strings-2026-12-21.md](reference-hook-strings-2026-12-21.md)。

---

## 2. MTool GodotHook 机制拆解

### 2.1 三层结构

| 文件 | 观察到的角色 | 证据 |
|---|---|---|
| `GodotHook.dll`（241 KB） | **通用版本调度器**（不是具体 hook 实现，也无对外导出） | 导出表为空；导入 `LoadLibraryW/ExW`、`GetProcAddress`、`CreateProcessW`、线程上下文函数；字符串 `GodotHook_%u_%u_%u.dll`、`GodotHook_*_*_*.dll`、`loaded bucket %u.%u.%u for Godot %u.%u.%u`、`no compatible GodotHook version bucket found`、`relaunch of own exe: pid %lu, GodotHook %s`、`resolving engine and waiting for the game main thread (see godot-hook-runtime.txt)` |
| `GodotHook_3_0_0.dll`（711 KB） | **Godot 3.x 桶**：GDNative 原生库 + GDScript 字体/文本桥 | 导出 `godot_gdnative_init/terminate/nativescript_init`；字符串 `GDNative core 1.0 headers=`、`GDNativeLibrary`、`GDNative/NativeScript`、`DynamicFont`、`Text watcher requires typed GDScript ... GDNative/NativeScript bridge` |
| `GodotHook_4_1_0.dll`（813 KB） | **Godot ≥4.1 桶**：GDExtension 原生桥 + MinHook + GDScript | 导出 `mtool_gdextension_init`；字符串 `Godot 4 backend requires Godot 4.1 or newer`、`GDExtension.open_library failed`、`initialize_library did not register the bridge`、`MToolTranslateBridge`、`classdb_register_extension_class`、`MH_CreateHook(add_text)` 等 |

**推断的加载链**：MTool 主程序用类似 `PIDDLLInject64.exe` 的进程注入把通用 `GodotHook.dll` 带入游戏进程（OpenProcess/VirtualAllocEx/WriteProcessMemory/CreateRemoteThread 或 APC 均见导入），或由自身启动器在创建进程时加载；通用模块在同一目录枚举桶 DLL，`LoadLibraryW` 后 `GetProcAddress("ProbeGodotVersion")` 探测版本，找到覆盖当前 Godot `major.minor.patch` 的桶后调用其 `StartGodotHook`（或先让其作为 GDNative/GDExtension 被引擎识别）。字符串 `relaunch of own exe: pid %lu, GodotHook %s` 表明还存在“以自身 exe 重新拉起并注入”的分支；**未反汇编，不能确认它是用于某些启动方式还是失败回退**。

**版本选择逻辑** `[观察/推断]`：
- 通用 DLL 按 `GodotHook_%u_%u_%u.dll` 模式拼桶名并扫描 `GodotHook_*_*_*.dll`；输出 `loaded bucket %u.%u.%u for Godot %u.%u.%u` 与 `does not cover Godot %u.%u.%u`，说明桶记录自身最低覆盖版本，超范围就拒绝（不会把 4.1 桶硬套到 3.x，也不会把 3.x 桶套到 4.x）。
- 4.1 桶内置 `Godot 4 backend requires Godot 4.1 or newer`，即覆盖 4.1 及之后的 4.x（推断含 4.2–4.7；字符串注释提到 `Font::_bind_methods signatures from 4.1--4.7`、`Engine.get_version_info().minor >= 5` 增加 `oversampling` 参数，说明作者针对 4.5+ 签名漂移做了适配）。当前仅在 3.0.0 与 4.1.0 两个桶，故 3.x 走 GDNative 路径、4.1+ 走 GDExtension 路径。
- 诊断输出到 MTool 旁/游戏旁（`\godot-hook-runtime.txt`、`\godot-hook-status.txt` 宽字符串），是 MTool 排查“不生效”的主要日志线索；GTBox 应设计等价但自有前缀的状态文件/日志（脱敏、限制大小与轮转）。

### 2.2 实际 hook 点与文本/字体路径

#### A. Godot 4 桶（Godot ≥4.1）`[观察]` 字符串 + `[推断]` 用途

1. **RichTextLabel 文本入口（最确定的 hook）**
   - `MH_CreateHook(add_text)`、`MH_CreateHook(append_text)`、`MH_EnableHook(RichTextLabel)`、`RichTextLabel native targets are null or identical`、`RichTextLabel method requires unsupported this adjustment`；
   - 通过 `ClassDB.class_get_method_list("RichTextLabel", true)` 与内嵌 GDScript 计算 `MethodBind::get_hash`、定位 native target；`_mtool_native_rich_text` / `_mtool_native_rich_text_enabled` 元数据、`add_text`/`append_text`/`addCalls`/`appendCalls`/`translated`/`reentrant`/`foreignThread`/`embeddedNul` 等统计字段；
   - 提供 `nativeRichText`/`configureRichText`/`getRichTextStatus` 命令；配置含 `mode`、`translate`、`replacements`（marker replacements）。
   - `[推断]` 钩子截获 `add_text(const String&)`/`append_text(const String&)` 的参数文本，送 MTool 翻译/标记替换，再由原函数或替换字符串输出；`reentrant` 防重入、`foreignThread` 处理非主线程、`embeddedNul` 校验内嵌 NUL。**未反汇编，不能确认是“改参数后调原函数”还是“拦截后自行追加”。**

2. **Font 绘制/测量家族（画布文本，覆盖面最广）**
   - 字符串列出方法：`get_string_size`、`get_multiline_string_size`、`draw_string`、`draw_string_outline`、`draw_multiline_string`、`draw_multiline_string_outline`，以及 `Font`、`Control`、`ThemeDB.get_fallback_font`、`Temporary CanvasItem`；
   - 内嵌 GDScript `known_signature(method_name)` 明确注释：*“Release templates can strip everything except the method name. These are Font::_bind_methods signatures from 4.1--4.7, not object/vtable offsets. ClassDB still verifies the resulting hash before any native probe runs.”* 它通过 ClassDB 反射 + 方法签名 hash 校验（`sanity`、`method_hash`），再用临时 `Control` 的 CanvasItem、fallback font 与探针字符串做 **native ABI 校准**（`Font native argument/return calibration failed`、`Font text ABI is not stable across probe strings`、`MTOOL_FONT_ABI_FIRST`、`MTOOL_FONT_ABI_SECOND_LONGER`、`Font native stack arguments exceed bridge capacity`、`Font String argument unreadable`）；成功后才 `MH_CreateHook` 各 Font 方法（`Could not create Font hook`、`Could not enable Font hook`、`No Font hooks could be installed`、`partial Font hook`）。
   - 提供 `nativeCanvasText`/`configureCanvasText`/`getCanvasTextStatus`；`Font sizeScale between 0.05 and 10`、`fontOverride`、`strategy`、`text_server_shaping`。
   - `[推断]` `Label`、`Button`、`RichTextLabel`（非原生文本模式）、自绘文本最终多走 `CanvasItem`/`Font` 绘制；钩住 `draw_string*` 文本参数可覆盖普通控件与自绘 UI，是 MTool 的“广覆盖”手段；但其 ABI 随 4.1–4.7、编译配置、优化级别变化，因此 MTool 做了大量运行时校准与失败回退（部分安装 vs 全部安装、`Font text hook unavailable` 等）。**这是自研最值得借鉴也最高风险的部分。**

3. **TextServer / shaping**
   - 字符串：`TextServerManager`、`get_primary_interface`、`Godot 4 primary TextServer is unavailable`、`shaped_text_add_string`、`shaped_set_span_update_font`、`spanUpdateInstalled`、`spanUpdateCalls`、`spanUpdateTarget`、`shapingResolverOk`、`spanUpdateSlot`、`Font.get_rids did not return an Array`、`FontFile.load_dynamic_font`、`SystemFont.new()`、`font_names`、`fontPath`/`fontName`。
   - `[推断]` 这部分更偏 **字体替换/回退与字形 shaping**：给译文（中文）加载系统字体或指定 `fontPath` 的 `FontFile`/`SystemFont`，更新 RichText 样式 span 的字体，避免中文缺字；也参与 Canvas 文本 hook 的探针。**不要把它当作已证实的“文本抓取点”。**

4. **TranslationServer / translation domain**
   - 字符串：`TranslationServer`、`get_translation_domain`/`set_translation_domain`/`set_translation_domain_inherited`、`_mtool_domain_state_probe_a/_b`、`Translation domain state reader`、`Translation domain flag calibration is ambiguous`、`translationWatcher`、`translatorCallback`、`startTrsWatcher requires sources`、`Translator disconnected`。
   - `[推断]` MTool 监听翻译服务器/节点翻译域的变化（可能是切换语言/自动翻译触发），并校准 Node 的私有标志字节（属于内部布局依赖，版本敏感）。

5. **GDExtension / 脚本引擎**
   - 导出 `mtool_gdextension_init`；字符串 `GDExtension.open_library failed, Godot Error=`、`initialize_library did not register the bridge`、`Could not construct GDExtension`、`classdb_register_extension_class`、`classdb_register_extension_class_method`、`object_set_instance`、`MToolTranslateBridge`；
   - 通过 GDExtension 接口解析 `get_godot_version`、`string_new_with_utf8_chars`、`string_name_new_with_utf8_chars`、`variant_call`、`global_get_singleton`、`classdb_construct_object`、`classdb_get_method_bind`、`callable_custom_create`、`variant_get_ptr_constructor`、`object_method_bind_ptrcall` 等；
   - 命令 `eval`/`callScript` 使用内嵌 GDScript 模板（`func mtool_main`、`extends RefCounted` 或 `extends Node`、`GDScript.new()`/`reload()`、`Engine.get_main_loop()`、`tree.root` 遍历、`queue_redraw`、`set_meta`、`SystemFont` 探测）。`eval without mtool_main must extend Node` 表明可注入任意脚本并要求入口函数。
   - **推断**：4.x 桶既可能由 Godot 的 GDExtension 自动加载机制载入（入口 `mtool_gdextension_init` + `.gdextension` 描述/项目设置），也可能由通用调度器 `LoadLibrary` 后在已桥接的引擎里创建 `GDExtension` 资源调用 `open_library`；两种路径在字符串里都有痕迹，未反汇编无法定论。对 GTBox 的启示是：**“原生 DLL 导出 GDExtension 入口 + 内嵌 GDScript 操作 SceneTree” 是可行的组合，但需要解决如何让未修改的游戏加载该扩展。**

#### B. Godot 3 桶 `[观察]` 字符串 + `[推断]`

- 导出 GDNative 三件套，GDScript 侧要求 `GDNative/NativeScript`、`GDNativeLibrary`、`typed GDScript`；`GDNative resolver requires a mapped Windows AMD64 executable`、`GDNative core 1.0 headers=` 表明其通过读取已加载 Godot 可执行文件的 PE 映射/导出解析 GDNative core API（而不是只用 GDExtension 接口表）。
- 文本钩子：`RichTextLabel`、`add_text`、`get_text`、`Could not create native text hook`、`RichTextLabel calibration changed the source text`、`Could not enable native text hook group`、`Native text exceeds GDNative String length limit`；推测它用 MinHook 类方式挂 `RichTextLabel::add_text`（可能在调用前后比对/校准原文），并可选 hooks 组。
- 字体覆盖是 **GDScript 节点级**：`MTool font node_added connection failed`、`Control.get_font(slot)`、`DynamicFont`/`BitmapFont`/`DynamicFontData`、`DynamicFont.get_available_chars`、`_fonts` 缓存（`original_font.get_instance_id():target_size`）、`node_added` 连接；支持配置 `fontPath` 与 `sizeScale`；若游戏在 `_ready` 后换字体，脚本会重新判定并替换（注释 `The game may install a new font after _ready. Preserve that newer font.`）。对 BitmapFont 不伪造尺寸变更（`BitmapFont has no point-size setting. Do not pretend a scale took effect`）。这解释了其对 3.x 中文显示的处理：**先保证有中文字体，再改文本**。
- 同样有 `TranslationServer`、`Text watcher requires ... process priority ... GDNative bridge`。

### 2.3 通信/会话协议还原（静态）

| 环节 | 观察到的常量/行为 | 说明 |
|---|---|---|
| 端口发现 | MTool `Tool\loaders\listenPort` 文件（5 B，ASCII `15237`）；DLL 宽字符串 `\listenPort` | 模块定位自身目录后读取监听端口（实测值） |
| 令牌发现 | `%LOCALAPPDATA%\MTool\wsConnectToken-15237`（48 B，权限=用户本地）；DLL 宽字符串 `\MTool\wsConnectToken-` + `SHGetKnownFolderPath` 导入 | `[推断]` 令牌文件绑定端口/会话，避免任意网页/进程直连本地 WS；**内容未读，不记录** |
| 首层握手 | `\\.\pipe\mtool-`（宽）；`WaitNamedPipeW`/`CreateFileW`/`ReadFile`/`WriteFile` 导入；`okmtool`、`handshake failed`、`failed to send handshake`、`incoming payload too large` | `[推断]` 先经命名管道做进程/会话握手或取令牌；管道名后缀未从字符串恢复 |
| 传输 | `ws://127.0.0.1:`、`HTTP/1.1`、`GET`、`Host:`、`Connection: Upgrade`、`Upgrade:`、`User-Agent:`、`Accept-Encoding: identity`、`WSAStartup failed`、`socket connect failed`、`only ws:// URIs are supported for native raw socket transport`；`mtoolsocket2`、`mtool-native/1.0` | `[观察]` 原生手写 WebSocket 客户端，仅允许本机 ws（不走 TLS/外网）；`[推断]` `mtoolsocket2` 为子协议、`mtool-native/1.0` 为握手/协议版本标识 |
| 鉴权 | 首包 `{"id":2,"type":0,"target":0,"cmd":"getAuthToken","args":[]}`；`"cmd":"auth"`；`unknown token`；响应 `"error":false,"type":1` | `[观察]` JSON-RPC 风格、带 `id`/`type`/`target`/`cmd`/`args`；`[推断]` 先从 MTool 取 auth token 再发 `auth` 命令，之后才允许业务命令 |
| 命令集 | `mtool_main`、`mtool_start`、`mtool_stop`、`eval`、`callScript`、`startTrsWatcher`、`nativeRichText`、`nativeCanvasText`、`configureRichText`、`configureCanvasText`、`getRichTextStatus`、`getCanvasTextStatus`、`getTranslationDomainStateStatus`、`findScriptEncryptionKey` | `[观察]` 命令名与部分字段；完整请求/响应 schema、字段类型未反汇编，不声称已完整恢复 |
| 其中 `findScriptEncryptionKey` | 字符串 `sample must be 16 bytes of hex`、`no key decrypts the sample`、`candidates`、`found`、`diagnostic` | `[观察]` 该命令尝试从进程内找 GDScript 加密密钥样本的候选密钥（`[推断]` 用于解密脚本/资源内容以便抓文本）；属参考软件功能分析，**GTBox 不应实现绕过加密/DRM 的功能** |
| 主线程调度/错误 | `Godot main thread has not processed window messages for`、`Could not post Godot task, Win32 error=`、`Godot main-thread task timed out`、`Godot window closed before the main thread ran the task`、`Backend probe failed`、`Game window is unavailable`、`Initialized Godot backend`、`main thread answered after` | `[观察/推断]` 原生桥用窗口消息（`RegisterWindowMessageW`/`PostMessageW`/`GetWindowLongPtrW`/`SetWindowLongPtrW`）把任务派发到引擎主线程，并设超时；这印证了**引擎 API/hook 必须在 Godot 主线程执行**，是 GTBox 设计线程模型的关键借鉴 |

**小结**：MTool 的通信是“本机进程内桥 ↔ MTool 主程序”的私有协议，用于**控制与配置（开/关、模式、字体、脚本 eval、状态）**与**文本/翻译事件**；不是向游戏喂翻译文件的文件/剪贴板机制。GTBox 无需兼容其协议，只需借鉴“主线程派发 + 本机会话鉴权 + 命令化控制”的架构。

### 2.4 可 clean-room 借鉴与不可照搬

| 可借鉴（事实/模式） | 不可照搬 |
|---|---|
| 版本分桶 + 探测失败即拒绝（fail-closed）；状态/诊断文件 | 其 DLL、内嵌 GDScript、协议常量/私有握手、字符串表（整体抄写） |
| 用 ClassDB/MethodBind 反射校验方法签名后再挂钩（防版本漂移） | 其运行时签名校准代码与 PMF 扫描算法实现 |
| 钩 `RichTextLabel::add_text/append_text` 与 `Font::draw_string*`；主线程窗口消息派发 | 直接复制其 hook 注入地址/偏移或依赖其桶文件名 |
| Godot 3 GDNative 的 “替换 Control 字体” 思路；Godot 4 SystemFont/FontFile 回退 | 其字体探测/重绘 GDScript 原文 |
| 本地回环 WS + 令牌 + RPC 控制面 | 其 `listenPort` 文件 / `%LOCALAPPDATA%\MTool\wsConnectToken-*` 协议与路径 |
| “原生 + 脚本”组合，脚本做节点遍历/字体替换/重绘，原生做低层 hook | `findScriptEncryptionKey` 等绕过脚本加密的能力（合规风险） |

---

## 3. RenpyThief 机制拆解

### 3.1 Ren'Py 路线（已知较成熟的部分）

- `injectors\RenpyHook64.dll` / `RenpyHook32.dll`（版本资源 `RenpyThief Hook v1.2.0.0`，`InternalName=RenpyThiefHook`）为高熵壳保护 DLL；`injectors\RenpyInject64.exe` / `RenpyInject32.exe` 是 C++（Boost.ProgramOptions）控制台注入器。
- 字符串与导入表明：支持 **test-mode**（自己 CreateProcess 启动游戏，用 SetWinEventHook/EnumWindows 等等待窗口可见后重试注入，`max-attempts`）与 **ren-mode**（对已运行 PID 注入）；错误提示 32/64 位不匹配（`Cannot inject into 32-bit process from 64-bit injector...`）；清单 `requireAdministrator`。
- 注入原语：`OpenProcess` + `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread`（`LoadLibraryW` 或 shellcode stub 等，具体启动例程未反汇编；导入含 `GetProcAddress`/`LoadLibraryW`，推断远程 LoadLibrary），另有 `QueueUserAPC` 导入备用。
- Host↔Hook IPC：命名对象 `Global\RenpyThiefSharedData`、`Global\RenpyThiefSharedDataMutex_Root`、`Global\RenpyThiefSharedDataMutex_%u`，配合 `OpenFileMappingW`/`MapViewOfFile`/`CreateEventW`；`injector\x64\RenpyInjector-x64.exe` 还导入 `CreateNamedPipeW`/`WaitNamedPipeW`/`WriteFile`/`ReadFile`。→ 经典“共享内存数据区 + 命名互斥/事件同步（+ 命名管道）”的 host-hook 通信。**共享区结构/消息格式未知。**
- `texthook.dll` 的 Ren'Py hook：`PyUnicodeUCS2_Format`/`PyUnicode_Format`（Py2）/`_PyUnicodeWriter_WriteStr`（Py3）/`python2X.dll`/`python3X.dll` → 直接挂钩 CPython Unicode 格式化/写入导出，提取 Ren'Py 文本。该做法对 Python 小版本/微软商店 Python/内嵌 Python 变化较敏感（Textractor 原逻辑）。`RPGMakerHook64/32.dll` 同族壳 DLL，另有 `injector\x64\RenpyInjector-x64.exe` 的 `RPGMaker XP` 字符串。
- 与 GTBox 现路线对比：GTBox `RenpyAdapter.cs` + 启动前写回/脚本注入不依赖运行时 Python 内部函数 hook，稳定性风险更低，但无法处理加密/动态拼接/无法静态提取的字符串。建议 **Ren'Py 仍以官方 `tl/<lang>` 翻译文件/官方 API 注入为主**，仅在用户显式选择“运行时抓文本（实验）”时才考虑自研 CPython 钩子或文本层 Bridge；不要复用 RenpyHook/RenpyInject 二进制或其共享内存布局。更稳的运行时方案是 Ren'Py 官方 hook：`config.translate`/`translate strings`、`renpy.change_language`、自定义 `config.text_tags`/`config.replace_text` 回调（若运行时注入一段 .rpy 或 overlay）。

### 3.2 Godot 路线

**观察事实**：

1. `trans\engines\godot\Godot_x64.dll`：x64、18.26 MB、PE 导出名 `winmm.dll`、176 个导出全部转发系统 `winmm.*`；版本资源 `RenpyThief Godot Hook`、`OriginalFilename=winmm.dll`、`InternalName=GodotHook`；导入极小且含 TLS；节 `.detourc/.detourd`（Detours 命名痕迹但被壳覆盖），单一大高熵节 7.765；overlay 27.8 KB 证书表。**未解壳，内部 hooks/通信未知。**
2. `texthook.dll`（Textractor 改版）：包含 `Textractor: INSERT Godot_add_text_X64 Hook`、`Textractor: INSERT Godot_RichTextLabel_set_text_X64 Hook`、`vnreng:Godot_x64: pattern not found`、`RichTextLabel_add_text`/`RichTextLabel_set_text` 特征名，并把 `libgodotsteam*.dll`/`Godot Engine` 用作识别。x64 版本（位于 `injector\x64\`）才是可注入 64 位 Godot 的；根目录 `texthook.dll` 是 x86（不支持 x64 Godot 进程）。
3. `settings.ini`：`translateType=1`、`translateMode=1`、`gptRealTime=0`、`copySelfToGamePath=1`、`delayInjectSec=3`、`lastInjectPath=...ponedec-pinkie`；`injecthistory.db` 一条 `pone.exe` 记录（2026-12-12 02:47:46，88 秒）。当前游戏目录不存在，无法检查 `winmm.dll` 投放或 hook 日志。

**推断**：
- RenpyThief 对 Godot 至少有两条独立技术：**(a) `Godot_x64.dll` 作为 `winmm.dll` 代理 DLL 被游戏加载**（引擎/游戏通常会加载 winmm 做音频，代理转发保持兼容，DllMain 内挂钩 Godot 文本渲染/字符串函数并可能与主程序共享内存/管道/本地网络通信）；**(b) `texthook.dll`（Textractor 改版）注入后用特征码扫描 `RichTextLabel::add_text/set_text`** 抓取原文，经 Textractor 管道（`\\.\pipe\TEXTRACTOR_HOOK`/`TEXTRACTOR_HOST`）回传宿主，再由 RenpyThief 翻译并在悬浮窗显示或回填。二者可能分工（新方案用代理 DLL 实时替换、旧/通用方案用 Textractor 抓取），也可能只有其中一条用于 Godot；**静态无法确认 `ponedec-pinkie` 那次命中哪条**。历史库没有 hook/OCR/GPT 成功标志；`gptRealTime=0` 表示未开启 GPT 实时，不能推出“没用实时翻译/回填”。
- **文本回传/回填 vs OCR/悬浮窗**：都有。引擎 hook/代理路径属于“进程内抓文本 + 外部翻译回传/回填”；`CLI.exe`（RapidOCR-json）、`ocrHotKey`/`ocrRecognizeHotKey`/`ocrTriggerMode`/`ocrLanguage`/`clipboard window` 配置属于 OCR/剪贴板/悬浮窗备用路径。**不是纯 OCR，也不是单一悬浮窗**。
- **风险点**：`texthook.dll` 源自 Textractor（GPL 代码）+ RenpyThief 自有修改；`Godot_x64.dll` 为壳保护商业组件且通过 `winmm.dll` 同名代理影响系统 DLL 搜索，可能被反作弊/杀软/SmartScreen/EULA 视为风险；`Global\` 共享内存/互斥命名是全局命名空间，其他本机进程可枚举，隔离性弱。GTBox 不应复制。

### 3.3 Unity 线索（参考）

`texthook.dll` 含大量 Unity 文本钩子字符串：Mono `TextMeshProUGUI_set_text`、`UGUI_set_text`、`NGUI_set_text`、`NaninovelRevealableText_set_text`；IL2CPP `TMPro_set_text`/`SetText`、`il2cpp_domain_get`/`il2cpp_class_from_name`/`il2cpp_resolve_icall`（`Textractor: IL2CPP API resolved '%s.%s' via assembly #%zu @ 0x%p`）、BakinPlayer ShowMessage 等。`trans\x64`/`trans\x86`/`trans\mono_x64`/`mono_x86` 是 BepInEx+doorstop（`winhttp.dll`、`doorstop_config.ini`、BepInEx）分发包；说明 RenpyThief 对 Unity 同时有 BepInEx 与文本 hook 路线。GTBox 已支持 XUnity/BepInEx，继续走开源 XUnity 为主更稳妥。

---

## 4. 对 GTBox 的具体路线建议

### 4.1 现有底座（只读核对）

| 引擎 | GTBox 现状（文档/源码） | 主要缺口 |
|---|---|---|
| Godot | `GodotAdapter.cs` 读 pck/内嵌 pck、文本/JSON/CSV/tres/tscn 定长或重打包写回；`GodotOverlay.cs` 生成覆盖包并用 `--main-pack` 启动；`GodotAdapter.cs` 注明仅适用于导出时允许路径覆盖的构建，`.scn/.res/.gdc` 只能定长替换 | 加密/内嵌/新格式/4.5+ `.gdc`、禁用覆盖路径、动态拼接/运行时文本、字体缺字均无能；**没有 Godot 进程内文本钩子** |
| Unity | `XUnityInstall*`、`UnityXUnity.cs`、`XUnityBackendServer.cs` + BepInEx/XUnity 自动安装与译文导出 | 依赖外部 XUnity 安装成功；IL2CPP/TMP 版本/font fallback/反作弊环境仍失败；无自研原生 IL2CPP fallback |
| Ren'Py | `RenpyAdapter.cs`、`RenpyCheats.cs`、`RenpyTranslationOverlay.cs`，启动前写回/脚本注入 | 动态/加密/未提取文本；无运行时桥（可不做） |
| 通用原生 | `native\locale\hook`（Rust cdylib，x86/x64，自研最小 x86/x64 inline Detour，`DllMain` 安装 hooks，环境变量传令牌/回执路径，`GTBOX_OWN_LOCALE_*`）；`NativeAgentInjectorProgram.cs`/`RgssInjectionClient.cs` 用 `CreateRemoteThread(LoadLibraryW)` 注入；H2 本地翻译服务（`/h2/translate`，token/Origin/预算 429/缓存/断开取消） | 现有 Rust hook 是日区 NLS/时区钩子，不是文本钩子；但 **cdylib 构建/注入/回执/日志/回滚框架可直接复用** |

### 4.2 Godot 最短落地原型路线（推荐：自研 `GodotBridge`，分阶段、可回退）

**设计原则**：不改游戏原始可执行文件/PCK；只在用户显式“以实时注入运行”时投放 GTBox 自研 DLL；DLL 加载即安装最小观测 + 可停止；未支持的 Godot 版本/架构/保护进程直接拒绝并回退现有 PCK/OCR；主线程执行引擎 API；译文本地/远程异步，不阻塞游戏帧。

#### P0（3–5 个工作日，先证伪）— 在自有/开源 Godot 测试工程上建立“能加载、能识别、能抓一条日志”

- 选 x64 **Godot 4.1–4.4 标准版导出工程**（4.x 为主；3.x 另开桶），自建最小场景：`Label`、`RichTextLabel`（bbcode）、`Button`、自绘 `Control._draw()` 调 `draw_string`；分别显示英文/日文、自定义字体、带 BBCode 颜色/占位符文本。
- 搭 `native\godot_bridge`（Cargo cdylib，x64；复用 `native\locale\hook` 的 `DllMain`→`CreateThread`、环境变量 `GTBOX_GODOT_TOKEN`/`GTBOX_GODOT_PORT`/`GTBOX_GODOT_LOG`、回执文件模式；不要修改 `native\locale` 现有语义，新 crate 独立）。
- 用 GTBox 现有启动器思路（`CREATE_SUSPENDED`+远程 `LoadLibraryW`，或 `CreateRemoteThread` 注入，需在目标主线程初始化前/主窗口可见后都可测试）加载；DllMain 仅做最小化初始化，重活放工作线程，等主线程就绪。
- **最小可行文本点验证顺序**：
  1. **注入 GDScript / GDExtension 观察器**：先证明能通过 Godot 公共 API 在进程内运行脚本：遍历 `SceneTree.root`，收集 `Label`/`RichTextLabel`/`Button`/`LineEdit` 的 `text`/`get_parsed_text()`、类名、`instance_id`、`translation_domain`，写 `GTBOX_GODOT_LOG` 回执。此步不 hook、不替换，风险最低，可先检验加密/打包/脚本引擎可用性。
  2. **RichTextLabel 钩子**：参照公开 Godot 源码/ClassDB 签名，用自研 detour 挂 `RichTextLabel::add_text`/`append_text`（如 3.x 可加 `set_text`），只记录调用并**无条件调用原函数**（观测模式）；确认参数 String 解码（Godot 4 `String` 为 char32_t 宽字符；用引擎 `string_to_utf8_chars` 或 `String::utf8()` 等价物，不能假设 std::string）。
  3. **Font 画布钩子**（先单个 `draw_string`）：定位 `Font::draw_string` native target（ClassDB MethodBind 反射+签名校验；或者对 `libgodot`/exe 做版本内特征扫描），用探针字符串校准 ABI；先仅记录（draw 调用不改变输出）。成功后再考虑替换文本参数。
- **验收（P0）**：日志能稳定列出测试工程文本；开启/关闭/卸载不崩溃；对未知 Godot 版本拒绝且游戏不受影响；原函数返回值/绘制结果在观测模式保持不变。若 P0 走不通（加壳/加密/反调试），停止投入，保留 PCK/OCR。

#### P1（2–3 周）— 自研本地桥 + 译文替换 + 字体回退 + 状态机

- **进程内模块划分**（Rust cdylib 内）：
  - `capture`：文本事件采集（`RichTextLabel::add_text/append_text`，随后 `Font::draw_string*`）；维护“原文→稳定 key”缓存（如 `sha1(原文)` 或递增 ID，原文保留在游戏侧只作回填查表）；过滤纯 ASCII 数字/控制码/空白/已译文本，防重入（线程本地标志）；对带 BBCode 标记文本，先抽出可见字符、保留 `[tag]`/`[img]`/占位符，翻译后还原（参考 MTool 的 marker replacements 思想但独立实现）。
  - `render`：若走 **RichTextLabel 替换模式**，将译文通过引擎 `string_new_with_utf8_chars` 转成新 `String` 并调用原 `add_text/append_text`（或 `set_text`）；若走 **Font 绘制模式**，仅在 `draw_string*` 替换文本参数（不改排版测量函数会错位，需要同步考虑 `get_string_size*` 或接受初始布局偏差）；每次替换后标记该节点 `_gtbox_needs_redraw`，主线程下一帧重绘。
  - `script`：内嵌 GDScript（自有实现，不抄 MTool）：遍历 SceneTree 注入 `node_added` 监听、替换 `Control` 字体（Godot 4：`SystemFont`/`FontFile.load_dynamic_font`；Godot 3：`DynamicFont` + `DynamicFontData`）、记录原字体避免破坏游戏后期换字体；提供 `redraw` 入口；翻译域监听（可选）。
  - `ipc`：**首选回环 WebSocket/HTTP（仅 `127.0.0.1`）**：会话启动时 GTBox 在 `127.0.0.1:0` 开端口（或复用 H2 端口），生成 128-bit 随机 token 通过**环境变量或注入后共享内存/管道**传给 DLL（不要像 MTool 写 Global 可读文件），DLL 用 Ws2_32/自实现 websocket 或最简 TCP+JSON 帧连接；请求 `{"type":"text","key":...,"source":"...","domain":...}`；GTBox 复用自己的 Provider/缓存/术语/预算，流式/异步返回 `{"type":"translation","key":...,"text":"..."}`。心跳/断线重连；游戏退出/GTBox 关闭即停。**无需与 MTool/RenpyThief 协议兼容。**
  - `mainthread`：所有 Godot 对象访问、hook 安装与回填只在主线程；网络/翻译在后台线程；主线程任务用 `PostMessage` 到游戏窗口/消息循环或引擎 `call_deferred` 等价物派发，带超时与取消（借鉴 MTool 的线程安全教训：`reentrant`/`foreignThread`/`mainThreadId`）。与 GTBox H2 一致采用**永不阻塞帧**：未命中先返回原文并异步请求，译文就绪后触发重绘/重调；如需第一帧即中文可对预翻译项目先用离线词典（PCK 扫描/提取缓存）预热。
  - `fonts`：缺字检测（`Font.get_available_chars`/`has_char` 等价物）→ 仅当当前字体无中文时替换或添加 fallback；用户可配置中文字体路径；保留原字号/行高/描边；提供失败回滚开关。
  - `receipt`：向 `%LOCALAPPDATA%\GTBox\logs\godot-bridge-<pid>.json` 写版本、已安装钩子名、失败原因、最后心跳、捕获/回填计数、是否降级；GTBox UI 显示实际状态，而不是仅“启动成功”。
- **宿主接线**：`RuntimeHostPlanner`/`GodotAdapter` 增加“启动方式：实时注入（实验）/覆盖包（兼容）/OCR 悬浮（保底）”；注入模式在 `NativeEmbedSession` 启动游戏前启动 GTBox 本地桥服务并传入令牌/超时；关闭游戏时停桥。默认保持现有 PCK 路线，注入为显式开关。
- **验收（P1）**：在 2 个标准 Godot 4.x 测试工程 + 1 个真实单机游戏（用户自有副本）上：20 分钟连续跑图/对话/存档/切场景不崩溃；捕获并回填中文字符串 ≥ 4 个控件类型；切回原文/停用后游戏恢复；无译文字体不方块；GTBox 杀掉后游戏不崩；未知版本/32 位/x86 不影响现有路线。

#### P2（4–8 周）— 多版本/字体/稳定性硬化，Godot 3 桶

- 分桶：先 4.1–4.4，再 4.5–4.7（签名 `oversampling` 漂移，需类似 MTool 的签名 hash 校验与 ABI 探针，失败则只启用 RichTextLabel 模式/退回脚本模式）；Godot 3.0–3.5 单列 GDNative/GDScript 字体+RichTextLabel 桶，架构不同不混写。
- 启动时序：CreateProcess suspended → 注入 → 恢复主线程 vs 窗口可见后注入（DLL 代理不可取；GTBox 用自研注入器，不投放 `winmm.dll` 代理避免污染系统 DLL 搜索/杀软误报）；对反调试/CRC 自检/加壳游戏检测失败立即退出。
- 崩溃隔离/回滚：预检游戏是否在线/反作弊/内核保护；不在受保护进程注入；对每个钩子保留 original trampoline 与一键卸载；异常处理不得吞掉游戏崩溃信息；版本化回执；灰度开关。
- 字体与富文本：BBCode 标记、占位符 `%s`/`{0}`/`\n`、按钮多行、TMP/自定义绘制、描边/阴影、动态字体 fallback、UI 自动换行/溢出、`RichTextLabel` 可见字符提取。
- **工作量粗估（不确定度 ±50%）**：P0 3–5 天；P1 2–3 周（1 名熟悉 C++/Rust + Godot 源码的工程师）；P2 4–8 周，含多版本测试。相比继续扩展现有 PCK 修补，这是新增原生子系统，但比复制参考软件合法且可控。

#### 备选路线对比（Godot）

| 路线 | 原理 | 优点 | 缺点/风险 | 建议 |
|---|---|---|---|---|
| A. 现有 PCK 覆盖/写回 | `gtbox_overlay.pck` + `--main-pack` 或重打包 | 成熟、稳定、无注入风险 | 对路径覆盖保护、加密 PCK、新 `.gdc`、动态文本、内嵌 exe 都受限；字体缺字 | 保留默认/回退 |
| B. 自研原生文本钩子（推荐主线） | 注入自有 x64 DLL，钩 RichTextLabel/Font，内嵌 GDScript 做节点/字体，本地桥翻译回填 | 不依赖 PCK 覆盖开关；覆盖动态文本；与 MTool 成功机制同源但独立实现 | 版本 ABI 风险、主线程/崩溃、需处理字体和富文本；仅 x64 4.x 起步 | **先做 P0 验证** |
| C. 官方 GDExtension/自动加载扩展 | 给游戏加 `.gdextension` 或 autoload GDScript | 使用公开扩展规范、无内联 hook | 需要能改/覆盖游戏工程或 PCK 才能被引擎加载；导出模板可能禁扩展；加密/内嵌 PCK 受限 | 可作为已有 PCK 路线增强，难作通用注入主路 |
| D. 代理 DLL（`winmm.dll`/`version.dll`） | 复制代理 DLL 到游戏目录，借正常加载执行 | 不需远程线程（规避部分注入检测） | 改游戏目录、杀软/反作弊高风险、与其他代理冲突、参考软件壳组件不宜复制 | 不推荐 GTBox |
| E. OCR 悬浮 | 截屏识别+浮窗回填 | 无游戏兼容性风险 | 延迟/准确率/排版差、独占全屏/多屏 DPI 问题 | 最后兜底（GTBox 已有 H1） |

### 4.3 Unity 下一步（具体）

1. **默认继续 XUnity/BepInEx 开源路线**：但把“安装成功”从只看文件存在改为真机回执：BepInEx `LogOutput.log` 出现 XUnity 版本行、游戏内翻译端点收到 `/translate` 请求、`BepInEx\Translation\<lang>\*.txt` 回写成功。现 GTBox `XUnityBackendServer` 已有，补齐 Unity 版本/Mono/IL2CPP 检测与安装失败原因展示。
2. **XUnity 失败时的自研 fallback（可选，晚于 Godot P1）**：参考 `texthook` 暴露的公开事实但不抄代码——IL2CPP 进程先找 UnityPlayer 导出的 IL2CPP API（`il2cpp_domain_get`、`il2cpp_class_from_name`、`il2cpp_resolve_icall` 等），解析 `TMPro.TMP_Text.set_text`/`UnityEngine.UI.Text.set_text` 方法指针，在主线程挂 detour；Mono 进程解析 `Assembly-CSharp.dll`/`mscorlib` 导出（`mono_*`）或直接用类名字符串定位。文本 key→译文缓存与 Godot 桥共用协议。优先 TMP `set_text`/`SetText`（社区验证最多），不要先碰 NGUI/游戏专用类。
3. **字体/缺字**：XUnity 侧配置 TMP fallback 字体/自定义中文字体（GTBox 已有 `TMP` 字体路径设置）；自研 fallback 必须同步处理 TMP 材质/字形图集/SDF，不要只改字符串导致方块。禁止用于带反作弊的在线游戏。

### 4.4 Ren'Py 下一步（具体）

1. **保留并优先官方机制**：以 `game/tl/<lang>/` 的 translate 文件/覆盖层生成 + 启动脚本切换语言为主，尽量不注入；对加密/动态文本用 Ren'Py 公开的文本标签/`config.replace_text`/`translate strings` 回调在启动补丁层扩展，不碰 CPython 内部函数（避免像 texthook 那样绑定 Py2/Py3 私有 ABI）。
2. 若确需运行时抓取：作为“实验：实时文本桥”，自研注入 x64 DLL + 以 Ren'Py 公开 Python C API（`PyUnicode_AsUTF8AndSize` 等）或 Ren'Py 文本事件（对话回调）为接口；不复制 RenpyHook/RPGMakerHook 壳 DLL、不复用 `Global\RenpyThiefSharedData` 布局。考虑到 Ren'Py 静态提取成功率高，此项优先级低于 Godot 实时注入。
3. 兼容性门禁：Ren'Py 7/8、Py2/Py3、32/64 位分别测试；失败自动回退写回/OCR。

---

## 5. 风险、合规与验证清单

### 5.1 合规/法律风险

- **商业软件逆向边界**：本次仅只读元数据/字符串用于互操作性与可行性研究；**不复制、不反编译、不绕过商业壳、不再分发**任何参考 DLL/EXE 或其内嵌 GDScript/协议表。GTBox 发布物不得包含 MTool/RenpyThief 文件名、令牌文件路径、共享内存名、壳组件或源码派生。
- **GPL**：`texthook.dll` 含 Textractor（Artikash，GitHub 公开项目，GPL-3.0）的代码/字符串/管道协议；即使获取上游源码也不应直接并入 MIT 的 GTBox。GTBox 若需要多引擎 hook，应独立实现；确需用 GPL 组件须单独进程/单独发布并履行 GPL 义务（建议直接避免）。
- **反规避与 DRM**：MTool 的 `findScriptEncryptionKey` 等功能可能触及绕过脚本加密；GTBox 不实现解密/绕保护，仅处理游戏正常运行的文本显示层。不得注入带内核反作弊/完整性校验的在线游戏；只对用户有权修改的本地单机游戏，并提示可能违反游戏 EULA/影响成就/存档。
- **安全设计**：本地桥仅绑 `127.0.0.1`，随机高熵 token、Origin 校验、请求大小上限、短超时、无任意文件读写/远程命令；`eval/callScript` 类能力（如以后提供）仅限 GTBox 自己签名/内置脚本，不接收外部未认证输入；参考 MTool 的 `%LOCALAPPDATA%` token 文件可读性/全局共享内存命名是反例。

### 5.2 技术风险

| 风险 | 证据来源 | 缓解 |
|---|---|---|
| Godot 版本 ABI 漂移（4.1–4.7 方法签名/参数个数变化） | MTool `Font signatures from 4.1--4.7`、`oversampling`、大量校准失败字符串 | 启动时按版本/签名 hash 探测；只对已知版本启用对应 hook；失败仅用脚本/PCK/OCR |
| 运行时崩溃/卡死/存档损坏风险 | 内联 hook + 主线程重入；MTool `main-thread task timed out`、`foreignThread`/`reentrant` 计数 | fail-closed；观测模式先行；主线程派发+超时+取消；异常回滚；不在存档/过场高峰强制阻塞；自动化长稳+存档回归 |
| 字体缺失/换字体/富文本破坏 | MTool/RenpyThief 都投入大量字体逻辑；GTBox 文档也列缺字限制 | 检测缺字后 fallback；保留原字体/字号/描边；BBCode/占位符保护；用户可关字体覆盖 |
| 杀软/游戏保护误报 | 远程线程/内联 hook/代理 DLL 常见；参考 DLL 均被壳或签名 | 不自签/不伪装系统 DLL；代码签名 GTBox 组件；可解释的安装/卸载；不注入受保护进程；保留未注入路线 |
| 多线程/局部化 | MTool 窗口消息主线程派发；脚本只主线程 | 严格主线程模型；网络/翻译后台化；禁止在 hook 内分配重锁/调用托管 GC |
| 泛化到真实游戏失败 | 参考 `Godot_x64.dll` 未解壳、成功样本目录已不存在；GTBox 既往记录只见过 PCK/OCR | P0 先在自有测试工程证伪；再选 2–3 个用户自有单机游戏灰度；不以参考软件“能成功”直接承诺 GTBox 兼容 |

### 5.3 最小验证方法（建议直接照做）

1. **隔离环境**：GTBox 使用 `GTBOX_DATA_DIR` 指向临时目录；游戏用用户自有备份副本；不接真实付费 Provider（用本地 Fake 翻译 HTTP/回显），不登录、不上传。
2. **Godot 4 P0 场景**：自制最小 Godot 项目 + 一个开源 demo，导出 Windows x64 release；用 GTBox 注入观测版 Bridge，断言日志中出现 `Label`/`RichTextLabel`/`Button` 文本与 `Engine.get_version_info()`；对比注入前后游戏截图/OCR 确认画面未变（观测模式无副作用）。
3. **回填测试**：Fake 翻译返回 `【译】...`；断言游戏画面出现中文（截图/OCR 或测试工程自身写日志回调），停用后恢复原文；切场景/读档 50 次无崩溃；退出游戏/退出 GTBox 各 10 次无残留进程。
4. **未知版本/32 位/壳保护样本**：断言拒绝注入并回执原因（如 `unsupported_version`/`protected_process`），不启动游戏或安全退出，现有 PCK/OCR 路线仍可用。
5. **Unity/Ren'Py 回归**：仅补齐失败原因/回执测试，不先扩展新功能（符合用户“停止加功能、聚焦稳定性”的新方向）。

---

## 6. 未决问题（需后续动态/源码级工作）

1. `Godot_x64.dll`（RenpyThief）内部到底钩哪些 Godot 函数、走 WS/HTTP/共享内存/管道哪条、是否回填游戏文本——因壳保护未解壳，未观察。
2. `ponedec-pinkie` 那次成功究竟由 `Godot_x64.dll` 代理、`texthook.dll`、OCR/悬浮窗中的哪条路径完成——游戏目录已不在，历史库无字段。
3. MTool 通用 `GodotHook.dll` 被注入的确切方式（`inject.exe`/`PIDDLLInject64.exe`/启动器挂钩/`relaunch of own exe`）及其从进程内加载桶的完整调用序列——无 Ghidra 反编译/无动态观测，仅字符串与导入支持。
4. MTool JSON 命令完整 schema、WebSocket 握手字节序/令牌交换细节——只恢复常量与命令名；若只做独立实现则无需完全还原。
5. MTool 4.x 桶对 `TextServer`/`shaped_set_span_update_font` 的精确用途、`TranslationServer` domain 探针的私有偏移算法——需反汇编/动态验证，GTBox 不应依赖此类私有布局。

---

## 7. 证据索引（短节选与原始位置）

- **主报告**：本文件 `docs/evidence/reference-hook-analysis-2026-12-21.md`。
- **短字符串/导出/结构节选**：[reference-hook-strings-2026-12-21.md](reference-hook-strings-2026-12-21.md)（含全部样本 SHA-256、字符串偏移、SQLite 表结构、配置节选）。
- **REA 证据 ID**：见 §1.3（`ev_3e4a…4513`、`ev_c874…7ef`、`ev_f39a…6d6c`、`ev_24c9…e251`、`ev_85b9…4f8`、`ev_7a72…1a54`）。
- **只读原始路径**：`H:\Game\Other\MTool\Tool\loaders\{GodotHook.dll,GodotHook_3_0_0.dll,GodotHook_4_1_0.dll,PIDDLLInject64.exe,listenPort}`；`%LOCALAPPDATA%\MTool\wsConnectToken-15237`（仅文件名/大小）；`H:\Game\Other\游戏一键汉化工具\{settings.ini,userdata\injecthistory.db,trans\engines\godot\Godot_x64.dll,injectors\*,injector\x64\*,texthook.dll,trans\CLI.exe}`。
- **GTBox 只读参照**：`native\locale\hook\src\{lib.rs,detour.rs}`、`native\locale\hook\Cargo.toml`、`src\GTBox.Core\Engines\GodotAdapter.cs`、`src\GTBox.Core\NativeMemory\NativeAgentInjectorProgram.cs`、`src\GTBox.Core\NativeMemory\NativeMemoryAssets.cs`、`src\GTBox.App\RgssInjectionClient.cs`、`docs\运行时宿主-Unity与Godot-2026-12-14.md`、`docs\设计决定-注入优先-作弊-OCR-2026-12-12.md`、`LICENSE`。

> 说明：本报告未修改上述任何原始文件；写入仅限 `docs/evidence/reference-hook-analysis-2026-12-21.md` 与 `docs/evidence/reference-hook-strings-2026-12-21.md`。
