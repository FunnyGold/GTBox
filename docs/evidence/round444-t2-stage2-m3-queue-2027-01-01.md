# Round344 T2 Stage2 M3.5：主线程单槽队列 `WM_APP+78`、`timeout_not_started`/`unknown` 与 C# 分类（实验夹具，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round344（goal round 343 自动轮；审计 **r455**）
- 性质：**T2 Stage2 M3.5 主线程队列核心（注入主线/协议预研）**；操作入口是实验夹具/宿主（`FpcQueueIntegrationTests`、假 RGSS、`RealGameHarness`），**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r455-t2-stage2-m3-queue`（manifest **47** 文件，全部一致；`src/` 16、`fixtures/` 4）

## 1. 探针队列实现

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → 源码 **78,729B** SHA-256 `7064eba7c8e0f761d8cb8fbbf0881cb95a6c5b765a449c73aa214aaa15cb1465`；DLL **242,688B** SHA-256 `1b4b28e26eaab4b585fd2d06dcd42de1cb33e65b7eb74b8825c9cc5382451a2e`；仍 9 导出；主探针/产品资产仍 **40,960B** SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`。

- 新增 `WM_GTBOX_EVAL_QUEUE = $8000+78`、`G1_Q_NOT_STARTED_MS=1000`、`G1_Q_EVAL_MS=5000`、`PostMessageA`/`GetTickCount64` 导入。
- 新增短持有 `G1QueueCs` + 槽位状态 `qIdle/qPending/qRunning/qDone`、代号 `G1QGen`、`G1QPostTick`/`G1QStartTick`、`G1QScript`/`G1QRunBuf`（32768+）、`G1QLen`、`G1QResult`、`G1QEvent`、`G1QHwnd`、`G1QOldProc`、`G1QSubclassInstalled`。
- `G1QueueSubclassProc`：只处理 `WM_APP+78`；`lParam<>0` 拒绝；持 `G1QueueCs` 校验 `qPending && wParam=G1QGen` 且距 `qPostTick<1000ms`；过期则清槽/递增代号不执行；通过则置 `qRunning`、记开始时间、拷出脚本/`Fn` 快照，**释放锁后**调用真实 `RGSSEval`，完成后持锁写结果/`qDone`/`SetEvent`；其他消息快照 `G1QOldProc` 后转发。
- `G1QueueEval`：槽位 `qDone` 先清；非 `qIdle` 直接 `qoBusy`；安装/重检 `G1QueueSubclassProc`（新增 `TargetPid := GetCurrentProcessId()`）；写槽/`PostMessageA`；阶段 A 等 `[G1QEvent,G1StopEvent]` ≤1000ms，未取走则清槽/`qoTimeoutNotStarted`；已 `qRunning` 进入阶段 B 等 ≤5000ms，完成→`qoDone`，仍运行→`qoUnknown` 且保留槽位/结果/事件（不覆盖、不取消）。
- `G1ExecuteRealCommand` 两处执行改为 `G1QueueEval`：`qoDone` 按 `Rc` 映射 `ok`/`internal`（非 0 仍为已执行但失败）；`qoBusy`/`qoTimeoutNotStarted`/`qoUnknown` 分别返回同名 code，`state_read` 遇非 done 不读状态文件。
- `G1ThreadProc` 退出前 `G1QueueDrainBeforeExit`：`qPending` 取消/递增代号；`qRunning` 等待完成（不取消 Ruby）；`G1ResetState` 调 `G1QueueReset` 清槽并在当前窗口过程仍是本模块子类时恢复 `G1QOldProc`。`G1QEvent` 进程内复用，不随会话关闭。
- 旧 `WM_APP+77`/`EvalOnMainThreadRaw`/旧 `SubclassProc` 本体未动；G1 队列 UI 处理器不取 `G1EvalCs`。
- 首轮假 RGSS 失败原因：`G1QueueEval` 未设置 `TargetPid`，导致 `FindGameWindow` 返回 0、state_read 立即 `internal`；补 `TargetPid := GetCurrentProcessId()` 后通过。

## 2. 宿主 C# 分类与假探针测试

- `RgssG1Models.cs`：新增 `RgssG1ResponseCodes`（`busy`/`timeout_not_started`/`unknown` + `IsNotStarted`/`IsUnknown`）与 `RgssG1NotStartedException`（`ResponseCode`/`IsNotStarted`/`IsUnknown`）。
- `RgssG1CommandChannel.cs`：`CommandAsync` 仅 `unknown` 置 `Unknown=true`；`busy`/`timeout_not_started` 原样返回、不置 Unknown、不自动重试；审计 result 细分 `not_started`。`StateReadAsync` 对 `busy`/`timeout_not_started`/`unknown` 抛 `RgssG1NotStartedException`，不 `Faulted`、Unknown 保持、不自动重试；其他非 ok 仍 `InvalidDataException`。
- `FakeRgssProbeClient.cs`：新增 `ReturnBusyOnce`、`ReturnTimeoutNotStartedOnce`、`ReturnUnknownAfterApplyOnce`、`StateReadBusyOnce`（均走真实命名管道签名响应；`ReturnUnknownOnce` 保留）。
- `Program.cs`：旧 77 项不变 + 新增 21 条断言（A1/A2 busy、A3 unknown-after-apply、A5 state_read busy）；默认自测 **98 PASS / 0 FAIL**。未改 Core/`BridgeErrorCodes`/协议/超时默认值。
- 新增 `FpcQueueIntegrationTests.cs`（11,383B SHA-256 `79fa17f6bf503ddba8da56236bace8575f9b03cb3e33d1e404e584bf8d7905a0`）与 `Program.cs` 的 `fpc-queue` 模式。

## 3. 队列时序夹具与验证

新增审计 r454 夹具（已复制归档到 r455/fixtures）：
- `fake_rgss301_delay.lpr` → `RGSS301.dll`：在 `toggle_god` 的固定 Ruby 执行前，按 `G1_FAKE_EVAL_DELAY_MS` 与可选 `G1_FAKE_DELAY_FILE` 延迟；其他命令不受影响。
- `g1_m3_queue_host.lpr` → `g1_m3_queue_host.exe`：在 r444 真实路径宿主基础上新增 ready marker（`<stopFile>.ready`）与暂停泵控制：检测到 `pauseFile` 后写 `<pauseFile>.active`、删除 pauseFile、`Sleep(pauseMs)`（期间不泵消息），再恢复泵消息。
- r455/r454 夹具 DLL/EXE 哈希见 `verification.json`。

**队列时序 3 轮均 22 PASS / 0 FAIL**（约 11.5s/轮）：
- UI 泵暂停 1800ms：`toggle_god` 在约 **1002–1004ms** 返回签名 `timeout_not_started`；`Unknown=false`、`Faulted=false`、通道 Ready；恢复泵后晚到的 +78 未执行（god 仍 false、modified 0）；显式重试 toggle_god 成功且只翻转一次；restore_all 复位。
- `toggle_god` 执行延迟 6200ms：约 **5003ms** 返回签名 `unknown`，`Unknown=true`、通道未 Faulted；立即 `state_read` 抛 `RgssG1NotStartedException`（code=`busy`），不 Faulted、Unknown 保持；延迟完成后再 `state_read` 看到 god=true/modified=1 并清除 Unknown；restore_all 复位。
- 队列会话 seq≥13；宿主 `G1_INIT=0/AUTH_AFTER_G1=-2020/G1_STOP=0/ALL_OK=True`、退出码 0、stderr 空。

**其他回归（均 3 轮，除 stub）**：
- 真实 rux（新队列探针，`RealGameHarness`）：**3×39 PASS / 0 FAIL**，外部耗时 11,594 / 11,218 / 11,203 ms；PID 21704 / 56136 / 55032（创建 UTC 01:16:59 / 01:17:11 / 01:17:22）；地图21/gold0→10000/首 seq21/活动态二次 Init -2101/首 Stop 后 legacy Run -2013、AuthInit -2019/第二会话 seq7/二次 Stop0/Disable0/wm_quit(3) exit0。**真实 rux 只覆盖正常执行路径，未在真实卡顿/长 Eval 下触发 busy/unknown**。
- 假 RGSS 基本路径 `fpc-real`：**3×9 PASS / 0 FAIL**。
- C# 默认：**3×98 PASS / 0 FAIL**（约 2.9s/轮）。
- r443 stub：**23 PASS / 0 FAIL**。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`；无残留进程。

## 4. 未完成/边界

- **未测试**：G1Stop while pending/running、Disable while running（需要宿主后台触发 G1Stop 的机制）；真实 rux 中真实卡顿/长 Ruby 的 `busy`/`timeout_not_started`/`unknown`；G1Init 对旧 Eval 的有界等待；跨模块 bootstrap 副本旧 +77 与 +78 的并发/延迟；`FindGameWindow` 是否总选到 RGSS 主线程窗口。
- **既有未修风险**：`CancelIoEx` 后 500ms 未完成仍无限等待；`StatePath` 仅 ASCII；`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；生命周期锁无并发压测；G1Stop 1.5s join 对已开始长 Ruby 仍会 `-2106`（保留状态）；1024 nonce 满额/TTL 压力、状态文件删除失败强制注入、真实效果/F8/实时地图未验证。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round345）。

## 5. 下一步

1. 增加宿主后台触发 G1Stop/Disable 的机制，验证 pending/running 停止语义（B6–B8）与 `-2106` 后 key/状态/线程保留、重试成功。
2. 真实 rux 中制造/观察真实卡顿/长 Eval，验证 `busy`/`unknown`/`state_read` 核对；评估 6500ms 宿主超时是否足够（最坏 1000+5000ms）。
3. 补生命周期并发压力、G1Init 旧 Eval 有界等待、`CancelIoEx` 有界完成、Unicode 状态路径；再评估把审计/验签/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
