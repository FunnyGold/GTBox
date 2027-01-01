# Round347 T2 Stage2 M3.5：Disable while pending/running 语义与 AuthInit 锁定验证（实验夹具，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round347（goal round 346 自动轮；审计 **r460**）
- 性质：**T2 Stage2 M3.5 生命周期/停止语义收尾（实验夹具/协议预研）**；操作入口是实验宿主/假 RGSS（`FpcQueueStopTests`、`g1_m3_queue_stop_host`、`RealGameHarness`），**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r460-t2-stage2-m3-queue-disable`（manifest **52** 文件，全部一致；`src/` 18、`fixtures/` 4）

## 1. 本轮改动

- `FpcQueueStopTests.cs` → **23,449B** SHA-256 `dc2cea6281404869ac25568f9121d22739f874221dba834afc0129e07a260219`；新增 **pending Disable** 与 **running Disable** 两个场景（既有 pending/running G1Stop 保留），测试项由 18 增至 **39**。
- 停止测试宿主 `g1_m3_queue_stop_host` 扩展第 11 参数 `mode=stop|disable`：
  - `stop` 仍调用 `GTBoxRgssG1Stop`；
  - `disable` 调用 `GTBoxRgssDisable`；仅当返回 0 时再调用 `GTBoxRgssAuthInit(nil)`，把返回码写入 `<stopG1>.auth`（期望 -2019）；失败时（-2106）不写 auth 文件。
- 探针未改：`GTBoxRgssProbe32M3Real.lpr` 仍 78,729B SHA `7064eba7…15cb1465`；DLL 242,688B SHA `1b4b28e2…82451a2e`；`RealGameHarness.cs` 仍 47,282B SHA `c93d2a92…f37dd25`（窗口线程 WM_QUIT 修复保留）；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r460）

- **停止/Disable 语义 3×39 PASS / 0 FAIL**（每轮约 20.6s）：
  - **pending G1Stop**：暂停泵后发 `toggle_god`，触发后台 G1Stop → **12–13ms 返回 0**，进程存活。
  - **running G1Stop**：`toggle_god` 延迟 6200ms，G1Stop → **约 1511ms 返回 -2106**；进程存活；在途命令以 `EndOfStreamException` 结束、未误报 `ok`；Ruby 完成后第二次 G1Stop → **12ms 返回 0**。
  - **pending Disable**：暂停泵后发命令，触发后台 `GTBoxRgssDisable` → **12–22ms 返回 0**；随后 `AuthInit` 返回 **-2019**；进程存活。
  - **running Disable**：`toggle_god` 延迟 6200ms，第一次 Disable → **1509–1511ms 返回 -2106**、未写 auth 文件、进程存活；在途命令仅 EOF、未误报 `ok`；Ruby 完成后第二次 Disable → **返回 0**，随后 `AuthInit` → **-2019**；进程存活；宿主干净退出 0。
- **队列时序 3×22 PASS**（pending 1002–1004ms、unknown 5003ms、晚到 +78 不执行、running state_read busy 不 Faulted、完成后核对清 Unknown）。
- **真实 rux 3×39 PASS**（外部 11,403 / 11,114 / 11,084 ms；PID 56060 / 57272 / 54988；`wm_quit(1)` exit0、无强杀）：地图21、gold0→10000、活动态二次 Init -2101、legacy Run -2013、AuthInit -2019、第二会话 seq7、二次 Stop/Disable 0；仍只覆盖正常执行路径。
- 假 RGSS **3×9/9**；C# 默认 **3×98/98**；r443 stub **23/23**。
- 审计 r460：`src/` 18 文件、`fixtures/` 4（RGSS301.dll、queue host、stop/disable host）；manifest 52 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- **未验**：真实 rux 负载/卡顿/长 Eval 下的 `busy`/`timeout_not_started`/`unknown`（真实 39 只走正常路径）；`G1Init` 对旧 Eval 的有界等待；生命周期锁并发压力；跨模块 bootstrap 旧 +77 与 +78 共存；`FindGameWindow` 是否总选 RGSS 主线程窗口；状态文件删除失败强制注入。
- **既有未修风险**：`CancelIoEx` 后 500ms 未完成仍无限等待；`StatePath` 仅 ASCII；`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；`G1Stop`/`Disable` 1.5s join 对已开始长 Ruby 仍 `-2106`（本轮已验证保留状态、完成后重试成功）；1024 nonce 满额/TTL 压力、真实效果/F8/实时地图未验证。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 真实 rux 中制造/观察真实卡顿或长 Eval，验证 `busy`/`unknown`/`state_read` 核对；评估宿主 6500ms 与探针 1000+5000ms 预算余量。
2. 实现 `G1Init` 对旧 Eval 的有界等待、生命周期并发压力测试、`CancelIoEx` 有界完成与状态文件删除失败注入；再处理 Unicode 状态路径。
3. 评估把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
