# Round335 T2 Stage2 M2 第二阶段：G1 实验探针 `G1Init/Stop`、后台管道线程、状态机与握手（x86 隔离验证）

- 日期：2027-01-01
- 轮次：goal Round 335（文档续号 Round335；审计 r437）
- 性质：**T2 Stage2 M2 第二阶段实验实现（注入主线/协议预研）**；无产品代码或产品资产改动，H 仍为 **1.89.14+ff210578…**；未启动游戏、未注入、未操作 GTBox UI、未加载 RGSS*.dll、未做作弊 UI 验收（不计入用户重定的注入作弊 UI 验收）。
- 新增实验探针变体：[GTBoxRgssProbe32G1.lpr](<G:/AI/DeepSeek/GTBox/experimental/RgssEvalProbe/GTBoxRgssProbe32G1.lpr>)
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r437-t2-stage2-m2-probe-g1`（manifest 33 文件，校验全部一致）

## 1. 本轮目标与设计澄清

M1（r434）验证了 C# 生产实现与 FPC 固定向量的规范串/GTB1 帧一致；M2 第一阶段（r436）验证了 FPC i386 独立客户端 ↔ C# 生产 `BridgePipeServer`/默认 `BridgeSessionGate` 的真实命名管道 6 步握手。本轮 M2 第二阶段把管道客户端与 G1 生命周期**放入实验探针 DLL**：

- 新增导出 `GTBoxRgssG1Init(CfgPtr)`、`GTBoxRgssG1Stop()`；
- 新增后台管道工作线程，连接宿主 `BridgePipeServer` 并完成 `ping → capabilities → shutdown` 握手（响应 HMAC 验签、sid/nonce/seq 绑定）；
- 实现模式互斥：`G1Active` 下旧 `AuthInit/RunAuth/Run/AgentProcess` 显式拒绝；`G1Stop` 有界停止线程并清 key/sid/pipe；`Disable` 最终禁用；
- **不执行 command/state_read，不调用 RGSSEval，不接入产品默认路径**。

**重要设计澄清（优先于设计文档 §2.1/§2.2 的旧表述）**：

1. **管道角色**：现有生产 `BridgePipeServer` 是“宿主监听、接收请求、验 Gate、回签名响应”的服务端；探针本轮作为 `CreateFileW` 客户端主动连接并发送 ping/capabilities/shutdown。因此本轮探针**不会接收宿主下发的请求**。
2. **shutdown 是终止语义**：`BridgeSessionGate` 处理 shutdown 后拒绝后续所有有效请求；本轮 M2 握手以 shutdown 作为最后一步，只适合作为一次性握手验证，**不是可继续下发命令的长生命周期通道**。M3 若要宿主向探针下发 command/state_read，必须另行设计方向（例如探针为命名管道服务端、宿主为请求方；或独立命令传输），不能把本轮客户端握手直接当作 M3 命令通道。
3. **导出数**：现有 5 个 + 新增 2 个 = **7 个导出**（设计稿 M2 行的“6 个导出”系计数笔误）。产品主探针 `GTBoxRgssProbe32.lpr` 与内嵌资产保持旧 5 导出版本；只有实验变体 7 导出。
4. **状态机**：本轮按设计 `RemoteHmac ↔ G1Active → Disabled` 实现显式转换：
   - `G1Init` 成功进入 `G1Active`；失败且线程已完全退出则清理回 idle（可重试/可 `AuthInit`）；
   - `G1Active` 下 `AuthInit` 返回 `-2020`，`RunAuth/Run` 返回 `-2013`，`AgentProcess` 写入 `Result2=100009`（返回 0）；
   - `G1Stop` 显式停止线程后回 idle（可再 `AuthInit`，已实测）；`Disable` 进入最终禁用态（此后 `G1Init` 返回 `-2019`）。
   - 不提供断线自动回退旧入口；G1 握手失败/停止均由宿主显式调用与观测。

## 2. 实现

### 2.1 实验变体与产品边界

- 为不破坏 1.89.14 T2 Stage1 基线，本轮**没有修改**主探针 [GTBoxRgssProbe32.lpr](<G:/AI/DeepSeek/GTBox/experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr>)，也没有替换产品内嵌资产 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`（仍 40,960B，SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`）。
- 新增实验变体 `GTBoxRgssProbe32G1.lpr`：复制主探针 5 导出实现，新增 G1 代码与 2 个导出；编译产物仅放审计目录 `r437/GTBoxRgssProbe32G1.dll`，不进入产品 dist/H。
- 编译：FPC 3.2.2 i386-Win32，`-Mdelphi -Twin32 -O2 -Xs -XX`；在 `%TEMP%` 的 FPC 副本中用 llvm-mingw `ar.exe` 替换本机报 Permission denied 的自带 GNU ar（原 FPC 安装未改，临时副本已清理）。DLL **111,104B**，SHA-256 `1a65c39aecdd5700d21d1316d5e748c33c7a4c610dfa04a58060fd29186c74a2`；PE machine **0x14C (I386)**；导出 **7** 个：`GTBoxRgssAuthInit/RunAuth/Disable/Run/AgentProcess/G1Init/G1Stop`。
- 探针源码 SHA-256 `294d5621fbf23d71717c2c5bb47d70a980764e2f6f2b4ee406058e46322fd715`。

### 2.2 `GTBoxRgssG1Init` 配置结构（单 Pointer 参数，576B）

```text
offset  size  field
0       4     Magic        = $31475447 ('GTG1' 小端)
4       4     Version      = 1
8       512   PipeName[256] WideChar；1..255 个可打印 ASCII（0x21..0x7E），不含前缀
520     4     PipeNameLen  1..255
524     16    Sid          G1 会话 16 字节 raw（探针转 32 位小写 hex）
540     32    Key          G1 token 32 字节
572     4     Flags        = 0
```

- 单参数 `Pointer`，兼容远程线程调用；探针在 `G1Init` 内立即拷贝配置到自己的全局缓冲，不保存调用方指针。
- 校验 Magic/Version/Flags、PipeNameLen、PipeName 字符集；无效返回 `-2100`，不启动线程。
- 注意：host 必须在远程线程返回后清零/释放自己准备的配置临时内存；探针拷贝后的 `G1Key` 在 `G1Stop`/`Disable` 时清零。

### 2.3 后台管道线程与生命周期

- `G1Init`：状态检查（`AuthDisabled → -2019`、`G1Active → -2101`、`AuthReady → -2102`）→ 拷贝配置 → 构造 `\\.\pipe\<PipeName>` → `CreateEvent`（停止/握手完成）→ `IsMultiThread := True` → `CreateThread(@G1ThreadProc)` → 等待握手完成事件（上限 **15000ms**）。
- 线程：以 `CreateFileW` 连接管道（最多 200 次×25ms，连接循环检查停止事件）；随机 16B nonce（`CryptGenRandom`）；当前 Unix ms（`GetSystemTimeAsFileTime`）；依次发送：
  1. `ping`（seq1）→ 校验响应 HMAC/字段且 `ok=true, code=ok, payload=pong`；
  2. `capabilities`（seq2）→ 校验 `ok=true, code=ok` 且 payload 含 `"protocol":"gtbox.bridge.v1"` 与 `"operations":[`；
  3. `shutdown`（seq3）→ 校验 `ok=true, code=ok, payload=shutdown`。
- 响应解析/验签复用与 `g1_pipe_client.lpr` 相同的 G1 规范串/HMAC-SHA256/严格扁平 JSON 解码逻辑（仅空 payload 请求）；线程不写控制台、不 `Halt`、不调用 RGSSEval。
- 握手成功后 `G1Init` 返回 0，线程保持存活并等待停止事件；`G1Stop` 置停止事件、`WaitForSingleObject(thread, 3000)` 有界等待、关闭事件/线程句柄、清空 G1 key/sid/pipe 路径、`G1Active=False`，返回 0（未激活时幂等返回 0）。`Disable` 若 `G1Active` 先调用 `G1Stop`，再置 `AuthDisabled` 并清旧/新密钥材料。
- 失败路径：连接失败/协议失败时线程设置 `G1ThreadResult` 并唤醒握手事件后退出；`G1Init` 等待线程退出、清理状态并返回对应负码（连接失败 `-2104`、协议/验签失败 `-2105`）。若线程未能在有界时间内退出，返回 `-2106` 并保留控制块（本轮未在自动测试中触发该路径；产品化前需补 overlapped I/O/CancelIoEx）。

### 2.4 错误码/状态转换

| 返回码 | 含义 |
|---|---|
| `0` | 成功（G1Init 握手通过 / G1Stop 已停 / Disable 完成） |
| `-2100` | G1 配置非法（nil、Magic/Version/Flags、PipeNameLen/字符集错误） |
| `-2101` | G1 已激活时重复 G1Init |
| `-2102` | 旧 `AuthReady` 已建立，模式冲突，拒绝 G1Init |
| `-2103` | 事件/线程创建失败 |
| `-2104` | 管道连接失败/超时（本轮未连接路径实测约 5.5s） |
| `-2105` | 握手响应无效/验签失败 |
| `-2106` | G1Stop/G1Init 等待线程退出超时 |
| `-2020` | G1Active 下调用 AuthInit |
| `-2013` | AuthDisabled/AuthReady/G1Active 下调用旧 Run/RunAuth（AgentProcess 为 `Result2=100009`） |
| `-2019` | AuthDisabled 下调用 AuthInit/RunAuth/G1Init 等 |

## 3. 隔离测试

### 3.1 测试架构

- **x86 测试宿主** `r437/g1_probe_selftest.lpr`（FPC 3.2.2 i386，97,280B exe，SHA-256 `17dde810c403502b323fcb7d0bfbd5a74edd8308c243725339e680fcd2236752`）：`LoadLibraryA` 加载实验探针 DLL，`GetProcAddress` 解析全部 7 个导出并调用；模式：
  - `old <dll>`：不建管道，验证旧 5 导出/禁用/认证基线、G1 配置非法/空闲 Stop/重复模式；
  - `noconnect <dll> <missingPipe>`：验证管道不存在时 G1Init 限时失败、线程清理、可恢复 AuthInit；
  - `g1 <dll> <pipe> <sidHex> <keyHex>`：构造 576B 配置调用 G1Init，等待探针线程握手，再验证 G1Active 入口互斥、Stop 幂等、AuthInit 回退、Disable 最终拒绝。
- **C# 测试服务端** `r437/cs/G1ProbeHarness.csproj`（net10.0，引用 `GTBox.Core`）：启动生产 `BridgePipeServer(token, gate)`（默认 `BridgeSessionGate` + 审计 sink，30s/4096）；每轮 `BridgeSessionToken.Create()` 随机新会话；依次启动 old / noconnect 进程，再用 `g1 <pipe> <sid> <keyHex>` 启动 x86 宿主（临时测试 key 仅经进程参数传递，不写入 summary/证据）。最后读取 `gate.ShutdownRequested` 与 Gate 审计并 `DisposeAsync`。
- 测试全程未加载任何 `RGSS300/301/302.dll`，未调用 `RGSSEval`/`GTBoxRgssRunAuth` 成功路径，未启动游戏/未注入。

### 3.2 结果：3 次独立运行全部通过

`r437/verification.json`：`all_runs_ok=true`；每次运行 `gate_audit_exact=true`、`shutdown_requested=true`、旧/noconnect/G1 三模式退出码均为 0、stderr 为空、各子测试 `ALL_OK=True`（每轮 19/19 校验 = 18 项 summary 检查 + Gate 审计序列精确匹配）。

| 运行 | session_id | 结果 | Gate 审计（Operation/Ok/Code/Sequence） |
|---|---|---|---|
| run1（顶层 summary） | `a2beb47406bab1b453da75c688153394` | 19/19，`all_ok=true` | ping/true/ok/1 → capabilities/true/ok/2 → shutdown/true/ok/3 |
| run2（`run2/`） | `4f6c92294f2ea97043bc29836c7a408c` | 19/19，`all_ok=true` | 同上 |
| run3（`run3/`） | `2a4a07f14cecabd2b82526f4e8a3e702` | 19/19，`all_ok=true` | 同上 |

**old 模式（run1，实际输出）**：

```
EXPORTS_PRESENT=7
MODE=old
CHECK_OK g1_init_nil=-2100
CHECK_OK g1_init_bad_magic=-2100
CHECK_OK g1_stop_idle=0
CHECK_OK auth_init=0
CHECK_OK auth_init_again=-2010
CHECK_OK g1_init_while_auth_ready=-2102
CHECK_OK legacy_run_after_auth=-2013
CHECK_OK runauth_bad_mac=-2012
CHECK_OK agent_blocked_ret=0
CHECK_OK agent_blocked_result2=100009
CHECK_OK disable=0
CHECK_OK auth_init_after_disable=-2019
CHECK_OK legacy_run_after_disable=-2013
CHECK_OK runauth_after_disable=-2019
CHECK_OK agent_after_disable_ret=0
CHECK_OK agent_after_disable_result2=100009
CHECK_OK g1_init_after_disable=-2019
ALL_OK=True
```

**noconnect 模式（run1，实际输出）**：

```
EXPORTS_PRESENT=7
MODE=noconnect
CHECK_OK g1_init_noconnect=-2104
CHECK_OK g1_stop_after_noconnect=0
CHECK_OK auth_init_after_noconnect_fail=0
CHECK_OK disable_after_noconnect_test=0
ALL_OK=True
```

（独立实测失败路径耗时 5,472ms：200×25ms 连接重试；G1Init 在握手事件失败后等待线程退出并清理，随后 G1Stop 幂等返回 0、AuthInit 可重新建立。）

**g1 模式（run1，实际输出）**：

```
EXPORTS_PRESENT=7
MODE=g1
CHECK_OK g1_init=0
CHECK_OK g1_init_again=-2101
CHECK_OK auth_init_while_g1_active=-2020
CHECK_OK legacy_run_while_g1_active=-2013
CHECK_OK runauth_while_g1_active=-2013
CHECK_OK agent_while_g1_active_ret=0
CHECK_OK agent_while_g1_active_result2=100009
CHECK_OK g1_stop=0
CHECK_OK g1_stop_again=0
CHECK_OK auth_init_after_g1_stop=0
CHECK_OK disable_after_g1_stop=0
CHECK_OK g1_init_after_disable=-2019
ALL_OK=True
```

**run1 Gate 审计**：3 条记录，Operation/Ok/Code/Sequence 精确为 `ping/true/ok/1`、`capabilities/true/ok/2`、`shutdown/true/ok/3`；时间戳 `1798744691332, 1798744691347, 1798744691351`（ms）；`shutdown_requested=true`。**这证明探针后台线程完成的是 G1 客户端一次性握手（含响应 HMAC 验证），不证明探针支持 command 或能接收宿主请求。**

### 3.3 审计文件

- `r437/GTBoxRgssProbe32G1.dll` / `GTBoxRgssProbe32G1.lpr`（探针源码副本）、`g1_probe_selftest.exe/.lpr`、`cs/G1ProbeHarness.csproj` + `cs/Program.cs`
- `r437/summary.json`（run1）+ `run2/`、`run3/` 各三份输出与 summary；`verification.json`；`fpc-probe-build.out.txt`、`fpc-selftest-build.out.txt`、`harness.out.txt`
- `r437/manifest-sha256.txt` 33 个文件

## 4. 明确未完成/边界

1. **产品未接线**：`RgssInjectionClient` 未解析/调用 `GTBoxRgssG1Init/Stop`；产品主探针/资产仍 5 导出旧版；产品默认行为、H 1.89.14、T2 Stage1 基线完全不变。`SelfTest.RgssProbe` 仍断言 5 导出，M4 产品化时需更新为 7 并替换资产。
2. **不是 M3 命令通道**：本轮 M2 以 `shutdown` 结束，Gate 此后拒绝新请求；不能用于继续发送 command/state_read。M3 必须先设计宿主→探针请求方向（或探针服务端 + 宿主 `BridgePipeClient`），再实现固定 action 白名单、主线程 RGSSEval 与状态读回。
3. **阻塞 I/O/停止鲁棒性**：管道读写使用阻塞 `ReadFile/WriteFile`，连接循环有停止检查；正常握手后线程等待停止事件，`G1Stop` 能立即停止。**未实现 overlapped I/O/CancelIoEx**；若线程卡在阻塞读/写，`G1Stop/G1Init` 可能超时（`-2106`）且保留控制块，本轮自动化未触发该路径。线程内未加全局 try/except 包装；未做模糊帧/坏 UTF-8/超长/截断/断线重连测试。
4. **未单独断言 `Disable` 在 G1Active 中的路径**：`Disable` 内部调用 `G1Stop`，测试断言了 `G1Stop→AuthInit→Disable` 与 `G1Init` 失败后的清理；未单独跑“握手成功后直接 Disable”分支。
5. **未测**：坏 MAC/重放/过期等请求拒绝（这些发生在 Gate 端而非探针客户端，M2 第一阶段已覆盖 Gate 行为）；命令/状态读取；游戏主线程 `SendMessageTimeout` 并发；旧 `RunAuth` 在途 Eval 与 G1Init 切换；多线程并发调用 G1Init/Stop；DLL 卸载（保持软禁用、不 FreeLibrary 的产品边界）。
6. **时间预算**：`G1Init` 等待握手上限 15s、停止 join 上限 3s；若未来接入产品 `RgssInjectionClient`（Eval 8s/Disable 2s），需重新对齐超时并加 overlapped 取消。当前仅隔离测试宿主调用。
7. 未推送/未 Release/未签名（本轮为 Round335 推送节点；推送执行与远端 SHA 记录见本轮推送记录提交/最终报告）；APPDATA 未碰、无残留；未启动/未注入/未做作弊 UI 验收。

## 5. 下一步

- **按每 10 轮节奏执行 Round335 推送节点**：G/E clean、E ff 同步、远端 main 核对后，从 E 推送 `origin main`（不擅自 Release/签名），记录远端 SHA 与范围。
- **M2 收尾/M3 设计**：先明确宿主→探针请求方向与长生命周期会话（不用 terminate 语义的 shutdown 作为命令通道）；再实现固定 action 白名单、主线程 `RGSSEval` 队列有界互斥、`state_read` 与失败关闭；随后才进入 M4 产品开关/真机灰度。
- 可加固：overlapped I/O + 停止事件、线程异常边界、`Disable` active 测试、坏帧/断线测试、M4 前更新产品探针/SelfTest 7 导出并跑产品全量自测与 H 安装。
