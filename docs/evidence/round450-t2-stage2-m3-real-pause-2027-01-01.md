# Round350 T2 Stage2 M3.5：真实 rux 主线程暂停下的 pending 超时（1000ms→`timeout_not_started`）

- 日期：2027-01-01
- 轮次：文档 Round350（goal round 349 自动轮；审计 **r466**）
- 性质：**T2 Stage2 M3.5 真实 rux 队列 pending 超时验证（实验宿主/协议预研）**；操作入口是 `RealGameHarness`（实验宿主，不是 GTBox 悬浮层按钮/UIA，**不计入作弊 UI 验收**）；未改探针/产品代码/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r466-t2-stage2-m3-real-pause`（manifest **59** 文件，全部一致；`src/` 20、`fixtures/` 5）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **51,586B** SHA-256 `63bc2b0098ed479f9f1337a6963fcd809ee45457f029715db07ef4268c352e4d`。
- 在 `RealGameInjector` 增加线程控制 P/Invoke 与辅助：
  - `OpenThread`、`SuspendThread`、`ResumeThread`；
  - `OpenVisibleWindowThread(pid)`：用 `FindVisibleGameWindow` + `GetWindowThreadProcessId` 取可见游戏窗口所属线程，`OpenThread(THREAD_SUSPEND_RESUME=0x0002)`；
  - `SuspendThreadHandle`/`ResumeThreadHandle`/`CloseThreadHandle`。
- 首会话在 `restore_all` 验证后新增 **真实 rux 主线程暂停测试**：
  1. 打开并 `SuspendThread` 游戏窗口线程；
  2. 发送 `toggle_god`（此时队列 pending，UI 线程被暂停不取消息）；
  3. 期望签名响应 `timeout_not_started`、耗约 1000ms、`Unknown=false`、通道 Ready；
  4. `finally` 中 `ResumeThread` 并关闭线程句柄；
  5. 等待 400ms 后 `state_read`：期望 god 仍 false、modified 0、gold 10000（晚到 `WM_APP+78` 未执行）；
  6. 显式重试 `toggle_god`：期望 ok 且 god=true/modified=1；再 `restore_all` 恢复。
- 探针未改：源码仍 79,622B SHA `64d5454d…52ef52c5`；DLL 242,688B SHA `95ce5019…0224f0e`；`FpcInitWaitTests` 仍 6,347B SHA `bd46813c…3f5ab84`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r466）

- **真实 rux 3×47 PASS / 0 FAIL**（外部 12,670 / 12,714 / 12,595 ms；PID 57880 / 57956 / 57564；`wm_quit(1)` exit0）：
  - 暂停主线程后 `toggle_god` 返回 `timeout_not_started`，3 轮实测 **1002 / 1002 / 1003 ms**；
  - `Unknown=false`、通道 Ready；
  - 恢复主线程后 `state_read`：god=false、modified=0、gold=10000，晚到 `WM_APP+78` **未执行**；
  - 显式重试 `toggle_god` 成功且只执行一次（god=true/modified=1），`restore_all` 复位；
  - 既有：地图21、gold0→10000、活动态二次 Init -2101、legacy Run -2013、AuthInit -2019、第二会话 seq7、二次 Stop/Disable 0；首会话 seq **27**。
- **-2107 并发有界等待 3×7**：`G1InitV2` 1000ms→-2107、旧 Run 仍在进行、恢复泵后旧 Run 0。
- 队列时序 **3×25**；停止/Disable **3×39**；假 RGSS **3×9**；C# 默认 **3×98**；r443 stub **23**。
- 审计 r466：`src/` 20 文件、`fixtures/` 5；manifest 59 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- 真实 rux 仅验证 **pending 超时**（通过外部暂停主线程）；**running Eval >5s → unknown** 在真实 rux 上尚未制造/验证（仍由假 RGSS 6200ms 延迟测试覆盖）。
- 暂停主线程期间未触发 G1Stop/Disable；真实 G1Stop/Disable 与暂停主线程的交互未测。
- 既有未修风险：`CancelIoEx` 后取消完成仍可能无限等待；`StatePath` 仅 ASCII；`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；1024 nonce 满额/TTL 压力；跨模块 bootstrap 旧 +77 与 +78 共存；更广生命周期并发压测；真实效果/F8/实时地图未验证。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 真实 rux 制造长 Ruby（或受控 `RGSSEval` 延迟）验证 running Eval >5s→`unknown`、运行中 `state_read`→`busy`、完成后核对；或在真实卡顿场景复测。
2. 多线程 Init/Stop/Disable 生命周期压力；`CancelIoEx` 有界完成设计；`StatePath` Unicode/UTF-16；1024 nonce 满额/TTL 压力。
3. 评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
