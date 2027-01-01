# Round351 T2 Stage2 M3.5：真实 rux 暂停主线程下的 pending G1Stop 与二次会话

- 日期：2027-01-01
- 轮次：文档 Round351（goal round 350 自动轮；审计 **r468**）
- 性质：**T2 Stage2 M3.5 真实 rux 队列 pending 停止验证（实验宿主/协议预研）**；操作入口是 `RealGameHarness`（**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改探针/产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r468-t2-stage2-m3-real-stoppending`（manifest **59** 文件全部一致；`src/` 20、`fixtures/` 5）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **54,157B** SHA-256 `34fec05647ef344a39284e72140f0af9932c33b172b10005ad0193d4776d71cd`。
- 首会话停止从普通空闲 `G1Stop` 改为**真实 pending G1Stop 场景**：
  1. 再次 `OpenVisibleWindowThread` + `SuspendThread` 暂停游戏窗口线程；
  2. 后台启动 `channel.CommandAsync(toggle_god)`（约 200ms，使请求进入队列 pending）；
  3. 主线程远程调用 `GTBoxRgssG1Stop`，记录返回码与耗时；
  4. `finally` 中 `ResumeThread` 并关闭线程句柄；
  5. 等待在途命令结束；验证 `G1Stop=0`、耗时 ≤1200ms、进程存活、在途命令仅 `EndOfStreamException` 而不误报 `ok`；
  6. 之后继续做 legacy Run/AuthInit 负例与**同进程第二会话**（第二会话仍以正常 G1Stop 结束）。
- 保留上一轮真实 rux 暂停主线程 pending 超时测试（`timeout_not_started` 约 1002–1003ms、晚到 +78 不执行、重试一次）。
- 探针未改：源码 79,622B SHA `64d5454d…52ef52c5`；DLL 242,688B SHA `95ce5019…0224f0e`；`FpcInitWaitTests` 仍 6,347B SHA `bd46813c…3f5ab84`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r468）

- **真实 rux 3×50 PASS / 0 FAIL**（外部 12,921 / 12,889 / 12,856 ms；PID 57132 / 57532 / 47684；`wm_quit(1)` exit0）：
  - 暂停主线程 pending 超时：`toggle_god` → `timeout_not_started`（1003 / 1003 / 1002 ms），晚到 +78 不执行，显式重试只执行一次；
  - 暂停主线程 **pending G1Stop**：`G1_STOP_PENDING_RC=0 MS=2`（3 轮均 2ms）；在途命令以 `EndOfStreamException` 结束且未报 ok；进程存活；
  - 首会话 `seq=27`；第二会话 `seq2=7`；地图21、gold0→10000、活动态二次 Init -2101、legacy Run -2013、AuthInit -2019、第二次 Stop/Disable 0、exit0。
- **-2107 并发有界等待 3×7**；队列 **3×25**；停止/Disable **3×39**；假 RGSS **3×9**；C# 默认 **3×98**；r443 stub **23**。
- 审计 r468：`src/` 20 文件、`fixtures/` 5；manifest 59 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- 真实 rux **running Eval >5s → `unknown`** 仍未在真实游戏上制造/验证（假 RGSS 6200ms 延迟覆盖该语义）；真实 rux 的 pending 超时与 pending G1Stop 已测。
- 真实 rux **Disable while pending/running** 未测（假 RGSS 停止/Disable 39 项覆盖）。
- 既有未修风险：`CancelIoEx` 后取消完成仍可能无限等待；`StatePath` 仅 ASCII；`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；1024 nonce 满额/TTL 压力；跨模块 bootstrap 旧 +77 与 +78 共存；更广生命周期并发压测；真实效果/F8/实时地图未验证。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 真实 rux 长 Ruby/受控延迟验证 running >5s→`unknown`、运行中 `state_read→busy`、完成后核对（或在真实卡顿场景复测）；真实 rux Disable while pending/running。
2. 多线程 Init/Stop/Disable 生命周期压力；`CancelIoEx` 有界完成设计；`StatePath` Unicode/UTF-16；1024 nonce 满额/TTL 压力。
3. 评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
