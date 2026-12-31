# Round336 T2 Stage2 M2 加固：overlapped 管道 I/O、停止/超时、Disable-in-Active 与边界测试（x86 隔离）

- 日期：2027-01-01
- 轮次：goal Round 336（文档续号 Round336；审计 r439）
- 性质：**T2 Stage2 M2 第二阶段实验加固（注入主线/协议预研）**；无产品代码/产品资产改动，H 仍 **1.89.14+ff210578…**；未启动游戏、未注入、未操作 GTBox UI、未加载 RGSS*.dll、未做作弊 UI 验收。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r439-t2-stage2-m2-hardening`（manifest 45 文件，校验全部一致）
- 修改的实验源码：[GTBoxRgssProbe32G1.lpr](<G:/AI/DeepSeek/GTBox/experimental/RgssEvalProbe/GTBoxRgssProbe32G1.lpr>)

## 1. 本轮加固内容

针对 Round335 M2 第二阶段已知的阻塞 I/O/停止/超时边界，对实验探针变体做以下修改（不改主探针 `GTBoxRgssProbe32.lpr` 与产品内嵌资产）：

1. **overlapped 管道 I/O**：`CreateFileW` 增加 `FILE_FLAG_OVERLAPPED`（`$40000000`）；线程内创建独立的读/写事件（`CreateEventA`），`ReadFile`/`WriteFile` 均提交 `OVERLAPPED`；等待使用 `WaitForMultipleObjects([IoEvent, G1StopEvent], FALSE, 3000ms)`。
   - 读到/写到数据：`GetOverlappedResult(..., FALSE)` 取传输字节；
   - **超时**（`G1_IO_TIMEOUT_MS=3000`）或**停止事件**：`CancelIoEx(pipe, @ov)` + `GetOverlappedResult(..., TRUE)` 回收在途 I/O，返回失败；
   - 每次 I/O 前先检查 `G1StopEvent`，避免停止后继续提交。
2. **收紧等待预算**：`G1_INIT_WAIT_MS=7000`（原 15000，等待握手事件）、`G1_STOP_WAIT_MS=1500`（原 3000，线程 join）；连接重试仍 200×25ms（约 5s，循环检查停止事件）。
3. **线程异常边界**：`G1ThreadProc` 协议/连接/握手主体包入 `try/except`，异常时设 `G1ThreadResult=G1_ERR_PROTOCOL(-2105)`、`Ok=False` 并唤醒握手事件；所有退出路径（失败/成功+停止）关闭 Pipe、ReadEv、WriteEv 句柄。
4. **线程退出与清理**：握手成功后线程仍等待停止事件；`G1Stop`/`Disable` 置停止事件后 `WaitForSingleObject(thread,1500)`，成功即关闭线程/事件句柄并清 `G1Key/G1SidHex/pipe path`；若 join 超时返回 `-2106` 并保留控制块（避免线程仍访问已释放内存）。
5. **Disable-in-Active**：`GTBoxRgssDisable` 在 `G1Active` 时先调用 `GTBoxRgssG1Stop`，再置 `AuthDisabled` 并清旧/新密钥；本轮新增独立测试进程验证。

## 2. 产物与哈希

| 项 | 值 |
|---|---|
| 实验 DLL | `r439/GTBoxRgssProbe32G1.dll` **112,128B**；SHA-256 `7a8b2eb0d381e8315c3a9fb624c8e2a32d6eac7e23563efc31f204afbad37752` |
| 实验源码 | `experimental/RgssEvalProbe/GTBoxRgssProbe32G1.lpr` SHA-256 `4dfe3b6c2d36158e08e2cd3cf7bedb2ce9523c733058723bb4a735ee11cc81a1` |
| x86 测试宿主 | `r439/g1_probe_selftest.exe` **99,840B**；SHA-256 `45e9802362125fbeb91bd0fe0c0352465c39bc87697a8c672301797692b7ee9a` |
| 产品内嵌探针资产 | 未改：`src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll` 40,960B SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909` |

编译：FPC 3.2.2 i386-Win32，`-Mdelphi -Twin32 -O2 -Xs -XX`；TEMP 中 FPC 副本用 llvm-mingw `ar.exe`（原 FPC 安装未改，临时副本已清理）；3 个 managed-result 警告 + 1 个未使用局部变量 note。

## 3. 测试设计与结果

### 3.1 测试矩阵

x86 FPC 宿主 `g1_probe_selftest.exe` 加载实验 DLL（`LoadLibraryA` + `GetProcAddress` 7 导出）；C# `G1ProbeHarness`（net10.0，引用 `GTBox.Core`）每轮依次执行：

1. **old**：不建管道；旧 5 导出回归（17 项 `CHECK_OK` + `EXPORTS_PRESENT=7` + `ALL_OK=True`）：配置非法/空闲 Stop、`AuthInit=0/-2010`、`G1Init while AuthReady=-2102`、`RunAuth bad MAC=-2012`、`Disable` 后各入口 `-2019/-2013`、`AgentProcess Result2=100009`、`G1Init after disable=-2019` 等。
2. **noconnect**：不存在的管道名；`G1Init=-2104`（连接重试后清理），`G1Stop=0`、`AuthInit=0`、`Disable=0`。
3. **timeout**：C# 创建一个随机命名的 `NamedPipeServerStream`（x64），接受连接但**不读不写不响应** 10s；探针 `G1Init` 应在 overlapped 读等待约 3s 后超时，返回 `-2105`，线程清理并恢复 `AuthInit`。
4. **g1**：C# 启动生产 `BridgePipeServer` + 默认 `BridgeSessionGate`（随机会话/管道），探针线程完成 ping→capabilities→shutdown；随后验证互斥、`G1Stop`/再次 `G1Stop`、`G1Stop` 后 `AuthInit=0`、`Disable=0`、`Disable` 后 `G1Init=-2019`。
5. **g1disable**：C# 启动**第二个**生产会话/管道；探针 `G1Init=0` 后**直接调用 `GTBoxRgssDisable`**（不先 G1Stop）：期望 `Disable=0`；`G1Stop` 随后幂等返回 0；`AuthInit=-2019`、`Run=-2013`、`RunAuth=-2019`、`AgentProcess Result2=100009`、`G1Init=-2019`。

### 3.2 三轮结果（3 次独立会话/管道）

`r439/verification.json`：**`all_runs_ok=true`**。每轮 `summary.json` 的 **30 项 checks 全部为 true**，另有 `g1_audit_exact` 与 `g1disable_audit_exact` 两项均为 true（共 32 项验证）；old/noconnect/timeout/g1/g1disable 退出码均 0、stderr 为空、各自 `ALL_OK=True`。

| 运行 | timeout 耗时 | g1 耗时 | g1disable 耗时 | g1 session_id | g1disable session_id | 结果 |
|---|---:|---:|---:|---|---|---|
| run1（顶层） | 3052ms | 171ms | 54ms | `798d939fbf64f1910d687031efbfd2b7` | `7e0f1dc013fb7f51a4a4430eb8237e0b` | all_ok=true，32/32 |
| run2 | 3055ms | 207ms | 56ms | `f83140760741276a9ebeeb538e78cf37` | `7a8ee4ed96f9b5fa2523760403214e3a` | all_ok=true，32/32 |
| run3 | 3054ms | 174ms | 54ms | `a83c18495118bb4804ec2c99e5a9364b` | `af62a2578b4c4b0e545d79feb1b41051` | all_ok=true，32/32 |

- **timeout 路径**：3 次测试耗时 3052/3055/3054ms，稳定落在 `G1_IO_TIMEOUT_MS=3000` 附近，证明 overlapped 读等待/`CancelIoEx`/清理生效；输出为：
  ```
  CHECK_OK g1_init_timeout=-2105
  CHECK_OK g1_stop_after_timeout=0
  CHECK_OK auth_init_after_timeout_fail=0
  CHECK_OK disable_after_timeout_test=0
  ALL_OK=True
  ```
- **g1disable-in-Active 输出**：
  ```
  CHECK_OK g1_init=0
  CHECK_OK disable_while_g1_active=0
  CHECK_OK g1_stop_after_disable=0
  CHECK_OK auth_init_after_disable_active=-2019
  CHECK_OK run_after_disable_active=-2013
  CHECK_OK runauth_after_disable_active=-2019
  CHECK_OK agent_after_disable_active_ret=0
  CHECK_OK agent_after_disable_active_result2=100009
  CHECK_OK g1_init_after_disable_active=-2019
  ALL_OK=True
  ```
- **Gate 审计**：每轮的 g1 会话与 g1disable 会话各 3 条，Operation/Ok/Code/Sequence 均精确为 `ping/true/ok/1`、`capabilities/true/ok/2`、`shutdown/true/ok/3`；两次 `shutdown_requested` 均为 true。g1/g1disable 在 Gate 侧仍是一次性客户端握手，非命令通道。
- **旧路径/不存在管道**：old 与 noconnect 输出与 Round335 的 17 项/4 项断言一致并通过（noconnect 失败清理后可 `AuthInit=0`）。

### 3.3 审计文件

`r439` 包含：`GTBoxRgssProbe32G1.dll/.lpr`、`g1_probe_selftest.exe/.lpr`、`cs/G1ProbeHarness.csproj` + `cs/Program.cs`、`summary.json` + `run2/` + `run3/`（各含 old/noconnect/timeout/g1/g1disable 输出、err 与 summary）、`verification.json`、FPC/harness 构建与运行日志、`manifest-sha256.txt`（45 文件）。

## 4. 明确未完成/边界

1. **仍为实验变体**：产品主探针/资产/`RgssInjectionClient` 均未改；H 仍 1.89.14；未接默认路径；产品 SelfTest 仍断言 5 导出。
2. **一次性客户端握手语义不变**：M3 的宿主→探针请求方向/长生命周期会话仍待设计；本轮的 G1 会话以 shutdown 终止，不是 command 通道。
3. **未覆盖的 I/O/协议边界**：本轮只新增“服务端接受连接但不响应”的读超时路径（约 3s）；未测写阻塞/写超时、半帧/超长帧/坏 JSON/坏 MAC 响应、断线重连、`G1Init` 与 `G1Stop` 并发、握手期间 `Disable` 竞争等。线程异常包装、停止事件检查、句柄关闭已实现，但未做压力/fuzz。
4. **未测 G1Init 失败且线程未退出（-2106）路径**：正常失败路径（连接失败/读超时）线程已退出并清理；join 超时保留控制块逻辑未在自动测试中触发。
5. **未调用 RGSSEval/未加载 RGSS*.dll/未启动游戏/未注入/未做作弊 UI 验收**；APPDATA 未碰、无残留。
6. 未推送/未 Release/未签名；Round336 不是每 10 轮推送节点（上次 Round335 已推送，下一节点 Round345）。

## 5. 下一步

- 合成 M3 设计评审结果，落到 `docs/计划-T2-Stage2-M3-宿主到探针命令通道设计-2027-01-01.md`（若本轮评审产出）；确定宿主→探针请求方向/会话生命周期/固定命令白名单/主线程队列/state_read/失败关闭。
- 继续加固：写超时/半帧/坏帧/断线测试、并发 Init/Stop/Disable 竞态；M3 首批实现先用隔离 stub 验证协议与状态机，再接真实 RGSS。
- 保持 H 1.89.14 与 T2 Stage1 基线不动，直到 M4 产品开关灰度。
