# Round352 T2 Stage2 M3.5：真实 rux 第二会话 pending Disable 与禁用后 -2019

- 日期：2027-01-01
- 轮次：文档 Round352（goal round 351 自动轮；审计 **r470**）
- 性质：**T2 Stage2 M3.5 真实 rux 队列 pending 软禁用验证（实验宿主/协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改探针/产品代码/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r470-t2-stage2-m3-real-disablepending`（manifest **59** 文件全部一致；`src/` 20、`fixtures/` 6）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **57,276B** SHA-256 `861836e35531d45e719aea39310a4532e3e0c2d7b6d9dd9ca49df6e81c3fabe6`。
- 第二会话收尾由“空闲 G1Stop 后 Disable”改为 **pending Disable 场景**：
  1. 在第二会话 `restore_all` 校验后，打开并 `SuspendThread` 可见游戏窗口所属线程；
  2. 后台启动 `channel2.CommandAsync(toggle_god)`（约 200ms，使命令进入探针单槽队列 pending）；
  3. 主线程远程调用 `GTBoxRgssDisable`，记录返回码与耗时；
  4. `finally` 中 `ResumeThread` 并关闭线程句柄；
  5. 等待在途命令结束：验证仅 `EndOfStreamException`、未误报 `ok`；验证 `Disable=0`、`≤1200ms`、进程存活；
  6. 随后调用 `GTBoxRgssAuthInit`（32B 零数组）期望 **-2019**，再以第二会话合法配置调用 `GTBoxRgssG1InitV2` 期望 **-2019**（禁用后不得重启/写回状态路径）；
  7. bootstrap `Disable` 仍调用并期望 0；主探针已禁用，**不再调用第二次 G1Stop**。
- 保留首会话 pending `G1Stop`、暂停主线程 pending 超时（`timeout_not_started`）、legacy Run -2013、AuthInit -2019、活动态二次 Init -2101 与同进程第二会话。
- 探针未改：源码仍 79,622B SHA `64d5454d…52ef52c5`；DLL 242,688B SHA `95ce5019…0224f0e`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r470）

- **真实 rux 3×56 PASS / 0 FAIL**（外部 12,986 / 12,917 / 12,848 ms；PID 54636 / 49856 / 52844；`wm_quit(1)` exit0）：
  - 首会话 pending G1Stop：**2 / 3 / 2 ms → 0**，在途命令 EOF 未报 ok，进程存活；
  - **第二会话 pending Disable：2 / 2 / 3 ms → 0**，在途命令 `EndOfStreamException` 未报 ok，进程存活；
  - 禁用后 `AuthInit=-2019`、`G1InitV2=-2019`，bootstrap `Disable=0`；
  - 暂停主线程 pending 超时约 **1003/1003/1003 ms**，晚到 `WM_APP+78` 不执行、显式重试只执行一次；
  - 首会话 seq **27**、第二会话 seq **7**；地图21、gold0→10000、活动态二次 Init -2101、legacy Run -2013、AuthInit -2019 保持通过。
- 回归：initwait **3×7**、队列时序 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r470-t2-stage2-m3-real-disablepending`，manifest **59** 文件全部一致；真实 `%APPDATA%\Godot` 前后 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 真实 rux 仅验证 **pending** 停止/超时/Disable 与禁用后 -2019；**running Eval >5s → unknown 未在真实 rux 制造/验证**（仍由假 RGSS 6200ms 延迟覆盖）；真实 rux 的 running 状态 Disable 未测。
- 其他未验/未修：暂停期间运行中命令的组合场景、更广生命周期多线程压测、跨模块 bootstrap 旧 +77 共存、`CancelIoEx` 有界完成、`StatePath` Unicode、1024 nonce 满额/TTL 压力、真实效果/F8/实时地图。
- 仍为实验宿主/协议预研，**不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（下一 Round355，未 push/未 Release/未签名）。

## 4. 下一步

1. 真实 rux 制造长 Ruby 或受控延迟，验证 running Eval >5s→`unknown`、运行中 `state_read`→`busy`、完成后的状态核对；再在真实 rux 做 running Disable。
2. 多线程 Init/Stop/Disable 生命周期压力测试；`CancelIoEx` 有界完成设计；`StatePath` Unicode/UTF-16。
3. 评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
