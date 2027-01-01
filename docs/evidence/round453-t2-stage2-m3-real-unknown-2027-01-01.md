# Round353 T2 Stage2 M3.5：真实 rux running Eval >5s → unknown、运行中 state_read → busy 与完成后核对

- 日期：2027-01-01
- 轮次：文档 Round353（goal round 352 自动轮；审计 **r472**）
- 性质：**T2 Stage2 M3.5 真实 rux running Eval 超时验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r472-t2-stage2-m3-real-unknown`（manifest **59** 文件全部一致；`src/` 20、`fixtures/` 6）

## 1. 本轮改动

### 1.1 实验探针新增默认关闭的一次性慢命令测试钩子

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → **80,923B** SHA-256 `d738a99052b311bf6c4f279dc90e73bbae2011af028062e5cd7f35bc838b148f`；DLL **243,200B** SHA-256 `2fcc70635e7ae63b84b3fd4bd83d87d84dc6b35839aac6b33f4c1a0075a38c22`；仍 9 导出；产品资产仍 **40,960B** SHA `0550fe35…0909`。

- 新增环境变量 `GTBOX_G1_TEST_SLOW_TOGGLE_GOD_TRIGGER`（完整变量名）指向一个**触发文件**。
- `G1TestSlowTriggerArmed` 仅在 `toggle_god` 构建固定 Ruby 时检查：若触发文件存在，删除该文件（一次性消费），并将该次 Ruby 改为固定脚本 `sleep 6; ::GTBoxCheats.god = !::GTBoxCheats.god?`。
- 默认未设置环境变量或触发文件不存在时，脚本与 r470 完全一致；命令仍是 `toggle_god`，**不接受客户端 Ruby/参数**，命令白名单、capabilities、帧格式均未变。
- 该钩子只存在于实验探针，**不进入产品探针/产品构建**；原因是真实 rux 的固定短命令无法自然产生 >5s 的 RGSSEval，需要可控长 Ruby 验证队列超时分支。

### 1.2 真实 harness 的 running/unknown 场景

`experimental/RgssG1M3/RealGameHarness.cs` → **61,047B** SHA-256 `542ffbfbebdfe9a9fe04e779bfcfd88657d07f13c7dacc31d4abdd86da6f38c9`。

- 启动隔离 rux 时注入环境变量，将触发文件路径设为隔离临时目录下 `g1-slow-toggle.trigger`。
- 在暂停主线程 pending 超时测试之后新增 5c：创建触发文件 → 发送 `toggle_god`：
  1. 期望约 5s 返回签名 `unknown`，`channel.Unknown=true`、`Ready=true`、`!Faulted`；触发文件已被消耗；
  2. 在 `Unknown` 未核对期间再次发送变更命令，应在客户端被拒（`InvalidOperationException`），不发出请求；
  3. 立即 `state_read`：期望签名 `busy`（`RgssG1NotStartedException`，`ResponseCode=busy`）、耗时 ≤500ms、通道不 Faulted、`Unknown` 保持；
  4. 等待 1800ms 让 `sleep 6` 完成，再 `state_read`：期望成功、`god=true`、`modified=1`、金币仍为 10000，且 `Unknown` 清除；
  5. `restore_all` 后再 `state_read`：god=false、modified=0、金币不变。
- **真实游戏自然推进**：慢 Eval 测试延长了真实运行时间，开场事件把地图从 21“開始用真っ暗”推进到 3“冒険者ギルド”。因此第二会话初始断言改为“仍在游戏内（`MapId>0`）且金币/作弊模块/复位标志一致”，不再固定要求地图 ID 与首次进入时相同；三份报告均记录 `map_after_restart=3`。这不是产品回归，是真实游戏事件推进。

## 2. 验证结果（r472）

- **真实 rux 3×66 PASS / 0 FAIL**（外部 19,790 / 19,641 / 19,632 ms；PID 42164 / 54964 / 59320；`wm_quit(1)` exit0）：
  - 慢 `toggle_god`：`unknown` 返回时延 **5004 / 5003 / 5003 ms**；
  - 运行中 `state_read`：`busy` **4 / 3 / 3 ms**，未 Faulted、`Unknown` 保持；
  - 完成后 `state_read`：god=true、modified=1、gold=10000，`Unknown` 清除；`restore_all` 后 god=false、modified=0、gold=10000；
  - 触发文件仅消费一次；Unknown 期间变更被客户端阻止；
  - 首会话 pending G1Stop **2 / 2 / 3 ms → 0**；第二会话 pending Disable **3 / 2 / 2 ms → 0**，禁用后 AuthInit/G1InitV2 **-2019**、bootstrap Disable=0；
  - 首会话 seq **32**、第二会话 seq **7**；地图初始21，第二会话时自然推进为3“冒険者ギルド”，金币10000与复位标志保持；legacy Run -2013、活动态二次 Init -2101。
- 回归：initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r472-t2-stage2-m3-real-unknown`，manifest **59** 项全部一致；真实 `%APPDATA%\Godot` 前后 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 慢执行由**实验探针测试钩子**触发（固定 Ruby `sleep 6` 后执行 toggle_god），不是真实游戏负载/自然卡顿；产品探针无此钩子。本轮证明真实 rux 进程内 `RGSSEval` running >5s 时队列 `unknown`、并发 `state_read busy`、完成后状态核对路径成立。
- **真实 rux running 状态 Disable 未测**（目前只覆盖 pending Disable 与 running Eval→unknown）；暂停期间运行中命令组合、更广生命周期并发压测、跨模块 bootstrap 旧 +77 共存、`CancelIoEx` 有界完成、`StatePath` Unicode、1024 nonce 满额/TTL、真实效果/F8/实时地图仍未验。
- 仍是实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（下一 Round355，未 push/未 Release/未签名）。

## 4. 下一步

1. 真实 rux 慢 Eval 运行期间调用远程 `Disable`，验证运行中 Disable 的快速返回/超时与在途命令收尾；再验证第二会话被禁用。
2. 多线程 Init/Stop/Disable 生命周期压力；`CancelIoEx` 有界完成设计；`StatePath` Unicode/UTF-16。
3. 评估把测试钩子留在实验分支的边界、把验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
