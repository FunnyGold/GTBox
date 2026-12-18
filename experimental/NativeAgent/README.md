# P2-5 B · 最小用户态 in-process agent / injector（2026-12-16）

> 用户已授权在 `E:\Other\Game` 进行写入/注入测试。用户明确说该目录游戏都是单机、不联网；用户明确要求的约束是**不主动上传/推送 GitHub**（除非另行明确指示）。“不碰联机/反作弊/DRM/内核/隐藏”是助手自行采用的技术范围/安全边界，**不是用户逐条确认的要求**。本目录只做可验证的最小用户态 DLL 注入实验，默认不加入 GTBox 主构建。

## 组成

- `GTBoxAgent32.lpr` → 用现有 FPC 3.2.2 (`i386-Win32`) 编译为 `bin\GTBoxAgent32.dll`（32 位，WOW64 目标）。
  - 只导出一个函数 `GTBoxAgentProcess(ReqPtr)`。
  - 无后台线程、无 hook、无网络、无文件写入。
  - 请求缓冲由调用方（injector）在目标进程中用 `VirtualAllocEx` 分配；命令：PING、READ32、TRANSACTION_SMI32（校验旧值→写新值→读回；读回失败回滚）。
  - 2026-12-16 修复：访问目标内存前用 `VirtualQuery` 校验地址有效性，避免 stale 地址导致 renderer 访问违规崩溃；无效地址返回 exit=6。
- `NativeAgentInjector/`（.NET 10 console，x64）：
  - `OpenProcess` 申请 `CREATE_THREAD|QUERY_INFORMATION|VM_OPERATION|VM_READ|VM_WRITE`。
  - 通过远程 `LoadLibraryW` 加载 DLL，读远程 HMODULE；解析本地 PE 导出表定位 `GTBoxAgentProcess` RVA；调用后以远程 `FreeLibrary` 卸载。
  - 前后用 `EnumProcessModulesEx(LIST_MODULES_ALL)` 核对 agent DLL 是否加载/卸载；等待每个远程线程退出并关闭 handle。

## 构建

```powershell
# 32 位 DLL（本机已有 FPC 位于 CHM页匠\tools，不在 E:\LinShi\AI 根目录新增内容）
& 'E:\LinShi\AI\DSH\软件\CHM页匠\tools\fpc\install\bin\i386-Win32\fpc.exe' -Mdelphi -B -O1 -o'bin\GTBoxAgent32.dll' GTBoxAgent32.lpr
dotnet build experimental\NativeAgent\NativeAgentInjector\NativeAgentInjector.csproj -c Debug
```

## 用法与 2026-12-16 实测

```powershell
$inj = 'experimental\NativeAgent\NativeAgentInjector\bin\Debug\net10.0-windows\NativeAgentInjector.exe'
$dll = 'experimental\NativeAgent\bin\GTBoxAgent32.dll'
# 只注入/调用 PING/卸载：
& $inj ping <rendererPid> $dll
# 在已加载 Sana 第24号存档的 renderer 上对已定位的活跃金币 Smi 地址：
& $inj roundtrip-smi32 <rendererPid> $dll <0xaddress> 78701 78702
```

实测结果（详见 `docs\evidence\p2-5b-native-agent-roundtrip.txt`）：

- `ModulesBefore=78 AgentLoadedBefore=False` → `AgentLoaded Handle=0xB0D0000` → `ModulesAfterLoad=79 AgentLoadedAfterLoad=True`
- `AgentPing Exit=0 Result=0x47544258 Result2=7220`（确认在 renderer 内部运行，返回自身 PID）
- 读旧值 `Raw=0x000266DA`（78701 Smi）→ 写新值 `0x000266DC`（78702 Smi）→ 读回一致
- Undo 写回 `0x000266DA` → 读回一致
- `AgentUnload Exit=1` → `ModulesAfterUnload=78 AgentStillLoaded=False`
- renderer/main 仍 Responding=True；重扫金币原值仍唯一命中；存档哈希前后一致。

## 注意 / 已知边界

- 注入的是单一 32 位无保护 NW.js 单人样本（Sana v1.2），不宣称通用；不是 hook，尚未对任何 JS 原生函数打补丁。
- 曾遇到：重复使用 GC 前旧地址时 agent 无地址校验导致 renderer 访问违规退出；随后给 agent 加了 `VirtualQuery` 校验并用新进程/新定位地址重测通过。`docs\evidence\p2-5b-native-agent-invalid-address.txt` 记录无效地址安全返回 exit=6 + 正常卸载。
- 仍需要下一次重载/GC 后重定位（地址不是固定指针）；后续可做指针/AOB 稳定定位。

## IAT detour（2026-12-16 第3轮）

agent 现在额外支持 4 类 IAT detour 命令（只计数并转发原函数，不改变返回值）：

```powershell
# 在真实 renderer 的 nw.dll 中安装 QueryPerformanceCounter hook，观察约2.4秒调用次数，再恢复原始 IAT 并卸载：
& $inj hook-qpc <rendererPid> $dll nw.dll
# 其它可选（本样本中未被消息泵调用，计数为0，退出码5）：
& $inj hook-peek <rendererPid> $dll nw.dll
& $inj hook-getmessage <rendererPid> $dll nw.dll
& $inj hook-gettickcount <rendererPid> $dll nw.dll
```

实测 `hook-qpc` 成功（`docs\evidence\p2-5b-native-agent-hook-nw-qpc.txt`）：

- `nw.dll` base `0x52C70000`，QPC IAT RVA `0x410A6C8`，slot `0x56D7A6C8`
- 原指针 `0x75AB9970` → detour `0x051215E0`
- 计数 `0 → 12294 → 24392`（±1.2s 两次采样）
- 恢复原指针 `0x75AB9970` 读回匹配，`AgentUnload Exit=1`，模块数 `78→79→78`
- renderer/main 仍 Responding=True；存档哈希未变

负结果：`PeekMessageW`/`GetMessageW` 在本样本对应 IAT 槽位安装成功并恢复成功，但计数0，说明不是实际消息泵路径；对应日志保留在 `docs\evidence\`。

## 单命令端到端（第4轮）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\experimental\NativeAgent\scripts\Test-SanaEndToEnd.ps1
```

脚本自动启动 Sana→加载 File24→`--locate-pair`→`roundtrip-smi32`→`hook-qpc`→核对 Responding/模块卸载/存档哈希/无残留，输出到 `docs\evidence\p2-5b-e2e-sana.txt`。最近一次 `E2E_RESULT=PASS`。

2026-12-16 第三阶段第4轮：E2E 使用 `AttachThreadInput` + `SetForegroundWindow` 修复后台进程无法把 Sana 带到前台导致按键丢失的回归；修复后重测 `foreground=True`、`LocatePair=OK`、`E2E_RESULT=PASS`，证据 `docs\evidence\p2-5b-cli-e2e-focusfix.json`。
第三阶段第5轮：E2E 加载后对 locate 增加最多8次×2秒轮询重试，解决自动 Enter 后存档尚在加载的时序竞态；连续3次重载 3/3 PASS（`docs\evidence\p2-5b-e2e-stability3-summary.txt`），同时保留此前 2/3 失败记录 `p2-5b-e2e-stability2-summary.txt`。

## V8 属性名锚点定位（第三阶段第6轮）

只读探针新动作：`NativeReadOnlyProbe.exe <pid> --locate-names _gold _steps --no-modules`

- 搜索 V8 内部字符串 `_gold`/`_steps`（校验 String 头 map 指针 + Smi 长度字段）；
- 扫描指向该字符串（tagged base+1）的32位引用，按字典条目 `[key,value,details]` 取 `ref+4` 的 Smi 字段地址；
- 对 `_gold`/`_steps` 字段取最近配对，输出 `LocateNames=OK GoldAddress=… StepsAddress=…`。

实测 Sana renderer29796：`_gold` 字段 `0x12C136D8`（Smi `0x266DA`=78701），`_steps` 字段 `0x12C136A8`（Smi `0x15E0A`=44805）；写入78702后仍定位同一槽并读到78702，再恢复78701。CLI 新动作 `locate-names`、`roundtrip-names`、`e2e-sana-names`；E2E 脚本可加 `-UseNameAnchor`。连续3次真实重载 E2E 3/3 PASS（`docs\evidence\p2-5b-name-anchor-e2e-summary.txt`），三轮地址分别为 `0xBBF7208`/`0x13254FD8`/`0x12D2B51C`。

## 行为级 hook：QPC 返回值偏移（第二阶段第1轮）

`hook-qpc-offset <rendererPid> <dll> [module] [offsetTicks]`（默认 `nw.dll`、250000）：

1. 安装 `QueryPerformanceCounter` IAT detour；
2. `CmdHookQpcSetOffset` 设置偏移；detour 调用原函数后给返回的计数加 offset，并累计 `QpcModifiedCount`；
3. 约1.2秒后通过 `CmdHookQpcStats` 输出 `ModifiedCalls` 与实际 `AppliedOffsetTicks`；
4. 清零 offset → 统计 ModifiedCalls=0；
5. 恢复原 IAT 指针，卸载 agent，校验模块数。

实测 9484 次返回被改写（offset=250000），清零后0次；原指针恢复、模块 78→79→78、renderer/main Responding=True、存档哈希未变。证据 `docs\evidence\p2-5b-native-agent-hook-qpc-offset.txt`。

第三阶段第2轮增加同进程计时对比（`CmdHookQpcProbe=21`）：偏移活动时原 QPC 与已挂钩 IAT 目标返回值差 **250002 ticks**（请求250000），清零后差 **2 ticks**；`QpcTimingEffectObserved=True`。证据 `docs\evidence\p2-5b-native-agent-hook-qpc-offset-timing.txt`。

负结果：`hook-key <pid> <dll> nw.dll 0x28` 给 `GetAsyncKeyState` IAT 安装强制 VK_DOWN detour，安装/恢复成功但调用计数=0（`docs\evidence\p2-5b-native-agent-hook-key.txt`），说明该样本输入非此导入轮询；未造成移动，不作为成功。

## 统一结构化实验 CLI（第二阶段第3轮）

`scripts\gtbox-native-cli.ps1` 默认关闭、仅手动调用，每个动作输出一个 JSON：

```powershell
$cli = '.\experimental\NativeAgent\scripts\gtbox-native-cli.ps1'
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action save-values -Slot 24
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action save-values -GameRoot <A Nursery root> -Slot 3
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action locate -Pid <rendererPid>
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action roundtrip -Pid <rendererPid> -Address 0x...
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action roundtrip-auto -Pid <rendererPid>
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action hook-qpc-offset -Pid <rendererPid> -Module nw.dll -Offset 250000
powershell -NoProfile -ExecutionPolicy Bypass -File $cli -Action e2e-sana
```

成功输出 `success:true` 且 exit0；失败输出 `success:false`/`error` 且 exit1。实测日志：`docs\evidence\p2-5b-cli-e2e.json`（e2e-sana, `E2E_RESULT=PASS`，exit0）与 `docs\evidence\p2-5b-cli-failure.json`（无效 PID，exit1）。

`roundtrip-auto` 每次先通过只读探针运行时重定位，再执行 agent 写/Undo；定位失败直接拒绝写入。实测日志 `docs\evidence\p2-5b-cli-roundtrip-auto.json`（`success=true`，goldAddress=`0x143B34F8`）。

`-Gold/-Steps/-NewGold` 默认0时，`locate/roundtrip/roundtrip-auto` 会从 `-GameRoot`、`-Slot` 对应存档只读解码自动填充，`NewGold=Gold+1`；`save-values` 可单独查看解码结果（Sana slot24、第二样本 slot3 已实测）。
