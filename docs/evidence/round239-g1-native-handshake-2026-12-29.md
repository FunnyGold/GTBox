# Round96 证据（注入主线）：原生 Rust bootstrap + HMAC 认证命名管道握手（x64/x86）

日期：2026-12-29（Asia/Shanghai）
轮次：Round 96（T1 G1 自研 DLL 注入器 v1）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r239-g1-native-handshake`
版本：1.88.63（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（真实进程注入 + 原生 DLL + 认证 IPC 握手），非脚本安装/非字体分支。

## 1. 目的与完成范围

在 Round94/95 的 `EarlyInjector` + `inject-early` 通用早期注入基础上，补上 G1 的关键缺口：**原生 DLL 在真实目标进程内连接托管命名管道，按 `BridgeProtocol` 做 HMAC-SHA256 认证的 `ping` / `capabilities` / `shutdown` 握手**。本轮完成：

1. 新增 `native/g1` Rust workspace：`gtbox_g1_bootstrap.dll`（x64/x86）与自测目标 `gtbox_g1_target.exe`（x64/x86）、`build.ps1`、README。
2. 托管端 `BridgeResponseAuth` 规范修复（跨语言联调发现的真实 bug，见 §3）。
3. 审计 harness `G1NativeHandshakeProbe`：正确 key → 3 项握手成功；错误 key → 服务端 `unauthorized` + 原生端拒绝未认证响应。
4. `native/g1/bin/{x64,x86}/gtbox_g1_bootstrap.dll` 随 App/CLI 构建输出与 `publish.ps1` 发布到 `g1\{x64,x86}\`。
5. 新增 1 条响应认证规范回归自测；Debug **1773/1773**；版本 1.88.63 发布/安装 H/门禁/镜像见 §5。

## 2. 原生 bootstrap 设计

- 入口：`DllMain(DLL_PROCESS_ATTACH)` 只做 `DisableThreadLibraryCalls` + `CreateThread` 启动 worker；worker 读环境变量并执行握手（与 `native/locale` 相同的成熟模式，避免 loader lock 内复杂操作）。
- 零第三方 Rust 依赖：`hmac`/`sha2` 依赖链的 `generic-array`/`serde_json` 带 build script，会要求宿主 MSVC `link.exe`（本机无 VS Build Tools）；因此自带 SHA-256/HMAC-SHA256/hex 与扁平 JSON 解析/编码。交叉语言握手成功即验证了 SHA-256/HMAC 与 C# `HMACSHA256` 一致。
- 帧：GTB1 16 字节头（magic、version=1、type=1 请求/2 响应、flags=0、payloadLen u32 LE、reserved=0）+ UTF-8 JSON；单帧上限 16384B。
- 请求签名域：`"gtbox.bridge.v1.request-auth\0"` + 4B BE 长度前缀的 `sid`/`nonce`/`op`/`payload` + int64 BE `ts` + int64 BE `seq`；小写 hex MAC。
- 响应签名域：`"gtbox.bridge.v1.response-auth\0"` + 4B BE 长度前缀的 `sid`/`nonce`/`code`/`payload` + **int32 BE version** + **int64 BE seq** + 1B ok。
- 请求序列：`ping`(seq=1, payload="") → 期望 `ok/ok/"pong"`；`capabilities`(seq=2) → 期望含 `"protocol":"gtbox.bridge.v1"` 与 `ping`/`capabilities`/`shutdown`；`shutdown`(seq=3) → 期望 `ok/ok/"shutdown"`。
- 每个请求随机 nonce：16 字节 `BCryptGenRandom`（`BCRYPT_USE_SYSTEM_PREFERRED_RNG`）；时间戳 `SystemTime` 当前 Unix ms。
- 响应校验：version/sid/nonce/seq/类型/长度，再用会话密钥重算响应 HMAC 并常量时间比较；验签失败时**不采信**未认证的 `code` 字段。
- 状态文件：只写 `stage/error/failedOperation/ping/capabilities/shutdown/capabilitiesBytes/capabilitiesPayload/elapsedMs`；**不写密钥**。状态写入用 `.tmp` + rename。
- 最小权限/边界：环境变量注入；管道为 `PipeOptions.CurrentUserOnly` + 128-bit 随机段；仅 `ping/capabilities/shutdown`；无任意 eval、无内存读写、无网络。

## 3. 跨语言联调发现的 C# 协议 bug（已修复）

第一轮原生握手实测：服务端审计 `ping ok`（说明原生请求 HMAC/帧/JSON 全对），但原生端验响应 HMAC 失败。对照 `BridgeResponseAuth.BuildCanonicalSigningInput` 发现：

```csharp
Span<byte> number = stackalloc byte[8];
BinaryPrimitives.WriteInt32BigEndian(number[..4], response.Version);
BinaryPrimitives.WriteInt64BigEndian(number, response.Sequence); // 8 字节写入覆盖了前面的 version
stream.Write(number);
```
`number` 只有 8 字节，int64 sequence 覆盖了 int32 version，导致签名/验签实际都**没有覆盖 version**（与注释/设计不一致）。由于此前只有 C# 自签自验，没有外部向量，未暴露。

修复：改为 `stackalloc byte[12]`，`WriteInt32BigEndian(number[..4], version)` + `WriteInt64BigEndian(number[4..], sequence)` + 1B ok。新增回归断言在 `SelfTest.G1BridgeTransport.cs`：规范长度 129（sid 32 字符、nonce 32 字符、code `ok`、payload `pong`）且尾 13 字节等于 `00000001 0000000000000007 01`。旧测试仅自洽，无硬编码向量受影响；`bridge-selftest` 等复验通过。

另：`Process.GetProcessById(pid)` 得到的外部进程在 .NET 中读取 `.ExitCode` 会抛 `InvalidOperationException`（harness 首轮 `targetExit=-998`）；harness 改用 Win32 `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)` + `GetExitCodeProcess` 读取退出码，之后 x64/x86 均得到真实 `0`。

## 4. 构建产物

构建命令：
```
powershell -NoProfile -ExecutionPolicy Bypass -File G:\DeepSeek\GTBox\native\g1\build.ps1 `
  -ToolchainDir G:\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin
```
结果 exit0；两架构均 `no libunwind.dll import (static libunwind OK)`（`g1-build.log`）。

| 产物 | 大小 | SHA-256 |
|---|---|---|
| `native/g1/bin/x64/gtbox_g1_bootstrap.dll` | 4,469,760 B | `ff0725860ad174f04d7c59586d9f3ac9cb1673303124af17a711a2fc9719c734` |
| `native/g1/bin/x86/gtbox_g1_bootstrap.dll` | 4,210,176 B | `fb06bc0c5ee59c623028e28e490e590c84ddf93dfb4fb4a96f7afafac93a1b0f` |
| `native/g1/bin/x64/gtbox_g1_target.exe`（自测目标，不入库/不随产品） | 4,467,200 B | `697a8bffde961609d615b1e33921e900c391b37bbca09b08f48673c2f8575765` |
| `native/g1/bin/x86/gtbox_g1_target.exe`（自测目标，不入库/不随产品） | 4,211,200 B | `0c8b50a8ae3104be130744865511cefdc693e0c6e37df19fa0bac2098edc14a7` |

导出（`llvm-readobj --coff-exports` x64）：`DllMain`、`GTBoxG1BootstrapVersion`。

> 构建哈希说明：LLVM-MinGW/LLD 重链会写入非确定性字段（同源重建哈希每次不同：首建 `506f2e…`/`a7d4b0…`，二建 `a7aa…`/`fd50…`，最终提交 `ff0725…`/`fb06bc…`）。上表为**最终提交二进制**的度量；行为验证（run3）使用同一份最终二进制。

## 5. 真实注入 + 握手证据

审计 harness：`r239-g1-native-handshake\G1NativeHandshakeProbe`（引用 `G:\DeepSeek\GTBox\src\GTBox.Core\GTBox.Core.csproj`）。
流程：`BridgeSessionToken.Create()` → `BridgeSessionGate(token, auditSink)` → `BridgePipeServer(token, gate).Start()` → `EarlyInjector.Launch(target, bootstrap, env)` → 等待状态文件/审计 → 等待目标退出 → `server.DisposeAsync()`。

- 正确 key：`GTBOX_G1_KEY` = 真实 32B key hex。
- 错误 key：`GTBOX_G1_KEY` = 真实 key 但首字节 XOR 0xFF；同一 gate/server 配置。
- 目标保持存活：correct `GTBOX_G1_TARGET_MS=5000`，wrong `2500`；目标写 start/end marker 后 exit 0。
- 输出：`handshake-run3.out.txt`；逐场景结果：`run\{x64,x86}-{correct,wrong}-result.json`、`-status.json`、`-marker.txt`。

### 5.1 x64 正确 key（`run\x64-correct-result.json`）

- 注入：`success=True stage=ok`，PID **45952**，moduleBase **0x63300000**，injectionThreadId **10636**，`entryGateUsed=True`，`receiptSkipped=True`，inject elapsed **2860ms**。
- 进程模块：`processModuleFound=True`（`gtbox_g1_bootstrap.dll` 出现在目标进程模块列表）。
- 原生状态：`stage=ok`、`ping=ok`、`capabilities=ok`、`shutdown=ok`、`capabilitiesBytes=184`、`elapsedMs=131`；capabilities 为 `{"protocol":"gtbox.bridge.v1","operations":["ping","capabilities","shutdown","capture_text","apply_text","command"],"text_protocol":"gtbox.bridge.v1.text","command_policy":"allowlist"}`。
- 服务端审计：`seq=1 op=ping ok=True code=ok`；`seq=2 op=capabilities ok=True code=ok`；`seq=3 op=shutdown ok=True code=ok`；`gate.ShutdownRequested=True`。
- 目标：marker `start pid=45952 arch=x64 sleepMs=5000` / `end ... elapsedMs=5034`；targetExit=**0**。
- 断言 17/17 PASS。

### 5.2 x64 错误 key（`run\x64-wrong-result.json`）

- 注入：`success=True stage=ok`，PID **40060**，moduleBase **0x63300000**，injectionThreadId **41700**，inject elapsed **65ms**。
- 进程模块：`processModuleFound=True`。
- 原生状态：`stage=ResponseMacInvalid`、`failedOperation=ping`、`ping=failed`、`error=response HMAC mismatch for op=ping (wrong session key or tampered response)`、`elapsedMs=2`；capabilities/shutdown 仍 `pending`。
- 服务端审计：`seq=1 op=ping ok=False code=unauthorized`；无成功 shutdown；`gate.ShutdownRequested=False`。
- 目标：marker start/end（`elapsedMs=2519`）；targetExit=**0**。
- 断言 11/11 PASS。

### 5.3 x86 正确 key（`run\x86-correct-result.json`，WOW64 目标）

- 注入：`success=True stage=ok`，PID **39080**，moduleBase **0x5A1B0000**，injectionThreadId **40360**，`entryGateUsed=True`，`receiptSkipped=True`，inject elapsed **2856ms**。
- 进程模块：`processModuleFound=True`（模块列表含 x64 加载器/WOW64 模块与 `gtbox_g1_bootstrap.dll`）。
- 原生状态：`stage=ok`、`ping=ok`、`capabilities=ok`、`shutdown=ok`、`capabilitiesBytes=184`、`elapsedMs=3`。
- 服务端审计：ping/capabilities/shutdown 三条 `ok=True code=ok`（seq 1/2/3）；`ShutdownRequested=True`。
- 目标：marker start/end（`elapsedMs=5036`）；targetExit=**0**。
- 断言 17/17 PASS。

### 5.4 x86 错误 key（`run\x86-wrong-result.json`）

- 注入：`success=True stage=ok`，PID **36024**，moduleBase **0x5A1B0000**，injectionThreadId **39440**，inject elapsed **71ms**。
- 进程模块：`processModuleFound=True`。
- 原生状态：`stage=ResponseMacInvalid`、`failedOperation=ping`、`ping=failed`、`elapsedMs=1`。
- 服务端审计：`seq=1 op=ping ok=False code=unauthorized`；`ShutdownRequested=False`。
- 目标：marker start/end（`elapsedMs=2528`）；targetExit=**0**。
- 断言 11/11 PASS。

总结果：`ALL_SCENARIOS_PASS`，probe_exit=0。

## 6. 门禁与状态

- Debug CLI/App 构建 exit0；Debug selftest **1773/1773 PASS**（`r239-g1-native-handshake\selftest-debug\logs\selftest-20261229-055343.log`；含新增响应规范回归断言，以及原有 `G1响应认证`/`G1管道` 全过）。
- Debug 输出含 `g1\x64\gtbox_g1_bootstrap.dll` 与 `g1\x86\gtbox_g1_bootstrap.dll`（App 与 CLI 均含）。
- 版本 **1.88.63**（六文件 bump）；本地 `publish.ps1` 增加 g1 复制校验；H 安装/门禁/镜像见下方收尾记录。

### 6.1 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `e95f418e`（1.88.63，含最终 `ff0725…`/`fb06bc…` 二进制）重建 publish+setup 成功（`publish.log`/`setup.log`）；发布包 `dist\GTBox-1.88.63-win-x64\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 与测试二进制 SHA-256 一致。
- H 静默安装成功：`1.88.63+e95f418ea5b067da76f439f553cd11c51760eb46`（GTBox/CLI 一致）；`H:\Game\Other\GTBox\g1\{x64,x86}\gtbox_g1_bootstrap.dll` 存在且哈希一致。
- H release selftest：**1772/1772 PASS**（`r239-g1-native-handshake\h-selftest\logs\selftest-20261229-062110.log`），含新增响应规范断言与原有 G1 管道测试。
- E 镜像 dist 保留 **1.88.60 / 1.88.61 / 1.88.62 / 1.88.63 四版**（各 Setup/zip/win-x64，5 版滚动保留）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名。

## 7. 边界与下一步

- 本轮只证明“注入 + 认证握手 + 干净退出（目标定时退出）+ 错误 key 拒绝”；**尚无**：
  - detach/unload / bootstrap 卸载或主动关闭目标；`shutdown` 仅置位 `BridgeSessionGate.ShutdownRequested`，由宿主后续处理；
  - 握手失败时的自动回滚/超时回退（当前 DLL 保留在目标内，仅写失败状态；目标按定时正常退出）；
  - 连接方 PID / 进程创建时间 / 路径归属的内核级证明（仍是管道随机名 + HMAC token 模型）；
  - 真实 Hook/桥行为（capabilities 仅声明白名单，未接 capture_text/apply_text/command）。
- 未在真实游戏上验证；仅单机离线自测目标；TLS/加壳/自校验/CLR 边界未变。
- 下一步（Round97，继续 T1）：把握手与生命周期连起来——`inject-early`/产品入口自动建立 token+管道会话并注入 bundled bootstrap、等待握手回执、失败超时回滚（终止/清理）、优雅关闭/退出与 detach 语义；再做至少 1 个真实非保护目标（如自有 RGSS/Win32 小目标）证据，再进入 T1 完成判据的“真实 Hook/桥行为”。

## 8. 证据文件清单

- 构建：`r239-g1-native-handshake\g1-build.log`、`harness-build.log`
- 握手运行：`r239-g1-native-handshake\handshake-run1.out.txt`（首轮失败，暴露 C# 响应规范 bug）、`handshake-run3.out.txt`（最终全绿）
- 逐场景：`r239-g1-native-handshake\run\x64-correct-*.json/txt`、`x64-wrong-*`、`x86-correct-*`、`x86-wrong-*`
- 自测：`r239-g1-native-handshake\selftest-debug\logs\selftest-20261229-055343.log`
