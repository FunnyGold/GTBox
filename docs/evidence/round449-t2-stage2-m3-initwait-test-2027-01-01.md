# Round349 T2 Stage2 M3.5：并发旧 Run ↔ G1InitV2 的 -2107 有界等待实测（实验夹具，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round349（goal round 348 自动轮；审计 **r464**）
- 性质：**T2 Stage2 M3.5 生命周期有界等待实测（实验夹具/协议预研）**；操作入口是实验夹具/宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r464-t2-stage2-m3-initwait-test`（manifest **59** 文件，全部一致；`src/` 20、`fixtures/` 5）

## 1. 本轮改动

- 新增 C# 测试 `experimental/RgssG1M3/FpcInitWaitTests.cs`（6,347B SHA-256 `bd46813cea715498dbc7835725f83391150724c24443577eb1448c7fd3f5ab84`）与 `Program.cs` 的 `fpc-initwait` 模式（7 项断言）。
- 新增测试宿主 `g1_m3_initwait_host.lpr/.exe`（r463）：
  - ready 先落盘；C# 写入 `go` 文件后，宿主在后台线程调用**旧无认证 `GTBoxRgssRun`**（脚本 `::GTBoxCheats.god = !::GTBoxCheats.god?`）；
  - 主线程睡 200ms **不泵消息**，让旧 Run 持有生命周期锁并等待旧 `WM_APP+77`；
  - 主线程调用 `GTBoxRgssG1InitV2`（合法配置，C# 侧有监听管道），记录返回码与耗时；
  - 之后恢复泵消息，等待旧 Run 的 3s 延迟执行完成，记录其返回码并退出。
- 测试进程的环境：假 RGSS `G1_FAKE_EVAL_DELAY_MS=3000`、`G1_FAKE_DELAY_FILE`；旧 Run 延迟 3s（**大于 1s 有界等待、小于旧 Eval 5s 超时**）。
- 探针未改：仍 r462 的源码 79,622B SHA `64d5454d…52ef52c5`；DLL 242,688B SHA `95ce5019…0224f0e`；`RealGameHarness` 仍 47,282B SHA `c93d2a92…f37dd25`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r464）

- **-2107 有界等待 3×7 PASS / 0 FAIL**（每轮约 6.1s）：
  - 后台旧 Run 持生命周期锁执行延迟 3s 的 toggle_god；
  - 主线程调用 `G1InitV2` 在 **1000ms** 返回 **-2107**（3 轮均 1000ms 级）；
  - `G1InitV2` 返回时旧 Run **尚未完成**（oldrun.rc 未出现）；
  - 主线程恢复泵消息后旧 Run 完成并返回 **0**；
  - 宿主正常退出、stderr 空，stdout 有 `G1_INIT=-2107` 与 `G1_STOP=0`。
- 初始测试用 6200ms 延迟，超过旧 `EvalOnMainThread` 的 5000ms 超时，旧 Run 返回 **-1003**（测试预期错误）；改为 3000ms 后 7/7 通过。这同时解释了旧路径 5s 超时限制，不是探针新问题。
- **真实 rux 3×39 PASS**：PID 56188 / 53144 / 57816；11,581 / 11,176 / 11,073 ms；`wm_quit(1)` exit0；地图21、gold0→10000、二次会话、legacy Run -2013、AuthInit -2019、二次 Stop/Disable 0；仅正常执行路径。
- 队列时序 **3×25**；停止/Disable **3×39**；假 RGSS **3×9**；C# 默认 **3×98**；r443 stub **23**。
- 审计 r464：`src/` 20 文件（含 InitWait 源码）、`fixtures/` 5（RGSS301.dll、queue host、stop host、initwait host）；manifest 59 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- **未实测**：真实 rux 负载/卡顿/长 Eval 下的 `busy`/`timeout_not_started`/`unknown`（真实 39 仅正常路径）；除本场景外的生命周期锁并发压测（多线程 Init/Stop/Disable）；跨模块 bootstrap 旧 +77 共存；`CancelIoEx` 后取消完成仍可能无限等待；`StatePath` 仅 ASCII；1024 nonce 满额/TTL 压力；真实效果/F8/实时地图。
- 既有未修风险：`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；G1Stop/Disable 1.5s join 对已开始长 Ruby 仍 `-2106`（已有测试证明保留状态、完成后重试成功）；旧 Eval 5s 超时与延迟脚本的交互已记录。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 真实 rux 制造/观察真实卡顿或长 Eval，验证 `busy`/`unknown`/`state_read` 核对；评估宿主 6500ms 与探针 1000+5000ms 预算余量。
2. 补多线程 Init/Stop/Disable 并发压力；设计并实现 `CancelIoEx` 有界完成；处理 `StatePath` Unicode/UTF-16。
3. 评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
