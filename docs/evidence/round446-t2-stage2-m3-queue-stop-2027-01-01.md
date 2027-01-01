# Round346 T2 Stage2 M3.5：停止语义测试（pending/running G1Stop）与窗口线程 WM_QUIT 修复

- 日期：2027-01-01
- 轮次：文档 Round346（goal round 345 自动轮；审计 **r458**）
- 性质：**T2 Stage2 M3.5 停止语义与关闭路径加固（实验夹具/协议预研）**；操作入口是实验宿主/假 RGSS（`FpcQueueStopTests`/`g1_m3_queue_stop_host`/`RealGameHarness`），**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r458-t2-stage2-m3-queue-stop`（manifest **52** 文件，全部一致；`src/` 18、`fixtures/` 4）

## 1. 本轮改动

### 1.1 停止语义测试夹具（实验）

- 新增 `experimental/RgssG1M3/FpcQueueStopTests.cs`（**12,854B** SHA-256 `13306aa9dba392a61c2d6feaac77850bdbb328d4ce908d023e28830171da05af`）与 `Program.cs` 的 `fpc-queue-stop` 模式。
- 新增测试宿主 `g1_m3_queue_stop_host.lpr/.exe`（派生自 r454 队列宿主）：在 G1InitV2 返回后启动一个 `TStopThread` 后台线程，轮询 `stopG1` 文件；检测到后删除文件、调用 `GTBoxRgssG1Stop` 并把返回码写入 `<stopG1>.rc`。宿主仍使用假 RGSS301（toggle_god 可按环境变量延迟 6200ms）与 pause 文件暂停消息泵。
- 测试分两场景：
  - **pending 停止**：暂停消息泵；发 `toggle_god` 使队列进入 qPending；200ms 后触发后台 G1Stop，期望快速返回 **0**、进程存活；随后停止宿主并验证退出码 0。命令通道在停止/断管后可能以取消/EOF 结束，测试只要求不误报成功，不要求收到响应。
  - **running 停止**：设置 toggle_god 延迟 6200ms；发命令使 UI 线程进入 RGSSEval；300ms 后触发后台 G1Stop，期望约 1.5s 返回 **-2106**、进程存活、在途命令不以 `ok` 假成功；等待 Ruby 完成后再次触发 G1Stop，期望返回 **0**；最后宿主正常退出。

### 1.2 实验宿主关闭修复：只向游戏窗口线程发 WM_QUIT

- `experimental/RgssG1M3/RealGameHarness.cs` → **47,282B** SHA-256 `c93d2a9232b03ae283435fd4496d236fd54c41da0ce0d22c7a29f145ff37dd25`。
- r457 真实 rux run1 再次出现退出码 **3604547**（38/39，仅关闭项失败），当时 `WM_QUIT` 被广播给进程的 **3 个线程**；此前 r449 的 `WM_CLOSE` 自退也出现同码。判断为广播 `WM_QUIT` 时工作线程提前终止进程导致随机退出码。
- 改为 `PostQuitToGameWindowThread(pid)`：用 `FindVisibleGameWindow` 取游戏可见窗口，`GetWindowThreadProcessId` 取窗口所属线程 ID，仅向该线程 `PostThreadMessage(WM_QUIT)`；不再向进程全部线程广播。r458 真实 rux **3/3 均 `wm_quit(1)`、退出码 0**。
- 探针本身未改：`GTBoxRgssProbe32M3Real.lpr` 仍 78,729B SHA `7064eba7…15cb1465`；DLL 242,688B SHA `1b4b28e2…82451a2e`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r458）

- **停止语义 3×18 PASS / 0 FAIL**（每轮约 11.3s）：
  - pending：暂停泵后发 `toggle_god`，触发 G1Stop 后 **13ms** 返回 **0**；进程存活；宿主干净退出 0。
  - running：toggle_god 延迟 6200ms，G1Stop 约 **1510ms** 返回 **-2106**；进程存活；在途命令以 `EndOfStreamException` 结束、未误报 `ok`；Ruby 完成后第二次 G1Stop **12ms** 返回 **0**；宿主干净退出 0。
- **队列时序 3×22 PASS / 0 FAIL**（r455 同一探针/夹具）：pending 1002–1004ms→`timeout_not_started`；unknown 5003ms；晚到 +78 不执行；显式重试仅一次；running `state_read` busy 不 Faulted；完成后核对清 Unknown。
- **真实 rux 3×39 PASS / 0 FAIL**（外部 11,239 / 11,184 / 11,166 ms；PID 53480 / 50740 / 27236；`wm_quit(1)`、exit 0、无强杀）：地图21、gold0→10000、二次会话、legacy Run -2013、AuthInit -2019、二次 Stop/Disable 0。仍只覆盖正常执行路径。
- 假 RGSS **3×9/9**；C# 默认 **3×98/98**；r443 stub **23/23**。
- 审计 r458：`src/` 18 文件（含新停止测试/停止宿主源码）、`fixtures/` 4（RGSS301.dll、queue host、stop host）；manifest 52 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- **未测**：Disable while running（本轮只测 G1Stop pending/running）；真实 rux 负载/卡顿/长 Eval 下的 `busy`/`timeout_not_started`/`unknown`（真实 39 只走正常路径）；`G1Init` 对旧 Eval 的有界等待；生命周期锁并发压力；跨模块 bootstrap 旧 +77 与 +78 共存；`FindGameWindow` 是否总选 RGSS 主线程窗口。
- **既有未修风险**：`CancelIoEx` 后 500ms 未完成仍无限等待；`StatePath` 仅 ASCII；`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；`G1Stop` 1.5s join 对已开始长 Ruby 仍 `-2106`（本轮已实测保留状态并可重试）；1024 nonce 满额/TTL 压力、状态文件删除失败强制注入、真实效果/F8/实时地图未验证。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 补 **Disable while running**（-2106 后 key/状态保留、完成后 Disable=0、AuthInit -2019）与状态文件删除失败强制注入。
2. 真实 rux 制造/观察真实卡顿或长 Eval，验证 `busy`/`unknown`/`state_read` 核对；评估 6500ms 宿主超时与 1000+5000ms 探针预算的余量。
3. 实现 `G1Init` 对旧 Eval 的有界等待、生命周期并发压力、`CancelIoEx` 有界完成、Unicode 状态路径；然后评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
