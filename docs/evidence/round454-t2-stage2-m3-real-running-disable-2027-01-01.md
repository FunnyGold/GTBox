# Round354 T2 Stage2 M3.5：真实 rux 慢 Eval 运行中 Disable（-2106 → 在途 EOF → 第二次 Disable 0）

- 日期：2027-01-01
- 轮次：文档 Round354（goal round 353 自动轮；审计 **r474**）
- 性质：**T2 Stage2 M3.5 真实 rux running 状态软禁用验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r474-t2-stage2-m3-real-running-disable`（manifest **74** 文件全部一致；`src/` 20、`fixtures/` 6）

## 1. 本轮改动

- 实验探针 `GTBoxRgssProbe32M3Real.lpr` **未改**：源码仍 80,923B SHA `d738a990…b838b148f`；DLL 243,200B SHA `2fcc7063…5a38c22`；产品资产仍 40,960B SHA `0550fe35…0909`。
- `experimental/RgssG1M3/RealGameHarness.cs` → **66,300B** SHA-256 `9f115d69810ac63f7c4a9848904d5a19ad5f4abe39a53f507fc6733faf219e47`。
- `Program.cs` → **28,308B** SHA-256 `525b6dd67c00214fb66fe18dba279fac1f7bbacb263ab22eeda92348d6fbd36a`：`real-game` 支持可选第 5 参 `disposeMode`（缺省 `default`）。
- `real-game` 新增 `running-disable` 收尾模式，默认模式保持 pending Disable 回归不变：
  1. 第二会话 `restore_all` 后，写测试触发文件（探针一次性钩子使下一次 `toggle_god` 使用固定 Ruby `sleep 6; ...`）；
  2. 后台发送慢 `toggle_god`，等待 300ms 进入 running；
  3. 主线程远程调用 `GTBoxRgssDisable`，记录返回码/耗时；
  4. 期望 **-2106**（`G1Stop` 等 G1 线程 1.5s 超时、保留会话、进程存活），触发文件已消费；
  5. 等在途命令结束：期望 `unknown` 或 `EndOfStreamException`，**不误报 ok**；并断言结束时间在 Ruby 窗口之后（4.5–8s）；
  6. 等待 500ms 后第二次 `Disable`：期望 **0**（Ruby 完成、G1 线程排空队列并退出）；
  7. 之后 `AuthInit`/`G1InitV2` 均 **-2019**，bootstrap `Disable=0`。
- **实测在途结果为 EOF 而非 unknown**：探针 `G1WriteExact` 在停止事件置位后不再写响应；G1 线程在 `G1QueueEval` 返回后因回包失败退出循环，再经 `G1QueueDrainBeforeExit` 等运行中 Ruby 完成后关闭管道，因此客户端在约 **6004ms** 收到 `EndOfStreamException`。这是失败关闭路径，不是误报 ok。

## 2. 验证结果（r474）

- **默认模式真实 rux 3×66 PASS**（PID 55508 / 50860 / 58676；19,801 / 19,639 / 19,594 ms；`wm_quit(1)` exit0）：慢 Eval unknown/busy（约 5003–5018ms / 3–4ms）、pending G1Stop 2/2/2ms→0、第二会话 pending Disable 3/3/3ms→0、AuthInit/G1InitV2 -2019 保持通过。
- **running-disable 真实 rux 3×69 PASS**（PID 59792 / 60236 / 58800；25,552 / 25,728 / 25,606 ms；`wm_quit(1)` exit0）：
  - 运行中 `Disable`：**-2106**，耗时 **1501 / 1500 / 1500 ms**，进程存活；
  - 触发文件仅消费一次；在途命令以 `EndOfStreamException` 结束于 **6004 / 6005 / 6003 ms**，未报 ok；
  - 第二次 `Disable`：**0**，耗时 **3 / 5 / 4 ms**；
  - 禁用后 `AuthInit=-2019`、`G1InitV2=-2019`，bootstrap `Disable=0`；
  - 首会话 pending G1Stop **4 / 3 / 2 ms**；首会话慢 Eval unknown/busy 仍通过；第二会话初始地图自然推进为 3“冒険者ギルド”，金币10000与复位标志一致。
- 回归：initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r474-t2-stage2-m3-real-running-disable`，manifest **74** 项全部一致；真实 `%APPDATA%\Godot` 前后 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 慢执行仍由**实验探针测试钩子**触发（固定 Ruby `sleep 6` 后执行 toggle_god），不是真实游戏负载/自然卡顿；产品探针与产品资产未改。
- **未验**：running Eval <5s 完成前 Disable（不到 unknown 边界）、宿主观测到的 `CancelIoEx` 取消完成无限等待风险、`StatePath` Unicode、1024 nonce 满额/TTL 压力、跨模块 bootstrap 旧 +77 共存、更广生命周期并发压力、真实效果/F8/实时地图。
- 仍是实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一 Round355 为推送节点**，本轮未 push/未 Release/未签名）。

## 4. 下一步

1. **Round355 推送节点**：核对 G/E clean、ff 同步、远端 main、H 与 E dist，从 E 推送 GitHub main 并记录范围。
2. 推送后继续：评估 `G1WriteExact` 停止事件与 `CancelIoEx` 有界完成、`StatePath` Unicode/UTF-16、1024 nonce 满额/TTL、生命周期多线程并发压力；推进 G1 统一桥/HMAC/卸载边界与 M4 默认 OFF。
3. 最终仍需经 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收；当前实验宿主/协议预研不计入。
