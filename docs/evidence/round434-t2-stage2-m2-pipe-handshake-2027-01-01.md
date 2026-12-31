# Round334 T2 Stage2 M2 第一阶段：G1 命名管道协议级握手（C# 生产传输层 + FPC i386 独立客户端）

- 日期：2027-01-01
- 轮次：goal Round 334（文档续号 Round334；审计 r436）
- 性质：**T2 Stage2 预研/注入主线，协议级验证**；无产品代码改动，H 仍为 **1.89.14**；未改探针 DLL、未启动游戏、未注入、未做作弊 UI 验收（不计入用户重定的作弊 UI 验收）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r436-t2-stage2-m2-pipe-handshake`
- 新增实验源码：`experimental/RgssEvalProbe/g1_pipe_client.lpr`

## 1. 本轮目标与边界

M1（r434）已证明 FPC 与 C# 生产实现在固定向量上的请求/响应 HMAC 规范串与 GTB1 帧编码逐字节一致。本轮进入 **M2 第一阶段：真实命名管道上的协议级握手**：

- 宿主侧**不写测试专用协议**，直接使用生产 `GTBox.Core.Injection.BridgePipeServer` + `BridgeSessionGate`（默认时间窗 30s、默认 4096 重放缓存、默认 ping/capabilities/shutdown 处理与审计 sink）；
- 客户端为 **FPC 3.2.2 i386-Win32 独立可执行文件**，通过 Win32 `CreateFileW` 连接 `\\.\pipe\GTBox.Bridge.<sid>.<random>`，独立完成 GTB1 帧、请求签名、响应 JSON 解析、响应 HMAC 验签与字段绑定检查；
- 本轮**不修改探针 DLL**，不实现 `GTBoxRgssG1Init/Stop`、探针后台管道线程、状态机、命令白名单或游戏内执行；这些属于 M2 第二阶段/M3。

## 2. 实现

### 2.1 C# 测试宿主（审计目录 `cs/`）

`G1PipeHarness.csproj` 引用 `G:\AI\DeepSeek\GTBox\src\GTBox.Core\GTBox.Core.csproj`；`Program.cs` 每次运行：

1. `BridgeSessionToken.Create()` 生成全新随机 128-bit `sid` 与 32 字节会话密钥；
2. `new BridgeSessionGate(token, auditSink: ...)` 使用默认 30s 时间窗、4096 重放缓存、默认操作处理；
3. `new BridgePipeServer(token, gate).Start()` 启动生产命名管道服务端；
4. 以参数 `<pipeName> <sid> <keyHex>` 启动 FPC 客户端（临时测试 token，仅存在于进程参数与本轮测试；**不写入 summary/证据**），读取 stdout/stderr 与退出码；
5. 回读 `gate.ShutdownRequested` 与 `auditSink` 审计记录，输出 `summary.json`；正常 `DisposeAsync` 停止服务端。

### 2.2 FPC i386 独立管道客户端（`experimental/RgssEvalProbe/g1_pipe_client.lpr`）

- **连接**：`CreateFileW` 打开 `\\.\pipe\<pipeName>`（`GENERIC_READ|GENERIC_WRITE`、`OPEN_EXISTING`），最多重试 100 次×50ms，失败输出 `CONNECT_FAILED`。
- **帧**：GTB1 帧头 16B = `magic(4)="GTB1"` + `version=1` + `type`(1=request, 2=response) + `flags=0`(2B LE) + `payloadLen`(4B LE) + `reserved=0`(4B)；读取时校验 magic/version/type/flags/reserved 与 `payloadLen <= 16368`。
- **请求签名**：Win32 CryptoAPI (`PROV_RSA_AES`, SHA-256) 独立实现 HMAC-SHA256；规范串 = `gtbox.bridge.v1.request-auth\0` + 4B BE 长度前缀的 `sid/nonce/op/payload` + 8B BE `ts` + 8B BE `seq`。时间用 `GetSystemTimeAsFileTime` 转 Unix 毫秒；nonce 用 `CryptGenRandom` 生成 16 字节随机数（32 位小写 hex）。
- **请求 JSON**：`{"v":1,"sid":"…","nonce":"…","ts":…,"seq":…,"op":"…","payload":"","mac":"…"}`（仅空 payload 的 ping/capabilities/shutdown；不发送 command/text 业务负载）。
- **响应解析/验签**：独立严格解析扁平 JSON 对象（8 个字段必须各出现一次、未知字段/重复键/尾随数据拒绝，支持 `\uXXXX` 转义与 UTF-8 输出）；校验 `v=1`、`sid`、`nonce`、`seq`，并按响应规范串（域 `gtbox.bridge.v1.response-auth\0` + `sid/nonce/code/payload` + BE `version` + BE `seq` + 1B `ok`）验证 HMAC 后才输出 `mac_verified=True`。
- **边界**：客户端只支持本轮握手操作与空 payload 请求；不实现宿主时间窗外的 `expired` 构造、命令/文本负载、探针导出、线程或游戏执行。

### 2.3 六步握手场景

| # | seq | 操作 | 构造 | 预期 |
|---:|---:|---|---|---|
| 1 | 1 | ping | 随机 nonce N1，有效请求签名 | `ok=true, code=ok, payload=pong` |
| 2 | 2 | capabilities | 随机 nonce N2 | `ok=true, code=ok`，payload 精确等于 `{\"protocol\":\"gtbox.bridge.v1\",\"operations\":[\"ping\",\"capabilities\",\"shutdown\",\"capture_text\",\"apply_text\",\"command\"],\"text_protocol\":\"gtbox.bridge.v1.text\",\"command_policy\":\"allowlist\"}`（184 字节） |
| 3 | 3 | ping | 随机 nonce N3，请求 MAC 末位十六进制翻转 | `ok=false, code=unauthorized`，响应仍验签成功 |
| 4 | 4 | ping | 复用第 1 步 nonce N1（请求重新有效签名、seq=4） | `ok=false, code=replay`，响应仍验签成功 |
| 5 | 5 | shutdown | 随机 nonce N5 | `ok=true, code=ok, payload=shutdown`；`gate.ShutdownRequested=true` |
| 6 | 6 | ping | 随机 nonce N6，shutdown 后请求 | `ok=false, code=shutdown`，响应仍验签成功 |

## 3. 结果（3 次独立运行）

审计 `verification.json` 汇总：`all_runs_ok=true`。每次运行使用不同随机会话、密钥、管道与 nonce；`client_exit=0`、`client_timed_out=false`、`spawn_error=false`、`shutdown_requested=true`、`client_stderr=""`、客户端 stdout `ALL_OK=True`、6 条响应全部 `mac_verified=True`，Gate 审计 6 条记录的操作/结果/顺序完全一致：

`ping ok ok → capabilities ok ok → ping false unauthorized → ping false replay → shutdown ok ok → ping false shutdown`

| 运行 | session_id | 管道名（随机段） | 结果 |
|---|---|---|---|
| run1（顶层 summary/client） | `6b9494932270ef9bef504188ac433fb2` | `GTBox.Bridge.6b9494932270ef9bef504188ac433fb2.BA76841B25BDB3C2AEFE71AC2169B8AC` | 6/6 响应 MAC 验证 + 6/6 预期检查通过，exit0 |
| run2 | `b9ac40bac03797b0d01466819245e15c` | `GTBox.Bridge.b9ac40bac03797b0d01466819245e15c.EBB01EDDBE0E5B12B340D5C0F825B20B` | 同上，exit0 |
| run3 | `7808f564d41fcdfa54465f36e3829844` | `GTBox.Bridge.7808f564d41fcdfa54465f36e3829844.38F57E2D43F7E6B8BB51FC7245E57927` | 同上，exit0 |

关键客户端输出（run1，与实际 `client.out.txt` 一致）：

```
connected=True pipe_prefix=GTBox.Bridge.6
session_start sid_len=32 nonces_ready=True
response seq=1 op=ping ok=true code=ok payload_len=4 mac_verified=True
CHECK_OK ping ok=true code=ok
response seq=2 op=capabilities ok=true code=ok payload_len=184 mac_verified=True
CHECK_OK capabilities ok=true code=ok
CHECK_OK capabilities_payload_exact=True
response seq=3 op=ping ok=false code=unauthorized payload_len=0 mac_verified=True
CHECK_OK tampered_mac ok=false code=unauthorized
response seq=4 op=ping ok=false code=replay payload_len=0 mac_verified=True
CHECK_OK replay_nonce ok=false code=replay
response seq=5 op=shutdown ok=true code=ok payload_len=8 mac_verified=True
CHECK_OK shutdown ok=true code=ok
response seq=6 op=ping ok=false code=shutdown payload_len=0 mac_verified=True
CHECK_OK post_shutdown_ping ok=false code=shutdown
ALL_OK=True
```

- FPC 可执行：`r436/g1_pipe_client.exe` 105,472B SHA-256 `32fc3fa9d059536643a4d791220385f2676418a889d206a79ddd98fa89ba4af4`。
- FPC 源码：`experimental/RgssEvalProbe/g1_pipe_client.lpr` SHA-256 `dc6d0fb935bba62477bf8b9e6345c7a39ec27a3711a5fed7855dd5f98afa7acb`（审计目录保留副本）。
- 客户端 x86（FPC target `i386-win32`）→ 服务端 x64（.NET C#）跨位数命名管道握手已验证；这是协议层跨位数测试，**不是** x86 探针 DLL 注入验收。
- Gate `auditSink` 记录的时间戳（run1，Unix ms）：`1798742293863, 1798742293878, 1798742293882, 1798742293885, 1798742293887, 1798742293889`；6 条 `PayloadChars=0`。

## 4. 构建/工具链记录

- FPC 版本 3.2.2，`fpc_exit=0`、743 行编译、3 个 managed-result 警告（`AnsiString`/`TBytes` 返回值初始化提示，不影响输出与结果）。
- 与 M1 相同，FPC 自带 GNU `ar.exe` 在本机创建归档报 `Permission denied`；本轮把 FPC 的 `bin/units/msg/unicode` 复制到 `%TEMP%\g1pipe-m2`，将副本 `ar.exe` 替换为 llvm-mingw `ar.exe` 后编译成功；**原 FPC 安装未改**，临时副本已删除。
- C# 测试宿主 `dotnet run` exit0；构建输出中仅有 `GTBox.Core` 原有 `CA1416` 平台警告，无本轮新增编译错误。审计目录已清理 `cs/bin`、`cs/obj` 中间物。
- 审计 `manifest-sha256.txt` 21 个文件（cs 源码、FPC 源码副本/exe/build 日志、harness 输出、三次运行 summary/client 输出、verification.json）。

## 5. 明确未完成 / 边界

1. **未修改探针 DLL**：`GTBoxRgssG1Init/Stop` 导出、管道后台线程、停止同步、状态机（RemoteHmac↔G1Active→Disabled）、旧入口互斥均未实现；这属于 M2 第二阶段。
2. **未做真实游戏/注入/作弊 UI 验收**：未启动任何游戏、未注入、未操作悬浮层；本证据不计入“GTBox UI→注入桥→真实状态读回”的作弊验收，也不改变 T2 Stage1 的当前验收基线。
3. **未测**：过期时间戳（`expired`）、超大/非法帧与模糊输入、时间窗边界、会话 token 轮换、管道 ACL/PID 证明、`command`/`capture_text`/`apply_text` 负载、探针侧命令白名单与 `state_read`。
4. **seq 语义**：`BridgeSessionGate` 本轮不按序号单调性拒绝（仅时间窗+重放缓存+验签）；客户端按 1..6 递增发送，但未验证乱序序号策略。
5. 未推送、未 Release、未签名；远端 main 仍 `0cd36131390dc4894781e94c4707e186bccf708c`；G/E 此前领先远端 1 提交（发布记录 `4f1225a9`）；下一按节奏推送节点 **Round335**。
6. 无产品代码/版本改动：H 仍 `1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c`；APPDATA 未碰、无残留进程。

## 6. 下一步

- **M2 第二阶段（下一轮优先）**：在 `GTBoxRgssProbe32.lpr` 增加最小 `GTBoxRgssG1Init/Stop` 与后台管道客户端线程，复用本轮 FPC 协议实现，先做“探针内 ping/capabilities/shutdown + 失败关闭/旧远程线程入口互斥”的隔离自测；不直接切入命令执行。
- 随后 M3：固定 command 白名单（`gold_add_10000`/`toggle_god`/`toggle_wall`/`toggle_no_encounter`/`speed_set:2|4`/`restore_all` + 可选 `state_read`）与主线程 `RGSSEval` 执行、失败关闭；再评估 M4 真机灰度。
- **Round335 推送检查**：核对 G/E clean、E ff 同步、远端 main SHA，再从 E 推送 main（每 10 轮一次，不擅自 Release/签名）。
