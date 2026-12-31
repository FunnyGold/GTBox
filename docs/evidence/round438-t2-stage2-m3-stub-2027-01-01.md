# Round338 T2 Stage2 M3.3 实验：FPC stub 探针 Host-Outbound 请求循环 + C# 宿主真实管道联测

- 日期：2027-01-01
- 轮次：goal Round 338（文档续号 Round338；审计 r442）
- 性质：**T2 Stage2 M3.3 隔离 stub 实验（注入主线/协议预研）**；仅新增独立 FPC 变体与 C# 联测，不进入产品构建/默认路径；未修改主探针/产品代码/产品资产；H 仍 **1.89.14+ff210578…**；未启动游戏、未注入、未加载 `RGSS*.dll`、未调用 `RGSSEval`、未做作弊 UI 验收。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r442-t2-stage2-m3-stub`（manifest 22 文件，校验全部一致）
- 实验源码：`experimental/RgssEvalProbe/GTBoxRgssProbe32M3.lpr`（新变体）+ `experimental/RgssG1M3/FpcStubIntegrationTests.cs`（C# 联测）；测试宿主源码副本 `r442/src/g1_m3_probe_host.lpr`。

## 1. 实现

### 1.1 FPC M3 stub 探针（`GTBoxRgssProbe32M3.lpr`）

从 M2 加固版复制为独立变体（不改 `GTBoxRgssProbe32G1.lpr`）；保留旧 5 导出（AuthInit/RunAuth/Disable/Run/AgentProcess）与 G1Init/G1Stop，另新增 **`GTBoxRgssG1IsStub(): LongInt`（返回 1）**，共 **8 导出**。FPC 3.2.2 i386-Win32、`-Mdelphi -Twin32 -O2 -Xs -XX` 编译；实验 DLL **117,248B**，SHA-256 `95633bd71e4a6c0d868b8ca32153566a34cc13580cd5756f9c281ef40b5e0b3c`；源码 **55,618B**，SHA-256 `1b2afddbbbcd1053d21c475248e04ca24c65fab53854008d93edf997e97a3264`。产品主探针/资产未改（资产仍 40,960B SHA `0550fe35…0909`）。

- **G1Init 语义（HO）**：保留 576 字节 v1 配置（Magic `GTG1`、Version1、Wide pipe 名、16B sid、32B key、Flags0）；线程以 overlapped `CreateFileW(\\.\pipe\<name>)` 连接 **宿主创建的** `BridgeOutboundPipeServer`（重试 200×25ms、检查停止事件）；连接成功后置连接事件并进入**请求读取循环**；`G1Init` 等到连接事件即返回 0（表示已连接/已进入循环，**不表示已认证**，仍需宿主 ping/capabilities）；连接失败返回 -2104 并 join/清理；G1Active 下旧入口仍互斥（AuthInit=-2020、Run/RunAuth=-2013、AgentProcess Result2=100009）。
- **请求读取循环**：使用与 M2 相同的 overlapped 读/写事件 + 停止事件 + `CancelIoEx` 原语；新增 `G1ReadRequestFrame`（只接受 type=1、校验 magic/version/flags/reserved/len≤16368）；请求头等待 `G1_WAIT_INFINITE`（空闲时由停止事件唤醒），payload 读取 3s 超时；每次 I/O 前检查停止事件。
- **请求验证顺序**：严格外层 JSON（恰 8 字段 `v/sid/nonce/ts/seq/op/payload/mac`，任意顺序/拒绝未知/重复/缺字段/尾随数据）→ 版本=1、sid 与 G1SidHex 一致、请求 HMAC-SHA256（域+4B BE 长度字段+BE ts/seq；固定时间比较 64 hex）→ `ts` 在 `now±30000ms` → nonce 重放缓存（1024 槽、满额 `quota` 失败关闭、不覆盖）→ `seq > lastSeq` 严格递增 → op 仅 `ping/capabilities/command` → `command` 内层 JSON 恰 `name/args` 两字段且白名单/参数精确（speed_set 仅 2/4，其余 args 空）。请求未通过 MAC/sid/version/时间/nonce/seq/白名单检查时**不执行**、不占 nonce/seq（MAC/time 失败前）或按顺序拒绝；错误响应同样签名并回显请求 nonce/seq。
- **整型/nonce 严格化**：`G1ParseInt64At` 限制最多 18 位数字防溢出；`v` 先按 Int64 解析并检查 int32 范围再截断；请求 nonce 必须 32 hex；sid/op/mac/nonce 元数据长度设界；请求 payload ≤2048 字符；响应 JSON 长度超过 16368 时拒绝写入。
- **固定命令/内存 stub 状态**：7 命令与 M3 冻结一致（gold_add_10000、toggle_god、toggle_wall、toggle_no_encounter、speed_set 2/4、restore_all 保留 gold、state_read）；内存变量 gold/god/wall/noEncounter/speed 初始 0/false/1；`state_read` 返回 15 字段 state JSON（`modified`/`modifiedCount` 相等且=标志计算，speed 1..4，UTF-8 mapName 为 **`[STUB] D 标题`**，明确 stub 标记）；`cheatModule=true` 为 stub 模拟值（由 `GTBoxRgssG1IsStub=1`/`[STUB]` 标记与隔离测试边界约束，不用于产品）。
- **能力声明**：仍使用与 C# `RgssG1Profile` 严格兼容的 caps 子集（profile `rgss.vxace`、operations ping/capabilities/command、7 commands、audit=host、max_in_flight=1、not_supported 排除 capture/apply/shutdown/任意 eval/内存读写）；**注意这是协议兼容的 stub 声明，不代表真实 RGSS/GTBoxCheats 能力**；`STUB` 通过独立导出与 `[STUB]` mapName 明示，产品化前需独立 profile/能力标记（见 §4）。
- **生命周期加固（审查修复）**：
  - `Disable` 先检查 `G1Stop` 返回码；若停止失败（如 -2106）则**不清 key/缓冲、不置禁用成功、返回错误**，保留线程/控制块供重试；`G1Stop` 在 `not G1Active` 分支也等待/关闭任何残留线程句柄后返回 0；`G1JoinAndRelease` 仅在等待线程成功后关闭/清理。
  - 取消/超时后不再无界调用 `GetOverlappedResult(..., True)`：`CancelIoEx` 后以 500ms 有界等待 I/O 事件；若取消失败则保持线程与 OVERLAPPED 栈存活（不返回/不释放）直至完成事件，`G1Stop` 有界 join 返回 -2106，保持 G1Active 失败关闭（不产生悬空指针/不清正在使用的 key）。
  - `G1ThreadProc` 外层 try/except；所有退出路径关闭 Pipe/ReadEv/WriteEv。

### 1.2 C# 联测（`FpcStubIntegrationTests.cs` / `fpc-stub` 模式）

C# 宿主使用上一轮 `BridgeOutboundPipeServer` + `RgssG1CommandChannel`（CurrentUserOnly 单实例、宿主先发请求、超时/响应绑定/Faulted/Unknown/审计）；启动 x86 FPC 宿主进程 `g1_m3_probe_host.exe`（加载 M3 stub DLL、调用 G1Init、检查 AuthInit=-2020/STUB_MODE=1、等待 stop 文件、调用 G1Stop）。主机进程与探针通过真实命名管道对测；测试结束写 stop 文件，等待 FPC 宿主退出并检查 stdout/stderr/exit。

## 2. 测试结果

### 2.1 FPC 联测（3 次独立运行）

`r442/verification.json`：`all_run_sets_ok=true`。每次 **18 PASS / 0 FAIL**、`ALL_TESTS_PASSED`、exit0：

| 运行 | 通过/失败 | 耗时 |
|---|---|---|
| run1 | 18/0 | 2579ms |
| run2 | 18/0 | 2117ms |
| run3 | 18/0 | 2054ms |

覆盖的 18 项：ping ok；capabilities 子集接受；state_read 初始（gold0、god/wall/noEncounter false、speed1、modified0、mapId96、`[STUB] D 标题`、cheatModule true）；gold_add_10000 ok；7 命令后全开状态（gold10000、god/wall/noEncounter true、speed4、modified4）；restore_all 保留 gold；正常会话 seq 精确 12；raw 签名请求坏 MAC→unauthorized（响应签名且绑定）；未知命令→forbidden；speed_set 1→forbidden；内层 malformed payload→malformed_payload；过期 ts→expired；首个有效 nonce 接受→同 nonce 下一 seq→replay；有效递增 seq→接受→低 seq 新 nonce→replay；FPC 宿主干净退出/空 stderr；G1Init=0→STUB_MODE=1→AUTH_AFTER_G1=-2020→STOP_FILE_SEEN=True（首轮 waited_ms=235ms）→G1Stop=0→ALL_OK=True。所有错误响应都经 `RgssG1ResponseVerifier.TryVerifyForRequest` 验证 MAC 与 nonce/seq/sid/version 绑定。

FPC 宿主实际输出（run1）：

```
G1_INIT=0
STUB_MODE=1
AUTH_AFTER_G1=-2020
STOP_FILE_SEEN=True waited_ms=235
G1_STOP=0
ALL_OK=True
```

### 2.2 C# 回归（3 次独立运行）

同一实验项目默认 77 项 C# 模型/HO/假探针测试仍全部通过（3 次均 **77/0**、`ALL_TESTS_PASSED`、exit0；耗时 2893/2902/2890ms），确认新增 `fpc-stub` 模式/代码未破坏上一轮 C# 测试。

### 2.3 独立只读审查与修复

子代理 `m3-stub-review` 审查（未改/未运行）指出：
- **H-1**：`Disable` 忽略 `G1Stop` 失败仍清零/置禁用、G1Stop 未 active 分支可能不 join 残留线程；**已修**（检查停止返回码、失败保留状态并返回错误、not-active 也等待/关闭残留线程、G1JoinAndRelease 等待成功才清理）。
- **H-2**：取消后 `GetOverlappedResult(..., True)` 无界等待；**已修**（CancelIoEx 后 500ms 有界等待；失败保持线程/OVERLAPPED 存活，G1Stop 有界 -2106 失败关闭；不返回悬空栈/不清使用中 key）。
- **M-1**：重放缓存 64 环形覆盖、nonce/payload/响应大小边界不足；**已修部分**（缓存扩至 1024 且满额 quota 不覆盖；nonce 32hex 校验；payload/响应/元数据长度界）；**未实现 TTL 过期清理**（满 1024 后会话 quota；stub 限制，记录）。
- **M-2**：整型/版本严格性；**已修**（限 18 位防溢出、v 范围检查、nonce 32hex、元数据长度界）；**未改** UTF-8 深层校验/孤立代理项拒绝、未用响应验签函数 `G1VerifyResponse` 的固定时间比较（M3 线程不调用该函数）；记录为 stub 限制。
- **M-3**：stub 冒充真实能力；**已加** `GTBoxRgssG1IsStub=1` 导出、`STUB_MODE=1` 宿主输出、`[STUB] D 标题` mapName、isolated `experimental/RgssEvalProbe`/审计目录与证据边界；**未独立 profile/能力字段**（为复用 C# `RgssG1Profile` 严格解析保持协议兼容；产品化前需独立 stub profile/禁止用于真实按钮/审计成功），明确不作产品能力。
- **M-4**：联测负例/停止文件校验；**已补** STOP_FILE_SEEN 与 STUB_MODE 都必须为真才 ALL_OK/通过；新增过期 ts、非对称 raw 负例；仍缺 outer JSON 未知/重复字段、非法 UTF-8、超长/截断/坏帧/EOF/第二连接、停止失败 -2106 注入、半帧停止、Disable-in-Active（M3 stub）等测试；记录为剩余。
- **M-5**：旧 Eval 与 G1 全局互斥未实现；本轮 stub G1 不调用 RGSSEval，真实主线程队列/Eval 锁仍属 M3.4 前必须实现项；已记录。
- 审查确认正常协议路径、HMAC 规范串、校验顺序、命令语义、C# 兼容、真实跨语言管道（非 mock）、未加载 RGSS/未调用 RGSSEval 的静态路径成立。

## 3. 审计文件

`r442`：`src/`（M3 探针源码、C# 实验项目源码副本、FPC 宿主源码）、`GTBoxRgssProbe32M3.dll`、`g1_m3_probe_host.exe`、`fpc-probe-build.out.txt`、`fpc-host-build.out.txt`、`fpc-stub-run1/2/3.out.txt`、`csharp-run1/2/3.out.txt`、`verification.json`、`manifest-sha256.txt`（22 文件）。

## 4. 明确未完成/边界

1. **仅 stub**：内存状态模拟，未加载/不调用 RGSS、GTBoxCheats、RGSSEval；`G1Init` 仍是 v1 576B 配置，无 S1 状态文件路径/G1Init v2；无真实主线程 `WM_APP+78` 单槽队列/超时 `busy|unknown` 语义；无真实 RGSS 状态；未做 M3.4 真机。
2. **仍不够产品化**：stub 的 capabilities 使用协议兼容 `rgss.vxace` profile（仅靠 `GTBoxRgssG1IsStub=1`/`[STUB]` mapName/独立 DLL 与测试边界标识）；未接入产品 `RgssAudit`/Core；未做真实按钮/作弊 UI 验收；M2/M3 均不是 GTBox UI→注入桥→真实状态读回的验收。
3. **未覆盖/保留**：nonce TTL 过期清理（1024 满额 quota）、UTF-8 严格校验/代理项拒绝、响应固定时间比较（未用函数）、停止失败 -2106 注入、半帧/部分写停止、坏帧/截断/EOF/第二连接/错误 sid 或版本重签、Disable-in-Active（M3 stub）、并发 Init/Stop/Disable、旧 Eval 全局锁（stub 不调用 Eval）；产品 Core `BridgeRequestAuth.ComputeMac` 密钥副本清零仍未改（继承项）。
4. 无产品代码/资产/H 改动：产品资产 40,960B SHA `0550fe35…0909`，H 1.89.14；未 push/未 Release/未签名；Round338 非每 10 轮推送节点（上一节点 Round335 已推送 main `d61bb256…`，下一节点 Round345）。

## 5. 下一步

- M3.3 stub 收尾：补坏帧/EOF/停止失败注入/Disable-in-Active 等生命周期负例；再实现真实 RGSS 路径（固定 Ruby、S1 状态文件/G1Init v2、主线程单槽队列+全局 Eval 锁；`WM_APP+78`），先在隔离游戏副本做 M3.4（需明确授权），最后 M4 产品开关默认 OFF 灰度。
- 提升到 `GTBox.Core` 时统一 `TryVerifyForRequest`/审计/密钥副本清零并做产品构建/自测/版本决策；继续保持 T2 Stage1 基线。
