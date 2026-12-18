# P0-1 自研日区启动（GTBox.Locale）阶段报告 — PoC 第一版

> 时间：2026-12-19（Asia/Shanghai）；工作副本：`E:\Downloads\DeepSeek\GTBox`；负责人：locale-engine-dev。
> 结论先行：**自研原生 x64 目标已真实跑通「入口闸门 → 注入自己的 Hook DLL → 进程内回执 → 放行入口」并实测 ACP=932 / LCID=0x0411 / 东京时区 / Shift-JIS ANSI 路径**。x86 与 .NET 目标当前**未跑通、不作为已支持范围**，失败阶段与原始值见下。全程未调用/复制/打包/依赖任何 Locale Emulator 文件、代码、配置；未改任何 XAML/视觉 UI，未改旧 `LocaleEmulator.cs`。

## 0. 第二轮（task-7）最终更新 — 六项探针全部通过（以本节为准；下文第 1～6 节保留第一版历史记录）

> 自动化验证命令：`powershell -ExecutionPolicy Bypass -File tools\locale-own-probe\verify.ps1 -EvidenceDir docs\evidence\p0-1-own-locale-artifacts`
> 结果：**ALL 6 TARGETS PASSED**（原始输出 `artifacts/final-verify-summary.txt`；每个目标另有 `final-<target>-host.txt` 与 `final-<target>-receipt.json`）。
> 验证脚本自动：隔离目录构建 CoreHost（直接链接 Core 新文件）→ csc 编 .NET Framework 4.8 x64/x86 探针 → dotnet publish .NET 8.0 x64/x86 探针 → 用同一个 `OwnLocaleLauncher.Launch` 依次拉起 6 个目标 → 校验回执 `getAcp=932 / getUserDefaultLCID=1041 / tzBias=-540 / hookCount>0` 与探针输出中的预期值。

| 目标 | 结果（最终） | 回执与探针实测 |
|---|---|---|
| 原生 x64 控制台探针 | ✅ **支持** | `success=True stage=ok hookCount=59`；回执 `getAcp=932 getOemCp=932 getUserDefaultLCID=1041`……探针 stdout：`getAcp=932 userDefaultLCID=0x0411 tzBias=-540 getLocalTime` 比 `getSystemTime` 快 9 小时、`getDateFormatW_user_shortDate=2026/12/19`、`wc2mbAcp_日本語_hex=93fa967b8cea`、`createFileA_sjis_ok=1 getFileAttributesW_unicode_ok=1 readBack=GTBox probe: ANSI(CreateFileA) で日本語パスを作成`。 |
| 原生 x86（WOW64） | ✅ **支持** | `success=True stage=ok arch=x86 hookCount=59 hookFailures=[]`；回执与探针值与 x64 一致（ACP/OEMCP=932、LCID/LangID=0x0411、`wc2mbAcpJapaneseHex=93fa967b8cea`、`tzBias=-540`、`localMinusUtcMinutes=540`、`getDateFormatW_user_shortDate=2026/12/19`、`getCurrencyFormatW_0409_1234_5=¥1,235`、Rtl 往返 `日本語_パス`、`ansiCreateFileOk=1 ansiPathFileAttrsOk=1`，探针 stdout `getFileAttributesW_unicode_ok=1`、`readBack_via_CreateFileW=GTBox probe: ANSI(CreateFileA) で日本語パスを作成`）。 |
| .NET Framework 4.8.9277.0 x64（csc /platform:x64） | ✅ **实验性支持（降级路径）** | `success=True stage=ok hookCount=59`；探针：`is64bitProcess=True currentCulture=ja-JP currentUICulture=ja-JP defaultEncodingCodePage=932 getAcp=932 getUserDefaultLCID=0x0411 shortDatePattern=yyyy/MM/dd currencySymbol=00a5 timeZoneInfoLocalId=Tokyo Standard Time timeZoneInfoBaseUtcOffset=09:00:00 getTimeZoneInformation bias=-540 getLocaleInfoW_dayName1=6708 66dc 65e5 getLocalTime=2026-12-19T01:56 getDateFormatW_user_shortDate=2026/12/19 dotnetEncoding932=93fa967b8cea unicodeFilePathWrite=True`。 |
| .NET Framework 4.8 x86（csc /platform:x86） | ✅ **实验性支持（降级路径）** | `success=True stage=ok arch=x86 hookCount=59`；探针：`is64bitProcess=False currentCulture=ja-JP currentUICulture=ja-JP defaultEncodingCodePage=932 getAcp=932 getUserDefaultLCID=0x0411 shortDatePattern=yyyy/MM/dd timeZoneInfoLocalId=Tokyo Standard Time timeZoneInfoBaseUtcOffset=09:00:00 bias=-540 dayName1=6708 66dc 65e5 getLocalTime=2026-12-19T01:56 getDateFormatW=2026/12/19 dotnetEncoding932=93fa967b8cea unicodeFilePathWrite=True`。 |
| .NET 8.0.30 x64（apphost，RID win-x64） | ✅ **支持（原生 apphost 闸门路径）** | `success=True stage=ok arch=x64 hookCount=59`；探针：`runtime=.NET 8.0.30 is64bitProcess=True currentCulture=ja-JP currentUICulture=ja-JP defaultEncodingCodePage=65001 getAcp=932 getUserDefaultLCID=0x0411 shortDatePattern=yyyy/MM/dd longDatePattern=yyyy'年'M'月'd'日' currencySymbol=00a5 timeZoneInfoLocalId=Tokyo Standard Time timeZoneInfoBaseUtcOffset=09:00:00 bias=-540 dayName1=6708 66dc 65e5 getLocalTime=2026-12-19T01:54 getDateFormatW_user_shortDate=2026/12/19 encoding932_japaneseHex=93fa967b8cea unicodeFilePathWrite=True`。注：`Encoding.Default` 在 .NET Core/8 设计上恒为 UTF-8（CodePage 65001），不是 Hook 失效；显式 `Encoding.GetEncoding(932)` 正常。 |
| .NET 8.0.14 x86（apphost，RID win-x86） | ✅ **支持（原生 apphost 闸门路径）** | `success=True stage=ok arch=x86 hookCount=59`；探针：`runtime=.NET 8.0.14 is64bitProcess=False currentCulture=ja-JP currentUICulture=ja-JP defaultEncodingCodePage=65001 getAcp=932 getUserDefaultLCID=0x0411 shortDatePattern=yyyy/MM/dd timeZoneInfoLocalId=Tokyo Standard Time timeZoneInfoBaseUtcOffset=09:00:00 bias=-540 dayName1=6708 66dc 65e5 getLocalTime=2026-12-19T01:57 getDateFormatW=2026/12/19 encoding932_japaneseHex=93fa967b8cea unicodeFilePathWrite=True`。 |
| AnyCPU / 真实商业游戏（RGSS/VX Ace 等） | 未实测（AnyCPU IL-only 按 x64 处理；真实游戏未纳入本轮探针） | — |

### 第二轮修复的根因（均有证据）

1. **x86 崩溃根因**：`detour.rs` 的 x86 绝对跳板误写成 `FF 25 <imm32>`。x86 下这是“jmp dword ptr [abs]”——从该地址**读 4 字节当指针跳转**，于是跳进 `hook_getacp` 的机器码字节里 → 0xC0000005。改为 `68 <imm32>; C3`（push target; ret）后 x86 正常。之前二分到的现象（x64 上 GetACP 成功、x86 首个 Hook 调用即崩）与此完全吻合。
2. **为什么之前把 `libunwind.dll` 放到 exe 同目录才通**：Hook DLL 的 gnullvm 运行库依赖原先走动态 `libunwind.dll`，依赖搜索没有找到它（PATH 前置对这些目标不可靠）。**改为静态链接**：`build.ps1` 把外部工具链的 `libunwind.a` 复制到 `target\shim\<triple>`（目录内只有 `libunwind.a`，不含 `.dll.a`）并通过 `RUSTFLAGS=-C link-arg=-L<shim>` 让 GNU ld 静态链接；`llvm-readobj --coff-imports` 已核对 x64/x86 DLL **不再导入 libunwind.dll**。因此 `bin\{x64,x86}` 不再需要、也不包含 `libunwind.dll`；发布只需复制 `gtbox_locale_hook.dll`（+ 可选探针）。之前给集成代理的“复制 libunwind.dll”指示作废。
3. **.NET 8 / .NET Framework 文化查找 AV 根因**：三个 `Get*PreferredUILanguages` 的 Hook 签名漏了首个 `DWORD flags` 参数（写成了 3 参），把调用方的 `pulNumLanguages` 指针当 flags 用、写坏内存 → `CultureInfo.GetUserDefaultUICulture` → AccessViolationException 递归。补上 flags 后 .NET 8 的 `CurrentCulture/CurrentUICulture=ja-JP` 正常。另修正 `GetUserPreferredUILanguages` 语义：`pwszLanguagesBuffer==NULL` 是“查询所需大小”，应返回 TRUE 并写 `*size`（之前返回 FALSE，导致 .NET Framework 启动崩溃）。
4. **.NET Framework 入口桩**：csc 生成的 IL-only exe 导入 `mscoree.dll`（`_CorExeMain`），实测加载器并不按普通 EXE 入口调用被我们改写的入口字节（闸门打了不执行：纯自旋诊断下托管探针仍能跑完）。现在 `CreateEntryGate` 先解析导入表：**导入 mscoree.dll 或 AddressOfEntryPoint==0 → 不设闸门**，改为“加载器就绪后立即远程 LoadLibrary”的降级路径；实测注入能抢在 CLR 完成文化/时区初始化前完成（多次运行 x86 探针、x64 探针均得到 ja-JP/932/Tokyo 且回执通过）。`.NET 8 apphost` 是原生 exe（不导入 mscoree），仍走可靠入口闸门。
5. 清理：`receipt.rs` 的 `diag_lcid_*`、分段 mark 日志（仅 `GTBOX_OWN_LOCALE_LOG` 时写）保留为可选诊断；`OwnLocaleLauncher` 的 `GTBOX_LOCALE_TEST_SPIN` 与 Hook 库的 `GTBOX_OWN_LOCALE_SYNC` 诊断开关已删除；`GTBOX_OWN_LOCALE_SKIP`（按导出/模块名跳过 Hook）作为兼容/排查开关保留但默认关闭、不在正常路径使用。产物哈希见第 2 节更新（最终构建）：
   - `bin/x64/gtbox_locale_hook.dll` 4,507,648 bytes `49c5775cc414c44a653eaf68ad05c98d03f72f292039970552f117c845f4a47f`；`bin/x64/gtbox_locale_probe.exe` 4,463,616 bytes `9df4e94829ad84e31c4c785a69634a7b4d9f914d3b9809740638eb17b50b20bd`
   - `bin/x86/gtbox_locale_hook.dll` 4,252,160 bytes `002316981a229279e0471863a41a60ddf6f998545d10f0cbf03611fb84bcd71e`；`bin/x86/gtbox_locale_probe.exe` 4,206,080 bytes `3194f1d8c49f9ab5e75e56d40f7c3b8a407e3dad4efe0f005ec919bcca357839`

### 最终支持边界建议（给集成/预检）

- **原生 x64、原生 x86：可启用**（本机 6/6 自动验证通过；真实游戏仍未测，仍受 TLS 回调/加壳/反调试等边界限制）。
- **托管程序（.NET Framework 4.x、.NET 8 apphost）：实验性支持**。.NET 8 走闸门较可靠；.NET Framework 走无闸门降级路径，与 CLR 启动存在竞态（注入慢了 CLR 可能已缓存 zh-CN 或更早的代码页；回执若显示非 932/0x0411 则 Launch 仍会因回执校验…注意：当前 `Launch` 只校验回执结构/令牌/架构/Hook 成败，**不强制校验 getAcp==932**，调用方应按集成代理计划自行校验关键实测值后再显示成功）。建议 UI/预检对托管目标标注“实验性”，不要宣称与原生同等可靠。
- 其它仍未实现：入口页保持 RWX；TLS 回调不覆盖；桩页不释放；仅 ja-JP；真实游戏未测；`GetLocaleInfoEx` 等个别 API 语义只按探针路径验证。第一版报告第 4 节所列未 Hook 项仍适用。

## 1. 已验证 / 未通过 / 未验证

| 目标 | 结果 | 证据 |
|---|---|---|
| 原生 x64 控制台探针（Rust，`gtbox_locale_probe.exe`） | **成功** | `artifacts/x64-native-hooked-host.txt` + `artifacts/x64-native-hooked-receipt.json`：`success=True stage=ok pid=4988 arch=x64 hookCount=59 hookFailures=[]`；回执实测 `getAcp=932 getOemCp=932 getUserDefaultLCID=1041(=0x0411) getUserDefaultLangID=1041 getUserDefaultLocaleName=ja-JP tzBias=-540 localMinusUtcMinutes=540 getDateFormatW_user_shortDate=2026/12/19 getCurrencyFormatW_0409_1234_5=¥1,235`；`wc2mbAcpJapaneseHex=93fa967b8cea`（即 CP932 的「日本語」）；`rtlAnsiToUnicode_result=日本語_パス`、`rtlUnicodeToAnsi_decoded=日本語_パス`；`ansiCreateFileOk=1 ansiPathFileAttrsOk=1 ansiPathReadback=GTBox own-locale ANSI path receipt`（用 `CreateFileA` + CP932 字节路径真实创建文件，再用 Unicode API 读回）。探针自身 stdout 同时打印 `getAcp=932 / userDefaultLCID=0x0411 / getTimeZoneInformation_rc=1 / tzBias=-540 / tzStandardName=東京 (標準時) / getLocalTime=2026-12-19T01:38:44 / getSystemTime=2026-12-18T16:38:44 / createFileA_sjis_ok=1 / getFileAttributesW_unicode_ok=1`。 |
| 原生 x86 探针（WOW64） | **失败（未支持）** | launcher 能识别 x86、在入口建闸门、加载器就绪后解析到 32 位 kernel32，并成功 `LoadLibraryW` 进入 Hook DLL 的 `DllMain`（hook.log：`attach start pid=… arch=x86` → `install done ok=59 fails=[]` → `CreateThread handle=… err=183`）。但随后目标在回执落盘前以 `0xC0000005` 退出；`CreateThread` 已成功，工作线程未写出第一条日志。**即使把闸门改成纯自旋（诊断开关 `GTBOX_LOCALE_TEST_SPIN=1`）仍同样 AV**，说明问题不在恢复入口的代码，而在 x86 下的 Hook/线程启动路径（未定位到具体 Hook）。需要后续二分排查。 |
| .NET Framework 4.8 x64（`csc /platform:x64` 系统自带编译器） | **失败（未验证）** | 该 exe 的 PE 头 `AddressOfEntryPoint=0`（x64 IL-only 托管 exe 没有原生入口桩，系统由 CLR 接管），无法打入口闸门，走「恢复后立即注入」降级路径；实测 `stage=InjectFailed`，`LoadLibraryW` 返回 NULL（无 hook.log，极可能是探针在注入线程运行前已执行完退出，存在竞态）。基线探针可正常运行（`runtime=.NET Framework 4.8.9277.0 currentCulture=zh-CN getAcp=936 getUserDefaultLCID=0x0804`）。 |
| .NET Framework 4.8 x86（`csc /platform:x86`，入口 RVA=0x335e 有原生桩） | **未测** | 受 x86 路径失败阻塞；探针 exe 已编译但未注入测试。 |
| .NET 8 x64（`dotnet publish -r win-x64`，apphost 入口 RVA=0x11ad0） | **失败（未验证）** | 入口闸门建立、注入流程走到远程 `LoadLibraryW`，但返回 NULL、无 hook.log（`stage=InjectFailed`；诊断读取的“LastError”为乱值，不可信）。原因未定位。 |
| .NET 8 x86 | **未测** | 同受 x86 路径失败阻塞。 |
| Windows/宿主 | 宿主为 Windows 10 22H2（10.0.22621）64 位、系统区域 zh-CN（基线 `getAcp=936、LCID=0x0804、tzBias=-480、tzStandardName=中国标准时间`）。未在其它 Windows 版本/真实日语游戏上验证。 |

**因此当前只能宣称：原生 x64 PE（有原生入口点的普通 Win32 可执行文件）在本机实测通过。其余目标一律不得在 UI 上显示“日区启动成功”。** 回执校验失败时 `OwnLocaleLauncher` 会终止自己创建的进程（默认 `TerminateOnFailure=true`）并返回中文错误。

## 2. 自研实现结构（全部新文件，独立实现）

- `native/locale/hook/src/detour.rs`：自研 x86/x64 内联 detour。最小长度反汇编（支持 REX/ModRM/SIB、RIP 相对、`E8/E9 rel32` 重定位），在目标函数 ±2GB 内分配跳板页，写「拷贝的原指令 + 跳回 + FF25 绝对跳板」，目标头 5 字节改 `E9 rel32`。支持沿 thunk（E9/EB/FF25）追到真实实现，并在追的过程中若已遇到自己打过的补丁入口就原地去重（修复了 GetUserDefaultLangID→GetUserDefaultLCID 导致 Hook 函数被二次 Hook 的问题）。
- `native/locale/hook/src/hooks.rs`：59 个实际安装成功的 Hook（kernelbase 57 + user32 `GetSystemMetrics` + ntdll `RtlAnsiStringToUnicodeString`/`RtlUnicodeStringToAnsiString`；本机不存在或缺失的 `GetCPInfoExA/GetNumberFormatA/GetCurrencyFormatA` 自动跳过不计失败）。覆盖：ACP/OEMCP/IsValidCodePage/GetCPInfo/GetCPInfoExW/IsDBCSLeadByte(Ex)/MultiByteToWideChar/WideCharToMultiByte；GetLocaleInfo A/W/Ex、GetUserDefaultLCID、GetSystemDefaultLCID、GetThreadLocale、SetThreadLocale、LangID/UILanguage×5、GetUser/SystemDefaultLocaleName、LocaleNameToLCID、LCIDToLocaleName、IsValidLocale、Get*PreferredUILanguages、GetUserGeoID；GetTimeZoneInformation、GetDynamicTimeZoneInformation、GetTimeZoneInformationForYear、SystemTimeToTzSpecificLocalTime、TzSpecificLocalTimeToSystemTime、GetLocalTime；GetDateFormat A/W/Ex、GetTimeFormat A/W/Ex、GetNumberFormat A/W/Ex、GetCurrencyFormat A/W/Ex；CompareString A/W/Ex、LCMapString A/W/Ex；GetSystemMetrics(SM_DBCSENABLED)；Rtl ANSI↔Unicode 转换。全部只调用 Windows 自己的原始函数做回退/内核，没有第三方区域启动器代码。
- `native/locale/hook/src/receipt.rs`：**进程内回执**。工作线程通过真实导入表（会命中已打补丁的 kernelbase/ntdll 入口）重新读取并写出 JSON；不是把常量抄一遍。`hookCount/hookFailures/token/pid/arch` + 上述实测字段。当前还保留了排查用的 `diag_lcid_first16/diag_lcid_relay/...` 字段（仅诊断，可后续删除）。
- `native/locale/hook/src/lib.rs`：`DllMain(DLL_PROCESS_ATTACH)` → `DisableThreadLibraryCalls` → `install_all()` → `CreateThread` 写回执；导出 `GTBoxLocaleHookVersion()`。支持 `GTBOX_OWN_LOCALE_LOG` 诊断日志（正常不设置）。
- `native/locale/probe/src/main.rs`：原生探针（x86/x64），打印基线/注入后实际 API 值，并用 `CreateDirectoryA/CreateFileA` + CP932 字节创建 `日本語_テスト\結果.txt` 再用 `GetFileAttributesW/CreateFileW/ReadFile` 读回。
- `native/locale/build.ps1`：构建脚本（ASCII-only，兼容 Windows PowerShell 5.1）。工具链不提交：Rust target `x86_64-pc-windows-gnullvm`/`i686-pc-windows-gnullvm` + 外部 LLVM-MinGW（本机放在 `E:\Downloads\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64`，也可用 `-ToolchainDir` 或 `GTBOX_LOCALE_TOOLCHAIN` 指定其他路径；需 `rustup target add` 两个 gnullvm 目标）。产物目录 `native/locale/bin/{x64,x86}/`。**`libunwind.dll`（LLVM libunwind，Apache-2.0 with LLVM Exception）是 gnullvm std 的运行时依赖，必须与 Hook DLL 同目录；launcher 只对目标进程把 Hook 根目录前置到 PATH 让加载器找到它，不修改系统 PATH。**
- `src/GTBox.Core/Launching/OwnLocaleLauncher.cs`、`OwnLocaleReceipt.cs`：**新文件**，namespace `GTBox.Core.Launching`（与旧 `LocaleEmulator` 共存，不修改旧文件）。Core 新增源文件会被 SDK 风格 csproj 自动编译；未运行完整 Core/App 构建（避免与主代理抢输出），用隔离宿主直接链接源文件编译通过。**主代理需自行把 `native/locale/bin` 接入发布流程（或嵌入资源），并决定构建机工具链。**
- `tools/locale-own-probe/CoreHost/`：隔离测试宿主（net10.0，`<Compile Include=...>` 链接两个 Core 新文件），不构建 App；产物在 `E:\Downloads\DeepSeek\locale-own-host-artifacts`（仓库外）。
- `tools/locale-own-probe/dotnetfx/Probe.cs`、`net8/`：.NET Framework / .NET 8 探针源码（编译/发布到仓库外或 run 临时目录；未跑通，供主代理继续）。
- 证据副本：`docs/evidence/p0-1-own-locale-artifacts/`：`x64-native-hooked-host.txt`、`x64-native-hooked-receipt.json`、`x64-native-baseline.txt`、`x86-native-hooked-host.txt`、`netfx-x64-baseline.txt`、`netfx-x64-hooked-host.txt`、`net8-x64-hooked-host.txt`。

### 构建命令（实测）

```powershell
# 已在本会话执行：rustup target add x86_64-pc-windows-gnullvm i686-pc-windows-gnullvm
# 外部 LLVM-MinGW 解压到 E:\Downloads\DeepSeek\locale-own-toolchain\llvm-mingw-<ver>-ucrt-x86_64（不入库）
powershell -NoProfile -ExecutionPolicy Bypass -File native\locale\build.ps1        # 构建 Hook+探针并复制到 bin\
powershell -NoProfile -ExecutionPolicy Bypass -File native\locale\build.ps1 -SkipProbe

# 隔离测试宿主（输出到仓库外 artifacts）
dotnet build tools\locale-own-probe\CoreHost\CoreHost.csproj -c Release --artifacts-path <外部目录>

# 实测：x64 原生探针（成功）
LocaleCoreHost.exe run --hooks native\locale\bin --receipt-dir <dir>\receipts --workdir <dir> --timeout 20 -- native\locale\bin\x64\gtbox_locale_probe.exe
# 对照（不注入）：直接运行 native\locale\bin\x64\gtbox_locale_probe.exe（本次基线：ACP=936、LCID=0x0804、bias=-480、CreateDirectoryA 的 CP932 字节被按 GBK 解释成乱码目录名 → Unicode 路径查不到）
```

产物 SHA-256（清理前最后一次构建）：
- `native/locale/bin/x64/gtbox_locale_hook.dll` 4,378,624 bytes `ccd6df33c24ee2f41922cba7c683b8e1210edf0e9b911d2bf3ff11b8697d48f8`
- `native/locale/bin/x64/gtbox_locale_probe.exe` 4,335,104 bytes `5896f562f15ec04bb0bf9f8915a6ae0cf8ca3826667a1872f043f7675731d0e2`
- `native/locale/bin/x64/libunwind.dll` 178,176 bytes `5ae61366d91c00382d6062f50c341f727fb7ca910fd1c72c3cc1d8423db15fb5`
- `native/locale/bin/x86/gtbox_locale_hook.dll` 4,106,240 bytes `6ae78a6a74dae5ac99091f444d99b7238679a8babdb4df4f101fc8d7f2ec0dc3`
- `native/locale/bin/x86/gtbox_locale_probe.exe` 4,062,208 bytes `a2f233806a4009ec2303c1e3bf9ffd31da94e0d5adf913d24b1fc4ec8497445b`
- `native/locale/bin/x86/libunwind.dll` 187,392 bytes `fa58b6c602ee68642ab631daddb10f189e617b20a394d2cbf8673025963f459c`

## 3. 启动器工作流（`OwnLocaleLauncher.Launch`）

1. 校验目标存在；读 PE 头判定位数：`0x8664` → x64；`0x14C` → x86；`.NET IL-only + 未标 32BITREQUIRED/PREFERRED32` 的 AnyCPU → 按 x64 处理；其它（ARM64 等）→ `UnsupportedArchitecture`。
2. 选自己的 DLL：`<HookDirectory>\(x64|x86)\gtbox_locale_hook.dll`（`HookDirectory` 默认 `AppContext.BaseDirectory\own-locale`，由主代理决定实际存放位置）。缺失 → `MissingHookDll`。
3. `CreateProcessW(exe, "exe" args, CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT, 自定义环境块, workdir)`。环境块继承当前环境并注入 `GTBOX_OWN_LOCALE_RECEIPT`（唯一回执路径）、`GTBOX_OWN_LOCALE_TOKEN`（随机令牌）、`GTBOX_OWN_LOCALE_WORKDIR`，并把 `HookDirectory` 前置到目标进程 PATH（仅为加载 libunwind.dll）。
4. **入口闸门**：CreateProcess 返回时目标只映射了 ntdll（PEB.Ldr 为空、kernel32 未加载），不能直接远程 LoadLibrary。launcher 从 `NtQueryInformationProcess(ProcessBasicInformation)` 取 PEB，读 `PEB.ImageBaseAddress`，把主模块入口点改为跳到自研机器码桩：x64 为 14 字节 `FF25+imm64`，x86 为 5 字节 `E9 rel32`（桩页需在入口 ±2GB 内分配）。桩代码：保存寄存器 → 轮询放行标志（`pause` 自旋）→ 把入口原始字节写回 → 恢复寄存器 → 跳回原入口。入口页临时设为 RWX 以便桩写回（**限制：入口页保持 RWX，撤权未实现**）。
5. `ResumeThread`：Windows 加载器完成初始化，进入桩自旋——**原始入口点尚未执行**。
6. 轮询目标 PEB 模块列表（x64 读 PEB64：`Ldr@0x18/InLoadOrder@0x10/DllBase@0x30/BaseDllName@0x58`；x86 必须用 `ProcessWow64Information(26)` 取 PEB32：`Ldr@0x0C/DllBase@0x18/BaseDllName@0x2C`），找到 kernel32.dll 后在远程导出表解析 `LoadLibraryW` 的真实地址（不假设 ASLR 基址）。找不到/超时 → `ResolveLoadLibraryFailed`。
7. `VirtualAllocEx`+`WriteProcessMemory` 写入 Hook DLL 路径 → `CreateRemoteThread(LoadLibraryW)` → 等线程结束；退出码为 0 或超时 → `InjectFailed` / `InjectTimeout`。
8. 轮询回执文件（最长 `ReceiptTimeout`，默认 15 秒；目标提前退出 → `TargetExitedBeforeReceipt` 带退出码）；`OwnLocaleReceipt.TryParse` + 校验：`Schema==1`、`HookCount>0`、`Token` 一致、`Pid` 一致、`Arch` 与目标位数一致、`RequireAllHooks` 时 `HookFailures` 必须为空。任一不满足 → 明确失败（`ReceiptInvalid/ReceiptTokenMismatch/ReceiptPidMismatch/ReceiptArchMismatch/HookPartiallyInstalled/ReceiptTimeout`）。
9. 校验通过后向桩的标志地址写 1 放行；最多等 3 秒确认标志变 2（或目标已退出）。成功 → `Success=true Stage="ok"`；失败 → `Stage/Error` 中文说明，默认终止刚创建的进程。
10. 特例：PE 入口 RVA=0（本次 .NET Framework x64）无入口可设闸门 → 降级为恢复后立即注入（**本机实测失败，不应当作已支持**）。

### 调用示例（主代理接线用）

```csharp
using GTBox.Core.Launching;

var result = OwnLocaleLauncher.Launch(new OwnLocaleLaunchOptions
{
    ExecutablePath = gamePath,
    Arguments = gameArgs,                    // 原样传给目标；launcher 自动为 exe 加引号
    WorkingDirectory = gameDir,              // 省略=exe 所在目录
    HookDirectory = hookRoot,                // 其下 x64\ 与 x86\ 各有 gtbox_locale_hook.dll + libunwind.dll
    ReceiptDirectory = receiptDir,           // 省略=%TEMP%\GTBox\own-locale\receipts
    ReceiptTimeout = TimeSpan.FromSeconds(15),
});
if (result.Success && result.Receipt is { } r && r.GetInt32("getAcp") == 932 && r.GetInt32("getUserDefaultLCID") == 0x0411)
{
    // 只有到这里才可显示“日区启动成功”；result.ProcessId 为目标进程号（launcher 已关闭自身句柄）。
}
else
{
    // result.Stage / result.Error 给出明确失败阶段（详见上表与第 3 节）
}
// 可选：OwnLocaleLauncher.DetectTargetArchitecture(exe, out detail) → X86/X64/Unsupported
// 回执：result.Receipt.Observed 为全部实测值字典；GetString/GetInt32 读取。
```

其它可调项：`InjectionTimeout`(10s)、`InheritEnvironment`(true)、`EnvironmentOverrides`、`TerminateOnFailure`(true)、`RequireAllHooks`(true)、`Token`/`ReceiptPath`（测试）。`HookVersion="0.1.0"`。未提供 `GameEntry` 专用重载（避免依赖 `Models.cs`），由主代理在调用处适配即可。

## 4. 已知限制与未完成项（必须如实告知用户/主代理）

- **支持范围只有原生 x64（实测一台 Win10 22H2 zh-CN / 22621）。** x86、.NET Framework x64/x86、.NET 8 x64/x86 均未通过，不得对外宣称支持。
- 仅实现 ja-JP 固定配置（ACP/OEMCP 932、LCID/LangID 0x0411、Tokyo Standard Time、UTC+9 无 DST）；没有配置 UI/其它区域。`GetTimeZoneInformation` 返回的名称是硬编码日文「東京 (標準時)」；`GetLocalTime`/`SystemTimeToTzSpecificLocalTime(NULL,…)` 用 +540 分钟计算；DST 未实现。
- 未 Hook：GetStringTypeA/W、EnumSystemLocales、GetCalendarInfo、GetUserPreferredUILanguages 之外的 MUI 内部、注册表 `Control Panel\International`、`GetSystemDefaultLangID` 内部未走导出表的读取、.NET ICU 文化的完整链路（.NET 未验证）、字符分类/排序的边角语义；`LCMapStringA` 对 `LCMAP_SORTKEY` 回退原始实现；`GetNumberFormatA/GetCurrencyFormatA` 非 NULL 格式串回退原始 A 实现；Rtl 只 Hook 了 Ansi↔Unicode 两个字符串转换（未 Hook `RtlMultiByteToUnicodeN` 等）。
- 入口闸门不覆盖 **TLS 回调**（在入口点前执行）；加壳/反调试/自校验入口字节/CRC 的程序、CFG/ACG 严格场景、x64 大地址或非常规入口不保证；入口页保持 RWX、桩页 4KB 未释放；失败清理依赖 `TerminateProcess`。
- 探针/launcher 未做并发/多实例竞争压测；回执文件在 `%TEMP%\GTBox\own-locale\receipts`（每次随机令牌）未自动清理；回执 JSON 含诊断字段 `diag_lcid_*`（待删）。
- 网络仅在构建阶段用于获取工具链（外部目录），运行时无网络依赖。
- 主代理需要做的收尾：把 `native\locale\bin\{x64,x86}` 接入发布/资源嵌入（**x86 在问题修复前不要默认启用**）；删除旧 LE 集成与 UI/文案；用新 API 替换旧调用；`native\locale` 未 commit。构建产物 `native/locale/target`、`cargo.log`、`build.log`、`tools/locale-own-probe/run` 与临时 .o/.rs 已删除；`tools/locale-own-deps` 已整体迁出仓库（`E:\Downloads\DeepSeek\locale-own-toolchain`，其中含 SDK/LLVM zip，不属交付物）。仓库内 `native/locale/bin` 保留了 x64/x86 DLL+探针+libunwind.dll（约 17MB，若嫌大可由主代理决定是否只保留 x64）。

## 5. 后续排查建议（按优先级）

1. **x86 AV**：先做二分——在 `install_all` 用环境变量开关按分组禁用 Hook（建议先禁 Rtl 两个、再禁 GetSystemMetrics、再分组禁 NLS），或在 worker 第一行之前用裸 `CreateFileW/WriteFile` 打日志；确认是「DllMain 返回后线程启动路径」还是某个 x86 trampoline 解码长度/调用约定错误。`GTBOX_LOCALE_TEST_SPIN=1` 已证明与闸门恢复代码无关。
2. **.NET 8 x64**：在 `CreateRemoteThread` 后读取目标 TEB/LastError 的正确偏移（当前读到的不是有效 LastError），或先用 `LoadLibraryExW`/本地同环境测试该 DLL 在 .NET apphost 的加载；也可先检查闸门是否确实命中（apphost 入口为 0x11ad0 RVA）。.NET 8 的 `CultureInfo`/`TimeZoneInfo` 走 ICU/GetDynamicTimeZoneInformation，需实测再决定是否宣称。
3. **.NET Framework x64**：无原生入口 → 可改为在恢复前改 exe IAT 的 `mscoree!_CorExeMain` 指针为闸门桩（桩等到回执后跳到原 `_CorExeMain`），或使用调试器式 loader breakpoint；当前降级路径有竞态，不可靠。
4. 清理 `receipt.rs` 的 `diag_*` 字段、`OwnLocaleLauncher` 的 `GTBOX_LOCALE_TEST_SPIN` 诊断开关（仅测试用，默认关闭）。

## 6. 复现原始命令（本次实际执行）

```powershell
# 1) 基线（未注入）x64：
cmd /c "cd /d <外部run\x64> && native\locale\bin\x64\gtbox_locale_probe.exe > baseline.txt 2>&1"
# 2) 注入 x64（成功）：见第 2 节 LocaleCoreHost 命令；本次输出见 artifacts\x64-native-hooked-host.txt（尾部 success=True stage=ok pid=4988 arch=x64 hookCount=59）。
# 3) x86：同一命令换 x86\gtbox_locale_probe.exe → stage=TargetExitedBeforeReceipt, 退出码 0xC0000005。
# 4) .NET Framework x64：csc.exe /platform:x64 /out:<外部>\FxProbe64.exe tools\locale-own-probe\dotnetfx\Probe.cs → Host 注入 → stage=InjectFailed。
# 5) .NET 8 x64：dotnet publish tools\locale-own-probe\net8\Probe.csproj -c Release -r win-x64 --self-contained false --artifacts-path <外部> → Host 注入 → stage=InjectFailed。
```
