# 参考软件静态证据节选（2026-12-21，只读）

> 配套报告：[reference-hook-analysis-2026-12-21.md](reference-hook-analysis-2026-12-21.md)。本文件只保存**短字符串/导出/结构证据**，不含商业 DLL/EXE 副本，不含令牌、用户名、口令散列、硬件标识或任何用户游戏存档内容。
> 方法：只读 PE 元数据/导出/导入解析、ASCII 与 UTF-16 字符串节选。未加载、未执行、未联网调用参考软件；未做反汇编/反编译（REA Ghidra 因本机 JDK 临时目录自检被拒不可用）。

## 一、样本身份（SHA-256 与大小）

| 样本（参考安装目录内相对路径） | 字节 | 架构 | SHA-256 |
|---|---:|---|---|
| `MTool\Tool\loaders\GodotHook.dll`（通用调度） | 241168 | x64 | `c8eb024510e0256e2a5281fdacc8b51cd3180b5dcce85af2aa872674f6c4fbe7` |
| `MTool\Tool\loaders\GodotHook_3_0_0.dll` | 711696 | x64 | `226fa6224f48bee9c1f627b8c0de8808054c5d99968ca9d6dab6cc4bc622c552` |
| `MTool\Tool\loaders\GodotHook_4_1_0.dll` | 813072 | x64 | `4575b51aecd71a35bc18e92665e83d5aa86dee4d45a50affc96cced30e850d4f` |
| `MTool\Tool\loaders\PIDDLLInject64.exe` | 43904 | x64 | `8e4d0f0bab3cb9d9b3682e0fd3248c6c8ac9924ddee06bc45e997ce9b7561aa8` |
| `游戏一键汉化工具\trans\engines\godot\Godot_x64.dll` | 18258640 | x64 | `4fee6efbcc5b2bd34075c52fe960064988a1a89b1f09bd8652fb176db25c2255` |
| `游戏一键汉化工具\injectors\RenpyHook64.dll` | 21676880 | x64 | `445ed479cf97815347d68f227df4c019ad209aa206f2411a958b399a8e555b88` |
| `游戏一键汉化工具\injectors\RenpyHook32.dll` | 15583056 | x86 | `f1e216fd075be44c4543173e86815ff37cb4e46e3f6fe40e0a2a93806b08c78f` |
| `游戏一键汉化工具\injectors\RPGMakerHook64.dll` | 20090704 | x64 | `9e0637a42ddf5a7deb9cf4f5ccdd52aa34d110988807043ee99d29c2322d6e56` |
| `游戏一键汉化工具\injectors\RPGMakerHook32.dll` | 15100240 | x86 | `667961e7e224a5b642af3346cc35d25a7f767996bfb1a5be93c2d6fb84ad9019` |
| `游戏一键汉化工具\injectors\RenpyInject64.exe` | 549712 | x64 | `622b2a039544fe9c5949206bcaa0bf9c5758f29180d571ba67e006d84f59da32` |
| `游戏一键汉化工具\injectors\RenpyInject32.exe` | 459088 | x86 | `572c15eddfc2c9aed45fa3b64f137c6dea3bed2ae6c6397f494a4c91e300c7b3` |
| `游戏一键汉化工具\injector\x64\RenpyInjector-x64.exe` | 1221088 | x64 | `6053d45d5110cbcab457e8dff0f5fe8cf9be4f693c58f1dba66dff753c2f51d2` |
| `游戏一键汉化工具\injector\x64\texthook.dll` | 759264 | x64 | `d5af964bbfcb1673da1a955c78ade71ef5adec8d1e34d2283cc12613dded5641` |
| `游戏一键汉化工具\texthook.dll` | 878568 | x86 | `4f299f527b49f9faea660e9f1de575a801e8d5254244191783ef1e3d102e8495` |
| `游戏一键汉化工具\trans\CLI.exe` | 16849920 | x64 | `616bd43a4672ee9fcf4d1ca607d7d9ec413b45d489482064d97e00a7efa9d76e` |
| `游戏一键汉化工具\RenpyThief.exe` | 64801520 | x86 | `ddacb92fe10214c2d10d6e621ab2cd68cd3e9e29099ddf88c998e86140b22cfd` |
| `游戏一键汉化工具\trans\launcher\RenpyThiefLauncher.exe` | 8554744 | x86 | `2a55169527a5b2df5fd0dd078f129bbc2bbf4dad3e990b405fffad2a7b9c7b9c` |

另有 `MTool\Tool\loaders\inject.exe`：154,923,520 B，文件头 `4D 5A`，SHA-256 `f7ee73f556e532e64f6ba29d4d3d2e75135adc868a8beb25a445a16498a09ffe`（仅只读文件头/哈希；本机 Python 打开该文件报 OSError 22，未深入解析）。

## 二、MTool GodotHook 家族

### 2.1 导出表（REA 核对）

- `GodotHook.dll`：无导出目录（REA `inspect_native_exports`，证据 `ev_3e4ac65fe1960978e9d0f8cf75bee306fd02e163e34e06afb440d39e22c54513`）。导入仅 `USER32.dll`（`GetWindowThreadProcessId`/`EnumWindows`/`IsWindowVisible`）与 `KERNEL32.dll`（97 项，含 `LoadLibraryW`/`LoadLibraryExW`/`GetProcAddress`/`CreateProcessW`/`VirtualAllocEx`/`WriteProcessMemory`/`CreateToolhelp32Snapshot`/`QueueUserAPC`/`SuspendThread`/`ResumeThread` 等；证据 `ev_c874dc1a9524d106c71fcfe56a20940532d2d8b8212a0d5cea510aa48f8f77ef`）；加载配置仅声明 CFG 桩（`ev_f39a31eb9aca25651c25be99ec1416a1b556f6862e9c8bc184b64f54fef66d6c`）。

- `GodotHook_3_0_0.dll` 导出 6 个（REA `ev_24c97d61170a5ae1323f00b79de201e230d90a0d0b545e575362b5732950e251`）：

| 名称 | RVA |
|---|---:|
| `ProbeGodotVersion` | 0x1550 |
| `StartGodotHook` | 0x1570 |
| `StopGodotHook` | 0x1580 |
| `godot_gdnative_init` | 0x423c0 |
| `godot_gdnative_terminate` | 0x423f0 |
| `godot_nativescript_init` | 0x42410 |

- `GodotHook_4_1_0.dll` 导出 4 个（REA `ev_85b9032dcd664b05844971f489944716d4c81720ce1ea4ed80c96eed4840f4f8`）：

| 名称 | RVA |
|---|---:|
| `ProbeGodotVersion` | 0x16a0 |
| `StartGodotHook` | 0x16c0 |
| `StopGodotHook` | 0x16d0 |
| `mtool_gdextension_init` | 0x464d0 |

导入（自研 PE 解析）：两者都为 x64，导入 `USER32.dll`(10 项，含 `RegisterWindowMessageW`/`PostMessageW`/`GetWindowLongPtrW`/`SetWindowLongPtrW`/`EnumWindows`)、`WS2_32.dll`(10 项：ordinal `#3/#4/#16/#19/#21/#22/#23/#115` 与 `getaddrinfo`/`freeaddrinfo`)、`DWrite.dll!DWriteCreateFactory`、`SHELL32.dll!SHGetKnownFolderPath`、`ole32.dll!CoTaskMemFree`、`KERNEL32.dll`(111 项，含 `WaitNamedPipeW`、`CreateFileW`、`CreateThread`、`VirtualProtect`、`OpenThread`/`SuspendThread`/`ResumeThread`/`GetThreadContext`/`SetThreadContext`、`GetLocalTime` 等)。

### 2.2 通用 `GodotHook.dll` 调度字符串

ASCII（文件偏移为节选自 `strings` 的偏移）：

```
00026230 relaunch of own exe: pid %lu, GodotHook %s
00026238 CreateProcessW
00026290 engine startup timed out
000262c0 load failed, Win32 error 
000262e0 : resolving engine and waiting for the game main thread (see godot-hook-runtime.txt)
00026300 probing bucket 
00026348 does not cover Godot %u.%u.%u
00026368 loaded bucket %u.%u.%u for Godot %u.%u.%u
000263c0 no GodotHook_*_*_*.dll
000263d8 no compatible GodotHook version bucket found: 
```

UTF-16LE：

```
\godot-hook-status.txt
\GodotHook_*_*_*.dll
GodotHook_%u_%u_%u.dll
```

### 2.3 Godot 4 桶（`GodotHook_4_1_0.dll`）关键字符串

```
Godot 4 backend requires Godot 4.1 or newer
Godot 4 GDExtension resolver failed: get_godot_version (
get_godot_version / string_new_with_utf8_chars / string_name_new_with_utf8_chars
variant_get_type / variant_call / global_get_singleton / classdb_construct_object
classdb_get_method_bind / callable_custom_create / object_method_bind_ptrcall
Godot 4 primary TextServer is unavailable
TextServerManager / get_primary_interface / shaped_text_add_string / shaped_set_span_update_font
ClassDB MethodBind lookup failed or is unreadable / MethodBind vtable is unreadable
Font native argument/return calibration failed / Font text ABI is not stable across probe strings
MH_Initialize failed:  / MH_CreateHook failed:  / MH_EnableHook failed: 
MH_CreateHook(add_text) failed:  / MH_CreateHook(append_text) failed: 
MH_EnableHook(RichTextLabel) failed: 
get_string_size / get_multiline_string_size / draw_string / draw_string_outline / draw_multiline_string / draw_multiline_string_outline
GDExtension.open_library failed, Godot Error= 
GDExtension.initialize_library did not register the bridge
Could not construct GDExtension
MToolTranslateBridge / classdb_register_extension_class / classdb_register_extension_class_method / object_set_instance
_mtool_native_rich_text_enabled / _mtool_native_rich_text / _mtool_domain_state_probe_a / _mtool_domain_state_probe_b
getTranslationDomainStateStatus / Translation domain state reader / get_translation_domain / set_translation_domain
FontFile / load_dynamic_font / SystemFont / Font.get_rids / fontPath
Unknown Godot command: 
```

命令/协议相关字符串（命令名可见，完整 JSON 参数结构未反汇编）：

```
ws://127.0.0.1:  /  only ws:// URIs are supported for native raw socket transport
mtoolsocket2  /  mtool-native/1.0  /  okmtool  /  failed to send handshake  /  handshake failed
{"id":2,"type":0,"target":0,"cmd":"getAuthToken","args":[]}
"cmd":"auth"  /  "error":true  /  ","error":false,"type":1}
\\.\pipe\mtool-        （UTF-16LE）
\MTool\wsConnectToken- （UTF-16LE，前有反斜杠；模块用 SHGetKnownFolderPath 解析 LocalAppData 后拼接）
\listenPort            （UTF-16LE；MTool\Tool\loaders\listenPort 实测内容为 ASCII "15237"）
%LOCALAPPDATA%\MTool\wsConnectToken-15237 实测存在，48 字节（未读取/未记录内容）
命令名：mtool_main / mtool_start / mtool_stop / callScript / eval / startTrsWatcher / nativeRichText / nativeCanvasText /
        configureRichText / configureCanvasText / getRichTextStatus / getCanvasTextStatus / getTranslationDomainStateStatus /
        findScriptEncryptionKey
关键参数名：mode / translate / fontPath / fontName / replacements / marker / sources / capabilities / major / minor / patch
```

嵌入的 GDScript 片段（明文，节选）：

```
extends RefCounted
func mtool_main():
    var tree = Engine.get_main_loop()
    if not tree is SceneTree:
        return
    var pending: Array = [tree.root]
    ... node is CanvasItem: node.queue_redraw() ... node.get_children()
```

```
func mtool_main() -> String:
    ... ClassDB.class_get_method_list("RichTextLabel", true) ... add_text ...
    ... ClassDB.class_get_method_list("Font", true) ... draw_string ...
    # Release templates can strip everything except the method name. These are
    # Font::_bind_methods signatures from 4.1--4.7, not object/vtable offsets.
    # ClassDB still verifies the resulting hash before any native probe runs.
```

```
class Capture extends Logger: ... GDScript.new() / script.source_code = source / script.reload() ...
```

```
extends RefCounted
func mtool_main():
    var font = SystemFont.new()
    ...
```

作者/构建路径串（仅指纹）：`c:\Users\Cirno\Documents\autoSync\loaders\GodotHook\common\../../RGSSHook/json.hpp`；项目内嵌 `nlohmann/json` 版本串 `961c151d2e87f2686a955a9be24d316f1362bf21 3.9.1`。

### 2.4 Godot 3 桶（`GodotHook_3_0_0.dll`）关键字符串

```
GDNative resolver requires a mapped Windows AMD64 executable
GDNative core 1.0 headers=
GDNativeLibrary / GDNative/NativeScript
RichTextLabel hook unavailable: 
Font text hook unavailable: 
Font text hook partially installed: 
Calibration Font unavailable
Could not create native text hook: 
RichTextLabel calibration changed the source text
Could not enable native text hook group
Native text exceeds GDNative String length limit
add_text / get_text / RichTextLabel
Font / DynamicFont / BitmapFont / DynamicFontData / DynamicFont.get_available_chars
Control.get_font(slot) / control.get_instance_id() / weakref(control)
Text watcher requires typed GDScript, process priority and a GDNative/NativeScript bridge
Font overrides require typed GDScript, DynamicFontData and DynamicFont.get_available_chars
MTool font node_added connection failed: 
var current_font: Font = control.get_font(slot)
... original_font is DynamicFont ... base_size = original_font.size
... replacement: DynamicFont = _fonts.get(cache_key, null)
Godot could not load the font file / Font file does not exist
TranslationServer
```

协议与命令字符串与 2.3 同一组（同样的 `mtool-native/1.0`、`ws://127.0.0.1:`、`getAuthToken`、`nativeRichText`/`nativeCanvasText`/`configure*`、`findScriptEncryptionKey` 等），仅实现后端为 GDNative 1.0。项目路径/PDB 同样指向 `c:\Users\Cirno\Documents\autoSync\...`。

### 2.5 MTool PID 注入器

`PIDDLLInject64.exe`（43,904 B）导入 `OpenProcess`、`VirtualAllocEx`、`WriteProcessMemory`、`VirtualFreeEx`、`CreateRemoteThread`、`QueueUserAPC`、`GetProcAddress`、`GetModuleHandleW`、`K32EnumProcessModulesEx`、`K32GetModuleInformation`、`CommandLineToArgvW`；原始导入名另见 `NtQueryInformationProcess`、`RtlQueueApcWow64Thread`（`KERNEL32.dll`/`ntdll.dll`）。PDB：`C:\Users\Cirno\Documents\autoSync\loaders\x64\Release\PIDDLLInject.pdb`。

## 三、RenpyThief（`H:\Game\Other\游戏一键汉化工具`）

### 3.1 打包/壳特征

- `RenpyThiefLauncher.exe`：PE 含 `.enigma1`、`.enigma2` 节（Enigma Protector 特征节名）。
- `RenpyThief.exe`：x86 GUI；`.text`/`.rdata`/`.data` 及一随机名节 raw size 0，单节 `.W&@`（约 64MB）熵约 7.9；导入表与普通字符串大多不可见，仅见 `WINMM.dll` 等；判断为商业加壳/保护（未解壳）。
- `Godot_x64.dll`、`RenpyHook64/32.dll`、`RPGMakerHook64/32.dll`：`.text/.rdata/.data/.pdata` 等原始节 raw size 0，单一大熵节（7.84–7.95）/高熵区；导入表每 DLL 仅 1 项；疑同类商业壳。`RenpyHook64.dll` 含 `.detourc`/`.detourd` 样式节名、`Godot_x64.dll` 亦含 `.detourc/.detourd`（说明原始二进制曾链接 Microsoft Detours 或同命名库；被加壳后不能据此断言运行期使用）。
- `CLI.exe`：无壳 x64。

### 3.2 `Godot_x64.dll`（RenpyThief Godot Hook）

REA `inspect_native_exports`（证据 `ev_7a7261024e42fe2fed68577c91d6ae3695fd002df07a48a2d34040f0de1e1a54`）：

- 文件：18,258,640 B，x64，导出目录 `dll_name = winmm.dll`，共 **176 个导出，全部是 forwarder**，形如 `CloseDriver -> C:\Windows\System32\winmm.CloseDriver` … `waveOutWrite -> C:\Windows\System32\winmm.waveOutWrite`。
- 版本资源（UTF-16LE）：`CompanyName=RenpyThief Team`、`FileDescription=RenpyThief Godot Hook`、`InternalName=GodotHook`、`OriginalFilename=winmm.dll`、`FileVersion/ProductVersion=1.0.0.1`、`LegalCopyright=Copyright (C) 2026 RenpyThief Team. All rights reserved.`。
- 直接导入表（壳保留的最小集）：`bcrypt.dll!BCryptGenRandom`、`KERNEL32.dll!FreeEnvironmentStringsW`、`WS2_32.dll!#57`、`CRYPT32.dll!CryptQueryObject`、`Secur32.dll!InitSecurityInterfaceW`、`IPHLPAPI.DLL!if_nametoindex`、`ADVAPI32.dll!CryptAcquireContextW`。
- 节：`.text` vsize 1,874,356 raw 0；`.rdata` raw 0；`.data` raw 0；`.pdata` raw 0；`.detourc` raw 0；`.detourd` raw 0；`.fptable` raw 0；`.jrJ` raw 0（vsize 10,702,842）；`.q;:` raw 1024/熵 0.367；`. |n+` raw 18,226,688/熵 7.765；`.rsrc`、`.reloc`；overlay 27,856 B（证书表）。
- 明文 ASCII 仅见版本/证书链/壳元数据；无 Godot API 明文（`GodotHook`、`RenpyThief Godot Hook` 仅来自版本资源）。**未解壳，因此其内部 hook 点、网络协议、是否共享内存/WebSocket 均未观察，属未决。**

### 3.3 `RenpyInject64.exe` / `RenpyInject32.exe`（注入器）

UTF-16LE 字符串（x86 版全量可见；x64 版经 PowerShell 直读原始字节得到同组选项）：

```
Global\RenpyThiefSharedDataMutex_Root
Global\RenpyThiefSharedDataMutex_%u
Global\RenpyThiefSharedData
DLL injection successful for PID 
DLL injection failed for PID 
 window to become visible... (Attempt 
Failed to inject after 
RenpyInject v
Game Hook Injector Options
Enable test mode / test-mode
Enable ren mode / ren-mode
Type of the game / game-type
Path to the hook DLL / hook-dll
Path to game executable (for test mode) / game-path
The cli of the game(for test mode) use path or cli / game-cli
Process ID (for ren mode) / pid
Maximum number of injection attempts / max-attempts
Cannot use both test-mode and ren-mode
Must specify either --test-mode or --ren-mode
Test mode requires --game-path or --game-cli
Ren mode requires --pid
OpenProcess failed for PID: 
DLL injection failed for PID: 
Error during injection: 
Cannot inject into 32-bit process from 64-bit injector. / Please use the 32-bit version of the injector for 32-bit processes.
Cannot inject into 64-bit process from 32-bit injector. / Please use the 64-bit version of the injector for 64-bit processes.
<assembly ... requestedExecutionLevel level="requireAdministrator" ...> (manifest)
```

关键导入（`RenpyInject32.exe` 解析；`RenpyInject64.exe` 原始导入表同族）：`OpenProcess`、`CreateProcessW`、`CreateToolhelp32Snapshot`、`Process32FirstW/NextW`、`QueryFullProcessImageNameW`、`IsWow64Process`、`VirtualAllocEx`、`WriteProcessMemory`、`VirtualFreeEx`、`CreateRemoteThread`、`QueueUserAPC`（x64 字符串）、`CreateRemoteThread`/`GetExitCodeProcess`、`CreateFileMappingW`/`MapViewOfFile`/`OpenFileMappingW`、`CreateMutexW`/`ReleaseMutex`、`CreateEventW`/`SetEvent`、`CreateFileW`、`LoadLibraryW`/`GetProcAddress`、`SetWinEventHook`/`UnhookWinEvent`/`GetWindowTextW`/`GetClassNameW`、`WaitForSingleObject`。`RenpyInjector-x64.exe` 另导入 `CreateNamedPipeW`/`ConnectNamedPipe`/`DisconnectNamedPipe`/`WaitNamedPipeW`/`CreateFileW`/`ReadFile`/`WriteFile`。

`injector\x64\RenpyInjector-x64.exe`（Qt5 GUI，1,221,088 B）字符串含：`injector.json`（字段 `gameSHA1`、`hook`）、`pid.txt`、`RenpyInjector-x86.exe`/`RenpyInjector-x64.exe`、`HookResultWindow`、`result.txt`、`Clipboard_Change called with:`、若干正则（`Skip$`、`\[[^\]]+\]` 等）；版本资源 `FileDescription=RenpyThief Hook`、`OriginalFilename=RenpyHook64.dll`。

### 3.4 `texthook.dll`（x64 位于 `injector\x64\texthook.dll`；x86 位于根目录）

- UTF-16LE：`Textractor x64 v261026 made by Artikash (email: akashmozumdar@gmail.com)`、`Project homepage: https://github.com/Artikash/Textractor`、`usage: Textractor [-p{process ID|"process name"}]...`、`\\.\pipe\TEXTRACTOR_HOOK`、`\\.\pipe\TEXTRACTOR_HOST`、`TEXTRACTOR_CONNECTING_PIPES`、`TEXTRACTOR_PIPE_AVAILABLE`、`VNR_HOOKMAN_`、`TextractorConfig.txt`。x64 版还导入 `mscoree.dll` 并含 `.NETFramework,Version=v4.6.2` 串。
- Godot 专用挂钩字符串（x64）：`Textractor: INSERT Godot ...` 相关原文：

```
RichTextLabel_add_text
Insert: Godot_add_text_X64 Hook 
RichTextLabel_set_text
Insert: Godot_RichTextLabel_set_text_X64 Hook
vnreng:Godot_x64: pattern not found
Godot Engine   （作为窗口类/进程识别串）
libgodotsteam*.dll
```

- 其它引擎 hook 字符串（说明其为多引擎文本抓取器，非仅 Godot）：`Mono_X64,Insert: TextMeshProUGUI_set_text Hook BY:IOV`、`UGUI_set_text`、`NGUI_set_text`、`NaninovelRevealableText_set_text`、`Utage.TextData.ctor`；`IL2CPP API resolved '%s.%s' via assembly #%zu @ 0x%p`、`Insert: Unity IL2cpp TMPro Text Hook`、`TMPro_set_text`、`SetText`；`Textractor: Ren'py failed: failed to find python2X.dll` / `PyUnicodeUCS2_Format`、`Ren'py 3 failed: failed to find python3X.dll` / `PyUnicode_Format` / `_PyUnicodeWriter_WriteStr`；`BakinPlayer ShowMessage`、`V8Helper Hook`；以及典型 Textractor 钩子表/替换文件语法（`|ORIG|original_text|BECOMES|replacement_text|END|`、`|REGEX|...`）。
- `texthook.dll` 也包含 Textractor 主程序自身的 UI/更新文字（`Textractor x64 v261026 ...`、`https://api.iloli.one`），说明这是 Textractor 代码库的衍生物/改版，不是独立重写的小型 hook。

### 3.5 `trans\CLI.exe`

```
RapidOCR-json v1.1.0
--image_path: If filled, use this path for a single OCR.If left blank, enter OCR work loop.
Example2: %s --models=models --det=ch_PP-OCRv3_det_infer.onnx --cls=ch_ppocr_mobile_v2.0_cls_infer.onnx ...
ch_PP-OCRv3_det_infer.onnx / ch_ppocr_mobile_v2.0_cls_infer.onnx / ch_PP-OCRv3_rec_infer.onnx / ppocr_keys_v1.txt
Clipboard open failed. / Clipboard is empty.
D:\a\OnnxruntimeBuilder\OnnxruntimeBuilder\onnxruntime-v1.14.0\onnxruntime\contrib_ops\...
```

`trans\cmd.txt` 给出 RapidOCR-json 命令行（中/英/繁/日/韩/俄等模型文件名），与 `CLI.exe` 内字符串一致。→ `CLI.exe` 是本地 OCR 引擎（PaddleOCR/RapidOCR + ONNX Runtime + OpenCV），不是注入器。

### 3.6 `settings.ini` 与 `userdata\injecthistory.db`（只读，不记录凭据）

`settings.ini`（2,009 B，UTF-8 文本；节选非凭据项）：

```
translateType=1
translateMode=1
invisibleType=1
windowLocationType=2
voiceType=2
ocrHotKey=Ctrl+L
ocrRecognizeHotKey=Ctrl+Y
ocrTriggerMode=0
ocrLanguage=0
unityFontType=4
overrideFont=false
overrideFontTextMeshPro=false
fallbackFontTextMeshPro=true
ocrShowType=0
unityInitMode=true
delayInjectSec=3
lastInjectPath=E:/Other/Game/F95Zon/\x672a\x73a9/ponedec-pinkie
debounceTime=0
gptRealTime=0
copySelfToGamePath=1
softwareVersion=7.0.5
```

（另有 `user`/`hwid` 文件，本次未使用、不摘录其内容；未登录、未联网、未上传。）

`userdata\injecthistory.db`：复制到临时目录后以 SQLite `mode=ro` 查询：

- 表：`inject_history(id INTEGER PRIMARY KEY AUTOINCREMENT, file_name TEXT, file_path TEXT, last_injected_time TEXT, total_play_seconds INTEGER DEFAULT 0, custom_name TEXT DEFAULT '')`、`sqlite_sequence`。
- 记录数：**1**。`file_name=pone.exe`；`file_path=E:/Other/Game/F95Zon/未玩/ponedec-pinkie/pone.exe`（控制台显示乱码为编码问题，数据库存 UTF-8）；`last_injected_time=2026-12-12 02:47:46`；`total_play_seconds=88`。
- 只证明 RenpyThief 记录过该游戏一次注入/启动；不含引擎、hook 命中、OCR 或成功渲染译文的字段。当前 `E:\Other\Game\F95Zon\未玩\ponedec-pinkie` 在本机已不存在（`Test-Path=False`），未能核对游戏目录中是否有投放的 `winmm.dll`/日志。
