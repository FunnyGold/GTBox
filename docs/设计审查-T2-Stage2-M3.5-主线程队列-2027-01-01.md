# T2 Stage2 M3.5 主线程队列设计审查（只读，2027-01-01）

- 审查者：只读子代理 `m3-queue-design-review`；未修改文件、未构建、未启动游戏。
- 审查基线：git `a74434b5` / 审计 `r450-t2-stage2-m3-real-restart`；本轮后续已在 r452 增加生命周期锁、G1 模式锁与状态文件失败关闭（见 [Round343 证据](evidence/round443-t2-stage2-m3-lifecycle-2027-01-01.md)），但 M3.5 队列仍未实现。
- 设计主线：`计划-T2-Stage2-M3-宿主到探针命令通道设计-2027-01-01.md` §6（主线程 Eval 队列、互斥与超时）、§8/§9；对应实现为实验 `GTBoxRgssProbe32M3Real.lpr` + `RealGameHarness.cs` + C# 实验通道。

## 1. 已证实缺口（相对设计 §6）

1. **仍是 `WM_APP+77 + SendMessageTimeoutA(5000ms)`**：`G1ExecuteRealCommand` 在 G1 线程内同步调用 `EvalOnMainThread`；`EvalOnMainThreadRaw` 拷入全局 `ScriptBuf`、子类化窗口、阻塞发送、超时后立即恢复 `OldProc`，不检查消息是否仍在 UI 队列。
2. **超时后旧回调风险**：`SendMessageTimeoutA` 超时不会撤销已投递消息；若旧 `WM_APP+77` 晚到而新一次 Eval 已安装子类，旧回调可能读取并执行**新** `ScriptBuf`，同时新请求也会执行一次，造成 `toggle_god`/`gold_add_10000` 等重复执行；全局 `EvalDone/EvalResult` 也可能被旧回调误置位。
3. **没有单槽队列/1000ms/5000ms 语义**：`WM_APP+78`、`busy`、`timeout_not_started`、`unknown` 均未实现；`unknown` 后无槽位/结果保留。
4. **G1Init 不等待在途旧 Eval**：旧入口仅入口处检查 `G1Active`，随后到 Eval 之间可能有 TOCTOU；与设计 §6.1 第 1 条不符。
5. **返回码不足**：Eval 非 0 或状态文件缺失返回 `internal`，此时 Eval **已执行**（可能已有副作用）；没有 `busy`/`timeout_not_started`/`unknown` 的分类。
6. **C# 侧**：`CommandAsync` 仅将 `"unknown"` 置 `Unknown=true`；`busy`/`timeout_not_started` 目前会作为普通非 ok 返回（恰好不置 Unknown，但没有常量/分类/测试）。`StateReadAsync` 对非 ok 抛 `InvalidDataException` 且不置 `Faulted`（可重试但类型不区分）。
7. **fixture 缺口**：`FakeRgssProbeClient` 只有 `ReturnUnknownOnce`（且不应用命令）；无 `busy`、`timeout_not_started`、已应用后 unknown；假 RGSS 不支持延迟 Eval，x86 宿主不支持暂停消息泵。

## 2. 建议的最小设计（M3.5）

### 2.1 双锁分工

- 新增短持有 **`G1QueueCs`**：只保护槽位、代号、时间戳、槽内脚本、结果、完成事件重置、窗口/旧窗口过程记录；**绝不持它调用 `RGSSEval`**。
- 保留 **`G1EvalCs`** 给旧 `EvalOnMainThread`/+77 路径；G1 队列的 UI 处理和 G1 线程都不取 `G1EvalCs`。
- 若复用 `G1EvalCs`：旧入口会持锁跨 `SendMessageTimeout`，让 UI 的 +78 处理阻塞到 5s 超时；若 UI 在持锁时执行 Ruby，G1 线程 5s 后也拿不到锁，无法准时回 `unknown`。所以必须分开。

### 2.2 旧入口与 G1 的有界互斥

- `G1Init` 完成配置校验后，用 `TryEnterCriticalSection(G1EvalCs)` 做有界等待（如每 10ms，总预算 1000ms）；取到后再次检查 `AuthDisabled/AuthReady/G1Active/G1Thread` 再置 `G1Active=True`，失败保持旧模式、不写状态路径（建议固定新错误码如 `-2107`，需文档冻结）。
- `EvalOnMainThread` 在 `EnterCriticalSection(G1EvalCs)` 后、调用 Raw 前检查 `G1Active`，若真返回 `-2013`；关闭旧入口 TOCTOU。
- 真实宿主 bootstrap 是**另一个 DLL 实例**，仍走旧 +77；跨模块无法用本模块锁排除，只能靠 +78 的代号校验与子类重装容忍，不能保证不延迟/不 busy，需在测试中诚实记录。

### 2.3 槽位字段与状态机

- `G1QState`: `qIdle/qPending/qRunning/qDone`；`G1QGen: LongWord`（每次入队/失效/完成递增，永不 0）；`G1QPostTick/G1QStartTick`（可用循环安全 tick 或 `GetTickCount64`）；`G1QScript[0..32767]` + 显式长度；`G1QResult`；`G1QEvent`（手动复位，仅作唤醒，状态以锁内判断为准）；`G1QHwnd`、`G1QOldProc`。
- 槽内脚本独立于旧 `ScriptBuf`，长度超限直接失败（不静默截断）；旧 `ScriptBuf/EvalDone/EvalResult` 不动。
- `G1QEvent` 建议进程内复用、或在确认槽位非 `qRunning` 且 G1 线程已 join 后才关闭。

### 2.4 G1 线程入队流程（替代 EvalOnMainThread 调用）

1. 校验脚本长度/Fn 非空；不满足返回 `internal` 不入队。
2. 持 `G1QueueCs`：若 `qDone` 丢弃旧结果复位；若 `qRunning` 直接 `busy`（不覆盖、不等待）；若其它非 idle 也 `busy`；取得/确认窗口并安装 `G1QueueSubclassProc`；拷脚本、`ResetEvent`、`Inc(G1QGen)`、`G1QState=qPending`、`G1QPostTick=Now`；`PostMessageA(hwnd, WM_APP+78, WPARAM(gen), 0)`；Post 失败回 idle/代号+1，返回 `busy`。
3. 等 `[G1QEvent, G1StopEvent]`（1000ms 阶段）：锁内若 done 取结果；若仍 pending 且超过 1000ms→`qIdle`、代号+1、返回 `timeout_not_started`（不执行）；若已 running 进入下一阶段。
4. 以 `G1QStartTick` 为起点等剩余 5000ms：done→取结果；running 满 5000ms→**不改状态**，返回 `unknown`（槽位/结果/事件保留，等 UI 稍后完成）；收到停止事件且 running 则不能取消，继续等 `G1QEvent`（G1Stop 1.5s 后自然 `-2106`）。

### 2.5 UI 线程 `WM_APP+78` 处理

- 只处理 `Msg=WM_APP+78`：要求 `lParam=0`、持锁检查 `qPending` 且 `wParam=G1QGen`；若已过期（`Now-G1QPostTick>=1000ms`）则置 idle、代号+1、不执行；否则置 `qRunning`、记开始时间、拷出脚本/函数指针，**释放锁后**执行 `Fn`（try/except→-97）；执行完持锁，若仍 `qRunning` 写结果、`qDone`、`SetEvent`。其他消息经 `CallWindowProcA(G1QOldProc,...)` 转发。
- `qRunning/qDone` 时不接受新的 +78；`qPending` 的检查兼作重入保护。UI 端也要检查 1000ms 截止，不能只依赖 G1 线程超时。
- 子类建议在 G1 会话期间保持安装（不在每次 Eval 后恢复），G1Stop 成功后再恢复；恢复/重装前检查当前窗口过程是否仍为本模块子类，避免覆盖其他子类者。旧 +77 路径/子类本体保持不动。

### 2.6 错误码与语义映射

| 情形 | 槽位/结果 | 响应 code | 执行语义 |
|---|---|---|---|
| 正常完成，Eval=0 | qDone | `ok` | 已执行 |
| Eval 非 0 / 状态文件缺失 | qDone | `internal` | **已执行但失败，可能已有副作用**（不属“确定未执行”） |
| 槽位 running/非 idle、Post 失败 | 未入队 | `busy` | 确定未执行，可显式重试 |
| 投递后 1000ms UI 未取走 | pending→idle、代号+1 | `timeout_not_started` | 确定未执行；晚到的 +78 因代号不符丢弃 |
| UI 已取走，5000ms 未完成 | 保持 qRunning | `unknown` | 可能已执行/将执行；不得自动重试 |
| `state_read` 遇 running | 未入队 | `busy` | 未读取状态；稍后显式重试 |

- `busy`/`timeout_not_started` 不置 `Unknown`；`unknown` 置 `Unknown`，禁止变更命令，直到成功 `state_read`；`internal` 当前不纳入 `Unknown` 门禁，建议至少文档化并评估是否保守阻塞。
- `G1ThreadProc` 的唯一 nonce/seq 仍会消耗；重试必须使用**新**请求（新 nonce/seq），不能重放旧请求。
- 协议帧/JSON 字段/签名/白名单/固定 Ruby/S1 schema/固定缓冲**均不需要改**；`code` 是既有签名字段。

### 2.7 G1Stop/Disable 与队列

- qIdle（管道空闲）：现有停止事件/CancelIoEx 唤醒；正常 join→0，否则 `-2106`；join 成功才 `G1ResetState`。
- qPending：停止事件唤醒后持锁若仍 pending→qIdle、代号+1、不执行；通常 1.5s 内 join→0；晚到 +78 被代号过滤。
- qRunning：不可取消；继续等 `G1QEvent` 直到 Ruby 返回；1.5s 内未完成→`-2106`，保留 `G1Active/key/Sid/StatePath/线程/事件/槽位`；重试 G1Stop/Disable。
- 注意：不要跨线程关闭仍可能被 UI 或 G1 线程使用的 `G1QEvent`/管道句柄；`G1ResetState` 应只在队列非 running 且无 UI 执行时调用。
- `Disable` 建议条件改为 `G1Active or (G1Thread<>0)`，但需单独测试；`G1Stop` 成功后的旧入口放行策略已在 r452 由 `G1ModeUsed` 永久锁收口（G1InitV2 仍允许），保持该行为。
- `CancelIoEx` 后 500ms 未完成→无限等待仍是独立问题，不要用跨线程关句柄“修复”；需另设计堆 OVERLAPPED/引用计数。

### 2.8 C# 最小适配（实验项目，不改 Core）

- 新增实验响应码常量 `busy`/`timeout_not_started`/`unknown`；不改 `BridgeErrorCodes`（Core 产品化需版本/H 决策）。
- `CommandAsync` 保持仅 `"unknown"` 置 `Unknown=true`；`busy`/`timeout_not_started` 明确为未执行、可显式重试、不置 Unknown；审计 result 可细分 `not_started`。
- `StateReadAsync` 对 `busy`/`timeout_not_started` 给出可区分异常/返回类型，不置 `Faulted`（现有非 ok 路径已不置 Faulted，保持），不自动重试。
- `SendAsync` 的超时/取消/EOF→`Faulted+Unknown` 保守兜底不动；宿主 6500ms 与探针最坏 1000+5000ms 只差约 500ms，高负载下宿主可能先超时而拿不到探针的 `unknown` 签名响应——测试中测时延，M4 前再评估是否调整 6500/7000。
- `RealGameHarness` 的现有 title/map 轮询可继续用于 `state_read`，但 `StateReadAsync` 的 busy 异常不得 Faulted。

## 3. 测试计划（先假后真）

**A. C# 假探针（无 FPC/无窗口）**：A1 变更命令收到 `busy`（原样返回、`Unknown=false`、Ready、显式重试一次且只一次）；A2 `timeout_not_started` 同；A3 `unknown` 且**已应用变更**→Unknown=true、后续变更被拒、`state_read` 成功核对后清除、命令只到达一次；A4 既有 `ReturnUnknownOnce`（未应用）；A5 `state_read busy` 可重试不 Faulted；A6 既有 77 项与审计敏感字段回归。

**B. FPC Real + 假 RGSS（x86 宿主，不启动游戏）**：为假 RGSS 增加仅测试用 `G1_FAKE_EVAL_DELAY_MS`，为 `g1_m3_real_host` 消息泵增加暂停开关。B1 原 37 类路径；B2 暂停泵 >1000ms→`timeout_not_started`，恢复后晚到 +78 不执行，god 不变；B3 800–900ms 恢复→`ok` 且只翻转一次；B4 延迟约 5600ms→约 5s `unknown`、Unknown=true、立即 state_read 得 `busy` 不 Faulted、完成后 state_read 见变更并清除 Unknown；B5 unknown 后旧 Eval 未完成时变更命令→`busy` 不覆盖；B6 G1Stop while pending→≤1.5s 0 或 -2106（按停止事件处理），恢复后状态不变、可第二会话；B7 G1Stop while running（延迟 5600ms）→1.5s `-2106` 保留 key/路径/线程，完成后重试 G1Stop=0；B8 Disable while running 同理并保留 -2019 语义；B9 窗口失效有界失败；B10 双 DLL 引导副本 +77 与主 +78 共存不误执行、可重装恢复。

**C. 真实 rux（需单独实测）**：C1 原 39 项全回归；C2 真实加载/切图卡顿期间发变更命令，只可能是 ok/busy/timeout_not_started/unknown 之一且 state_read 与之一致；C3 真实在途 G1Stop/重启；C4 引导副本共存；C5 真实 GTBoxCheats/加载/切图/退出，不以假 RGSS 替代。

**验收标准**：任何路径同一请求不得执行两次；pending 响应约 1.0s±0.2s，running unknown 约 5.0s±0.3s（宿主 6.5s 内收到）；unknown 后变更被拒且 state_read 可重试；G1Stop -2106 后 key/Sid/StatePath/G1Active/线程保留、成功停止才清零；假 RGSS/真实 rux 状态与请求语义一致；旧 C#77/stub23/真实 39 全部回归；真实 rux 结果单列。

## 4. 下一轮最小改动与不要动的部分

**最小改动**（建议分两轮，避免混入过多变更）：
1. 探针队列核心：导入 `PostMessageA`/`GetTickCount64`；新增 `G1QueueCs`、槽位/代号/时间戳/事件、`G1QueueEval`、`G1QueueSubclassProc`；把 `G1ExecuteRealCommand` 两处 Eval 改为入队并按表映射 code。
2. 停止/清理护栏：G1Stop/JoinAndRelease/ResetState 对 pending/running/事件/子类的处理，保持 -2106 零清理。
3. 旧入口有界互斥：G1Init 有界取 `G1EvalCs`、锁内复检置位；`EvalOnMainThread` 锁内复检 `G1Active→-2013`。
4. 宿主最小适配 + `FakeRgssProbeClient` 新 fault + C# 分类测试。
5. 夹具：假 RGSS 延迟、假宿主泵暂停，先跑 B 组再跑真实 C 组。

**不要本轮顺手改**：旧 `EvalOnMainThreadRaw`/`WM_APP+77` + `ScriptBuf` 本体；协议帧/JSON/签名/nonce/seq/时间窗/白名单/固定 Ruby/S1 schema/固定缓冲；`G1Stop` 后旧入口策略（已由 r452 的 `G1ModeUsed` 处理，保持）；`G1ReadExact/G1WriteExact` 的栈 OVERLAPPED 无限等待；`state_read` 状态文件删除/陈旧读机制（r452 已加删除失败→unavailable，但无强制注入验证）；`FindGameWindow` 选择算法；产品 `GTBox.Core`/`BridgeErrorCodes`/产品探针/资产/H；不要新增 `TerminateThread`/强制取消 Ruby/持锁执行 Ruby。

## 5. 残余风险（必须诚实上报）

1. 1000/5000/6500ms 仍是初值，未在真实 rux/高负载下测分布；宿主 6500ms 只比探针最坏 6000ms 多约 500ms，可能先超时导致 `Faulted+Unknown` 而丢失区分（不会误报成功）。
2. `internal` 是“已执行但失败”，当前未纳入 Unknown 阻塞；调用方若当未执行重试可能重复变更，M4 前需明确。
3. bootstrap 副本是跨模块旧 +77：+78 只能通过代号/子类重装避免误执行，不能保证不被其阻塞/延迟；极端时序可能需等待超时/重装。
4. `FindGameWindow` 未证明所选窗口属于 RGSS 主线程；真实多窗口/重建需实测。
5. G1Stop 1.5s join 对已开始的长 Ruby 必然 -2106；之后只能等 Ruby 完成再重试；若永不返回则失败关闭至进程退出。
6. 队列、busy/unknown、停止在途、子类恢复在真实 rux 上尚未验证；当前真实 39/39 只证明无 +78 的 M3.4 路径。
7. 本轮只读审查未改代码；M3.5 实现与真实 rux 证据属下一阶段。
