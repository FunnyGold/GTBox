# Round337 T2 Stage2 M3.1/M3.2 实验实现：纯 C# 模型 + Host-Outbound 传输/命令通道 + C# 假探针真实管道测试

- 日期：2027-01-01
- 轮次：goal Round 337（文档续号 Round337；审计 r441）
- 性质：**T2 Stage2 M3.1/M3.2 实验 C# 原型（注入主线/协议预研）**；仅新增 `experimental/RgssG1M3`，未进入产品构建/默认路径；无 FPC 探针修改、无产品代码/资产改动；H 仍 **1.89.14+ff210578…**；未启动游戏、未注入、未调用 RGSSEval、未做作弊 UI 验收。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r441-t2-stage2-m3-proto`（manifest 12 文件，校验全部一致）
- 实验项目：`experimental/RgssG1M3/`（`GTBox.Experimental.RgssG1M3.csproj` 仅引用 `GTBox.Core`；产品解决方案/产品 csproj 未引用，构建输出不入产品）

## 1. 本轮目标

按 Round336 冻结的 M3 HO（Host-Outbound）设计，先实现可在真实 Windows 命名管道上对测的 C# 最小闭环，不碰 FPC 探针与游戏：

- **M3.1 纯模型**：固定命令白名单/args、capabilities 子集严格解析、state schema（含 `modified/modifiedCount`/`cheatModule`）、`TryVerifyForRequest` 响应绑定、StateDigest 映射、宿主审计事件模型；
- **M3.2 宿主传输 + C# 假探针**：`BridgeOutboundPipeServer`（CurrentUserOnly、单连接、宿主先发请求）+ `RgssG1CommandChannel`（seq/nonce/绑定/单 in-flight/不自动重试/Unknown/Faulted/审计）+ `FakeRgssProbeClient`（真实命名管道客户端，模拟固定命令与状态）+ 3 轮测试。

## 2. 实现内容

### 2.1 纯模型（`RgssG1Models.cs`、`RgssG1Audit.cs`）

- `RgssG1Commands`：白名单 `gold_add_10000/toggle_god/toggle_wall/toggle_no_encounter/speed_set/restore_all/state_read`；`speed_set` 仅 `"2"`/`"4"`，其余命令 args 必须为空；`TryBuildPayload` 用 `BridgeTextProtocol.EncodeCommandRequest`；`TryParsePayload` 严格解析并校验白名单（非法 name/args → `forbidden`，坏 JSON/未知字段/重复键 → `malformed_payload`）。
- `RgssG1Profile` / `RgssG1Capabilities`：独立 capabilities 子集（`protocol=gtbox.bridge.v1`、`profile=rgss.vxace`、`profile_version=1`、`operations=[ping,capabilities,command]`、7 个 commands、`speed_set_args=[2,4]`、`state_schema=gtbox.rgss.state.v1`、`max_frame_bytes=16384`、`max_payload_chars=2048`、`max_in_flight=1`、`eval_timeout_ms=5000`、`audit=host`、`not_supported=[capture_text,apply_text,shutdown,arbitrary_eval,memory_read_write]`）；严格字段集、重复键、类型/集合校验，UTF-8 ≤2048B。
- `RgssG1State`：字段 `schema,ok,inGame,gold,god,wall,noEncounter,speed,mapId,mapName,playerX,playerY,modified,modifiedCount,cheatModule` 全部必需；严格类型/范围（gold≥0、speed 1..4、mapId≥0、playerX/Y≥-1、modified/modifiedCount 0..4 且相等且等于 `ComputeModified(god,wall,noEncounter,speed)`、mapName 控制字符/UTF-8 ≤512B）；JSON ≤2048B；中文 mapName 往返通过；`BuildJson` 用于假探针。
- `RgssG1StateDigest`：映射到 `RuntimeModifierState` 并调用既有 `RgssAudit.StateDigest`，得到与旧审计同口径的 64 hex 摘要（测试与直接调用比对）。
- `RgssG1ResponseVerifier.TryVerifyForRequest`：先 `BridgeResponseAuth.TryVerify`（MAC/版本/sid/格式），再强制 `response.Nonce==request.Nonce`、`response.Sequence==request.Sequence`、`response.Version==1`、`response.SessionId==token.SessionId`；错误非请求绑定返回 `unauthorized`。
- `RgssG1Audit`/`RgssG1AuditEvent`/`IRgssG1AuditSink`/`ListAuditSink`：实验宿主审计记录（transport `g1-named-pipe`、kind `g1_attach/g1_ping/g1_capabilities/g1_action/g1_state/g1_stop/g1_fail`、action/seq/ok/code/result/stateDigest/note），不存 key/HMAC/nonce/payload/状态 JSON 原文/地图名；写失败吞掉不影响会话。正式接入时由产品 `RgssAudit` 落盘（本轮未改 Core）。

### 2.2 Host-Outbound 传输与命令通道

- `BridgeOutboundPipeServer`：
  - 每实例随机管道名 `GTBox.Probe.<sid>.<128-bit随机hex>`；`NamedPipeServerStream(PipeDirection.InOut, maxInstances=1, Byte, Asynchronous | CurrentUserOnly)`；
  - `WaitForConnectionAsync` 内置连接等待上限 `connectTimeoutMs`（默认 3000ms，可调用方 ct 提前取消）；取消/超时/失败时 `CleanupPipeAsync` 释放并清空管道，`DisposeAsync` 取消、释放、等待/观察 accept 任务（≤500ms）；
  - `SendAsync` 改为 **internal**（仅本程序集通道可调用），并二次限制 op 仅 `ping/capabilities/command`；严格 GTB1 帧/响应 JSON 解码；请求超时默认 6500ms，超时抛 `TimeoutException`；不自动重试；构造校验与通道 token 同一 sid。
- `RgssG1CommandChannel`：
  - 构造要求 transport 与 token sid 一致；`PingAsync` 成功后 `CapabilitiesAsync` 才允许（强制 ping→capabilities 顺序）；两者成功 `Ready=true`（`Ready` 同时要求未 Faulted、未释放）；
  - 每个请求新 16B CSPRNG nonce、当前 Unix ms、会话内 seq 从 1 递增；一次仅一个 in-flight（信号量，非阻塞拒绝并发）；获取信号量后再次检查 Faulted/disposed；
  - 响应必须通过 `RgssG1ResponseVerifier.TryVerifyForRequest`；响应 payload UTF-8 ≤2048B；
  - **Faulted**：超时、IOException、EndOfStream、InvalidData（绑定/MAC/帧/JSON）、**调用方取消 OCE**、**ObjectDisposedException**（在途传输关闭）均置 Faulted，并置 `Unknown`（command）；之后拒绝所有发送，不自动重试；
  - **Unknown**：深测签名响应 `ok=false, code="unknown"`（非 state_read）置 Unknown；Unknown 下拒绝变更命令，只有 `StateReadAsync` 成功解析后才清除；
  - 审计：attach/ping/capabilities/action/state/stop/fail 事件写入注入 sink（可空）；`g1_state` 记录 StateDigest（成功时）；不写敏感原文；
  - `DisposeAsync` 只置 disposed、发 `g1_stop`，**不释放 SemaphoreSlim**，避免在途请求 finally `Release()` 冲突；`Ready` 释放后为 false。
- `FakeRgssProbeClient`：真实 `NamedPipeClientStream` 客户端；校验请求 HMAC/时间窗 ±30s/nonce 重放/seq 严格递增/操作与命令白名单；内存模拟 7 个命令（gold+10000、toggle god/wall/noEncounter、speed_set 2/4、restore_all 保留 gold、state_read 状态 JSON）；响应 HMAC 签名；故障注入 `TamperMac`/`TamperNonceResign`/`TamperSeqResign`/`DelayResponse`/`ReturnUnknownOnce`（仅作用于 command；state_read 的 unknown 不注入）。测试替身，不代表真实 FPC 探针已实现请求循环/主线程 Eval/状态文件。

## 3. 测试结果

### 3.1 覆盖要点

- 模型：命令白名单/非法 args/未知字段/坏 JSON；capabilities 往返、额外 op/未知字段/重复键/超限拒绝；state 往返（含中文 mapName）、缺字段、modified 不一致/与标志不一致、speed 越界；StateDigest 与 `RgssAudit.StateDigest` 一致；响应绑定（错 nonce/seq 重签后仍拒、错 MAC 拒）。
- 真实管道（C# 宿主服务端 ↔ C# 假探针客户端）：连接超时（调用方 ct 取消 + 内置 150ms 超时）；capabilities-before-ping 拒绝；ping→capabilities；初始 state_read（gold0/god false/wall false/noEncounter false/speed1/modified0/mapName "D 标题"/cheatModule true）；gold+10000→toggle_god→speed2→speed4→toggle_wall→toggle_no_encounter→全开 modified=4→restore_all（god/wall/noEncounter false、speed1、modified0、gold 保留10000）；非法 speed 1 在发送前拒绝（不增 seq、不触达探针、不 Faulted）；seq/响应计数精确 14。
- 负向：TamperMac / TamperNonceResign / TamperSeqResign（后两者重签使 MAC 有效）→宿主拒（InvalidDataException）、Faulted、Ready=false、后续命令拒绝、探针仅收到 1 次 command（无自动重试）。
- 超时：假探针延迟 1200ms、请求超时 300ms→TimeoutException、耗时约300ms、Faulted、后续命令拒绝、仅 1 次 command。
- 在途调用方取消（100ms ct 延迟响应）：OCE 透出、Faulted、Ready=false、后续命令拒绝、1 次 command。
- 在途传输 Dispose：channel 得到 OCE/ODE/IO 等、Faulted、Ready=false、后续命令拒绝。
- 签名 `unknown`：command 返回 `ok=false, code=unknown` 后 `Unknown=true` 但未 Faulted；后续变更命令被拒；`StateReadAsync` 成功返回未修改状态（god=false/gold0）并清除 Unknown；探针 command 计数 2（unknown + state_read），无隐藏重试。
- 宿主审计：注入 ListAuditSink，出现 `g1_attach/g1_ping/g1_capabilities/g1_action/g1_state` 与释放时 `g1_stop`；全部 transport=`g1-named-pipe`；`g1_state.StateDigest` 等于 `RgssG1StateDigest.Compute(state)`；序列化审计不含地图名 "D 标题"、`nonce/mac/payload` 字段；不记状态原文。

### 3.2 3 次独立运行

`r441/verification.json`：**`all_runs_ok=true`**；每次 `passed=77, failed=0, ALL_TESTS_PASSED`，exit0：

| 运行 | 通过/失败 | 耗时 |
|---|---|---|
| run1 | 77/0 | 3349ms |
| run2 | 77/0 | 2908ms |
| run3 | 77/0 | 2892ms |

审计 r441 含：`src/`（7 个项目源码副本）、`build.out.txt`、`run1/2/3.out.txt`、`verification.json`、`manifest-sha256.txt`（12 文件）。

### 3.3 独立只读审查与修复

子代理 `m3-proto-review` 只读审查（未改文件/未运行）指出：

- H-1：在途调用方取消/传输关闭只透出 OCE/ODE，未置 Faulted，通道可复用失步管道；**已修**（catch 纳入 OCE/ObjectDisposed，置 Faulted/Unknown，并补 2 项在途取消/传输 Dispose 测试）。
- H-2：M3.2 宿主审计与 StateDigest 缺失；**已在实验项目补齐**（`RgssG1Audit*` sink、channel 审计事件、`RgssG1StateDigest` 复用 `RgssAudit.StateDigest`，测试覆盖；产品 `RgssAudit`/Core 未改，正式落盘待 M4/提升时）。
- M-1：`Ready` 未含 Faulted/Disposed、Faulted 检查与取得 in-flight 非原子；**已修**（Ready 条件、取得信号量后二次检查、测试断言 Ready=false）。
- M-2：传输 `SendAsync` 公开可绕过通道路径、token 未使用/未校验一致；**已修**（SendAsync 改 internal、限制 op、校验 SessionId 一致；仍建议提升时进一步下沉）。
- M-3：channel Dispose 立即释放信号量会与在途 Release 冲突；**已修**（不释放 SemaphoreSlim，置 disposed+审计）。
- M-4：连接等待取消/失败未清理、无内置超时、Dispose 不观察 accept；**已修**（CleanupPipeAsync、内置 connectTimeoutMs 默认3s、accept task 保存/Dispose 观察；补内置超时测试）。
- M-5：未建模 unknown；**已修**（Unknown 状态、拒绝后续变更直到 state_read 成功、ReturnUnknownOnce 测试；错误码仍为字符串透传，`busy/timeout_not_started` 尚未专门分支）。
- L-1：capabilities 无大小上限/响应 payload 上限；**已修**（caps UTF-8 ≤2048B；通道响应 payload ≤2048B）。
- L-2：未强制 ping→capabilities 顺序；**已修**（CapabilitiesAsync 要求 _pingOk；测试）。
- L-4/L-5 部分：假探针 StartAsync 失败释放/重复启动保护/未知故障注入/Totals 写前递增；**已修部分**；坏帧/坏 JSON 断开保真度、nonce 修剪、时钟注入等待仍为已知限制。
- 未修/保留：M-7（Core `BridgeRequestAuth.ComputeMac` 密钥副本未清零，属继承且改 Core 需版本/H，本轮未改）；M-6 其余未覆盖项（坏帧 magic/length/截断/EOF/第二条连接、错误版本/sid 重签、fake probe 请求侧负例单测、独立 JSON 向量、并发边界）；L-3 状态整数字段上界/必需字段集需与 M3.3 探针输出最终对齐。**77 项 PASS 只证明 C# 模型+宿主对 C# 假探针自洽，不证明 FPC 探针/真实 RGSS/GTBoxCheats/主线程队列/G1Init v2/状态文件/产品默认路径。**

## 4. 明确边界

1. **实验项目**：`experimental/RgssG1M3` 不在 `GTBox.slnx`/产品 csproj，不参与产品构建/发布；无产品代码/资产/H 改动；产品内嵌探针仍 40,960B SHA `0550fe35…0909`。
2. **未实现 M3.3**：FPC 探针仍为 M2 一次性客户端握手（无请求循环、无请求验签/重放/seq/固定命令执行/主线程队列/状态文件/G1Init v2）；本轮假探针仅 C# 内存模拟，不加载 RGSS、不调用 RGSSEval、不启动游戏、不计入作弊 UI 验收。
3. **未接入产品审计**：实验 `ListAuditSink`/事件模型不等于产品 `RgssAudit` 扩展（transport 仍 `remote-thread-hmac-sha256`、schema=1）；提升时需按设计扩展并决定版本/H 与兼容。
4. **已知未修项**：见 §3.3（M-7 因改 Core 需版本决策未修；M-6 部分测试缺口；L-3 状态字段上界/必需字段与 M3.3 对齐；fake probe 负向校验未单测）。
5. 未推送/未 Release/未签名；Round337 非每 10 轮推送节点（上一节点 Round335 已推送 main `d61bb256…`，下一节点 Round345）。

## 5. 下一步

- **M3.3**：在实验 FPC 探针上实现 HO 请求循环（连接宿主 `BridgeOutboundPipeServer`/读请求→请求验签/时间窗/nonce/seq 单调/op 与命令白名单→主线程单槽队列执行固定 Ruby→签名响应）+ `G1Init v2` 状态文件路径 + 修正 G1Stop/Disable 失败语义；先用 `-dG1_STUB` 测试构建与 C# 真宿主对测，不加载 `RGSS*.dll`/不启动游戏。
- **M3.2 补测**：坏帧/截断/EOF/第二连接/错误版本/sid 重签、fake probe 请求侧负例、审计与未知结果边界；将 `TryVerifyForRequest`/审计/密钥清零提升到 `GTBox.Core` 时按规则构建/自测/版本/H。
- M3.4 真实 RGSS 隔离测试（需明确授权）→ M4 产品开关默认 OFF 灰度；继续保留 T2 Stage1 基线。
